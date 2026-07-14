using System;
using System.Runtime.CompilerServices;
using System.Threading;

namespace Flos
{

/// <summary>Describes the result of a synchronous bounded-inbox write.</summary>
public enum InboxWriteResult : byte
{
    /// <summary>The default value, not produced by an inbox.</summary>
    Invalid = 0,

    /// <summary>The item was appended to the active queue.</summary>
    Accepted = 1,

    /// <summary>The active queue was at capacity and retained all existing items.</summary>
    Full = 2,

    /// <summary>The inbox was closed or disposed and did not accept the item.</summary>
    Closed = 3
}

/// <summary>
/// Provides a bounded multi-producer, single-consumer batch handoff.
/// </summary>
/// <typeparam name="T">The item type. Accepted reference items are not cloned or frozen.</typeparam>
public sealed class BoundedInbox<T> : IDisposable
{
    private static readonly bool NeedsClearing =
        RuntimeHelpers.IsReferenceOrContainsReferences<T>();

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

    /// <summary>Tries to append an item synchronously without waiting for capacity to become free.</summary>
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

    /// <summary>Closes writes immediately without waiting for producers.</summary>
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
                if (NeedsClearing)
                {
                    Array.Clear(_activeBuffer, 0, _activeCount);
                }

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
            if (!_leaseOutstanding ||
                generation != _leaseGeneration ||
                count != _leasedCount ||
                !ReferenceEquals(buffer, _leasedBuffer))
            {
                throw new InvalidOperationException("The batch lease is stale or has already been returned.");
            }

            if (NeedsClearing)
            {
                Array.Clear(buffer, 0, count);
            }
            _leaseOutstanding = false;
            _leasedBuffer = null;
            _leasedCount = 0;
            _spareBuffer = buffer;
        }
    }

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

    /// <summary>Gets the detached items in successful append order for this batch lease.</summary>
    /// <remarks>The returned span is valid only until this batch is disposed.</remarks>
    public ReadOnlySpan<T> Items => _buffer is null
        ? ReadOnlySpan<T>.Empty
        : new ReadOnlySpan<T>(_buffer, 0, _count);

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
