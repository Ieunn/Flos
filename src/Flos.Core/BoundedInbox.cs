using System;
using System.Threading;

namespace Flos
{

/// <summary>Describes the result of a non-blocking bounded-inbox write attempt.</summary>
public enum InboxWriteResult : byte
{
    /// <summary>The item was appended to the active queue.</summary>
    Accepted,

    /// <summary>The active queue was at capacity and retained all existing items.</summary>
    Full,

    /// <summary>The inbox was closed or disposed and did not accept the item.</summary>
    Closed
}

/// <summary>Reads one detached inbox batch within its synchronous lease.</summary>
/// <typeparam name="T">The detached item type.</typeparam>
/// <param name="items">The items in successful append order, valid only for this call.</param>
public delegate void InboxBatchReader<T>(ReadOnlySpan<T> items);

/// <summary>
/// Provides a bounded multi-producer, single-consumer batch handoff.
/// </summary>
/// <typeparam name="T">The item type. Accepted reference items are not cloned or frozen.</typeparam>
public sealed class BoundedInbox<T> : IDisposable
{
    private readonly object _gate;
    private T[] _activeBuffer;
    private T[]? _spareBuffer;
    private T[]? _leasedBuffer;
    private int _activeCount;
    private int _leasedCount;
    private long _leaseGeneration;
    private int _detachInProgress;
    private bool _leaseOutstanding;
    private bool _isClosed;
    private bool _isDisposed;

    /// <summary>Initializes an inbox with a fixed active-queue capacity.</summary>
    /// <param name="capacity">The positive maximum number of items awaiting detach.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> is not positive.</exception>
    public BoundedInbox(int capacity)
    {
        if (capacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity), "Inbox capacity must be positive.");
        }

        _gate = new object();
        _activeBuffer = new T[capacity];
        _spareBuffer = new T[capacity];
        Capacity = capacity;
    }

    /// <summary>Gets the fixed active-queue capacity.</summary>
    public int Capacity { get; }

    /// <summary>Gets whether writes have been closed, including by disposal.</summary>
    public bool IsClosed => Volatile.Read(ref _isClosed);

    /// <summary>Attempts to append an item without waiting for capacity.</summary>
    /// <param name="item">The item to append.</param>
    /// <returns>The accepted, full, or closed data result.</returns>
    public InboxWriteResult TryWrite(T item)
    {
        lock (_gate)
        {
            if (_isClosed)
            {
                return InboxWriteResult.Closed;
            }

            if (_activeCount == Capacity)
            {
                return InboxWriteResult.Full;
            }

            _activeBuffer[_activeCount] = item;
            _activeCount++;
            return InboxWriteResult.Accepted;
        }
    }

    /// <summary>Closes writes without waiting for producers or invoking callbacks.</summary>
    /// <returns>
    /// <see langword="true"/> only when this call performs the open-to-closed transition;
    /// otherwise <see langword="false"/> when already closed or disposed. Concurrent calls
    /// produce at most one <see langword="true"/> result.
    /// </returns>
    public bool Close()
    {
        lock (_gate)
        {
            if (_isClosed)
            {
                return false;
            }

            Volatile.Write(ref _isClosed, true);
            return true;
        }
    }

    /// <summary>Atomically detaches all items currently in the active queue.</summary>
    /// <returns>A synchronous batch lease, or a non-leasing empty batch.</returns>
    /// <exception cref="InvalidOperationException">
    /// Another consumer is currently detaching, or a non-empty detached batch is still outstanding.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The inbox has been disposed.</exception>
    public InboxBatch<T> DetachAll()
    {
        if (Interlocked.CompareExchange(ref _detachInProgress, 1, 0) != 0)
        {
            throw new InvalidOperationException("Another consumer is already detaching from this inbox.");
        }

        try
        {
            lock (_gate)
            {
                if (_isDisposed)
                {
                    throw new ObjectDisposedException(nameof(BoundedInbox<T>));
                }

                if (_leaseOutstanding)
                {
                    throw new InvalidOperationException("A non-empty batch is already outstanding.");
                }

                if (_activeCount == 0)
                {
                    return default;
                }

                T[] detachedBuffer = _activeBuffer;
                int detachedCount = _activeCount;
                _activeBuffer = _spareBuffer!;
                _spareBuffer = null;
                _activeCount = 0;
                _leaseOutstanding = true;
                _leasedBuffer = detachedBuffer;
                _leasedCount = detachedCount;
                _leaseGeneration = NextGeneration(_leaseGeneration);

                return new InboxBatch<T>(
                    this,
                    detachedBuffer,
                    detachedCount,
                    _leaseGeneration);
            }
        }
        finally
        {
            Volatile.Write(ref _detachInProgress, 0);
        }
    }

    /// <summary>
    /// Closes writes and clears active items. Disposal is idempotent. A batch detached before
    /// disposal remains readable and clears its own leased slots when that batch is disposed.
    /// </summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_isDisposed)
            {
                return;
            }

            Volatile.Write(ref _isClosed, true);
            _isDisposed = true;
            if (_activeCount != 0)
            {
                Array.Clear(_activeBuffer, 0, _activeCount);
                _activeCount = 0;
            }
        }
    }

    internal void ReturnBatch(T[] buffer, int count, long generation)
    {
        lock (_gate)
        {
            // Validate before clearing. A stale copied lease may reference a buffer that has
            // already become active again, and clearing it first would corrupt live messages.
            if (!IsCurrentBatch(buffer, count, generation))
            {
                throw new InvalidOperationException("The batch lease is stale or has already been returned.");
            }

            Array.Clear(buffer, 0, count);
            _leaseOutstanding = false;
            _leasedBuffer = null;
            _leasedCount = 0;
            _spareBuffer = buffer;
        }
    }

    internal void ValidateBatch(T[] buffer, int count, long generation)
    {
        lock (_gate)
        {
            if (!IsCurrentBatch(buffer, count, generation))
            {
                throw new InvalidOperationException(
                    "The batch lease is stale or has already been returned.");
            }
        }
    }

    private bool IsCurrentBatch(T[] buffer, int count, long generation) =>
        _leaseOutstanding &&
        generation == _leaseGeneration &&
        count == _leasedCount &&
        ReferenceEquals(buffer, _leasedBuffer);

    private static long NextGeneration(long current)
    {
        unchecked
        {
            long next = current + 1;
            return next == 0 ? 1 : next;
        }
    }
}

/// <summary>
/// Represents the synchronous lease returned by <see cref="BoundedInbox{T}.DetachAll"/>.
/// </summary>
/// <typeparam name="T">The detached item type.</typeparam>
/// <remarks>A non-empty batch must not be copied, stored, or carried across an await.</remarks>
public ref struct InboxBatch<T>
{
    private readonly BoundedInbox<T>? _owner;
    private readonly T[]? _buffer;
    private readonly int _count;
    private readonly long _generation;
    private bool _isReturned;

    internal InboxBatch(BoundedInbox<T> owner, T[] buffer, int count, long generation)
    {
        _owner = owner;
        _buffer = buffer;
        _count = count;
        _generation = generation;
        _isReturned = false;
    }

    /// <summary>Gets the number of detached items.</summary>
    public int Count => _count;

    /// <summary>Synchronously reads the detached items without exposing the leased span.</summary>
    /// <param name="reader">The non-null reader invoked once with this batch's items.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The lease is stale or already returned.</exception>
    public void Read(InboxBatchReader<T> reader)
    {
        if (reader is null)
        {
            throw new ArgumentNullException(nameof(reader));
        }

        if (_owner is null)
        {
            reader(ReadOnlySpan<T>.Empty);
            return;
        }

        if (_isReturned)
        {
            throw new InvalidOperationException("The batch lease has already been returned.");
        }

        _owner.ValidateBatch(_buffer!, _count, _generation);
        reader(new ReadOnlySpan<T>(_buffer, 0, _count));
    }

    /// <summary>Clears references in the leased range and returns the buffer.</summary>
    /// <exception cref="InvalidOperationException">The non-empty lease was copied, returned twice, or is stale.</exception>
    public void Dispose()
    {
        if (_owner is null)
        {
            return;
        }

        if (_isReturned)
        {
            throw new InvalidOperationException("The batch lease has already been returned.");
        }

        _owner.ReturnBatch(_buffer!, _count, _generation);
        _isReturned = true;
    }
}
}
