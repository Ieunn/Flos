using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Flos
{

/// <summary>Owns and observes one Module's Runtime-managed asynchronous operations.</summary>
public sealed class ModuleOperations
{
    private GameRuntime? _runtime;
    private readonly CancellationTokenSource _stoppingSource =
        new CancellationTokenSource();
    private readonly Dictionary<string, OperationReservation> _outstanding =
        new Dictionary<string, OperationReservation>(StringComparer.Ordinal);
    private readonly List<OperationFaultRecord> _startupFaults =
        new List<OperationFaultRecord>();
    private readonly CancellationToken _stopping;
    private TaskCompletionSource<object?>? _drainedCompletion;
    private long _nextOrdinal;
    private bool _isSealed;
    private bool _stoppingCancellationCommitted;

    internal ModuleOperations(GameRuntime runtime, string moduleId)
    {
        _runtime = runtime;
        ModuleId = moduleId;
        _stopping = _stoppingSource.Token;
    }

    /// <summary>
    /// Gets the stable per-Module token canceled by startup rollback or Module cleanup.
    /// </summary>
    public CancellationToken Stopping => _stopping;

    /// <summary>
    /// Gets a competitive snapshot of accepted reservations that have not finished handoff.
    /// </summary>
    public int OutstandingCount =>
        Volatile.Read(ref _runtime)?.GetOutstandingOperationCount(this) ?? 0;

    /// <summary>
    /// Attempts to reserve and invoke one Runtime-owned operation on the calling thread.
    /// </summary>
    /// <param name="operationId">A non-empty ID unique among this Module's outstanding work.</param>
    /// <param name="operation">The operation factory, which receives <see cref="Stopping"/>.</param>
    /// <returns>
    /// True when the operation was accepted; false when Module or Runtime admission was sealed.
    /// </returns>
    /// <remarks>
    /// Acceptance reserves the ID before invoking the delegate on the calling thread. A
    /// synchronous delegate exception is captured as a background fault and the accepted call
    /// returns true. Returning a null Task is instead a synchronous contract error. A returned
    /// Task is expected cancellation only when it is Canceled after <see cref="Stopping"/> was
    /// canceled; a Faulted Task carrying <see cref="OperationCanceledException"/> remains a
    /// fault. A synchronously thrown cancellation is expected only when it carries that exact
    /// canceled token. An operation initiates owner shutdown with
    /// <see cref="GameRuntime.RequestStop"/> and then completes normally; joining owner shutdown
    /// from the operation's logical async flow is rejected because cleanup already joins it.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="operationId"/> or <paramref name="operation"/> is null.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="operationId"/> is empty.</exception>
    /// <exception cref="InvalidOperationException">
    /// The ID is already outstanding, or the accepted delegate returned a null Task.
    /// </exception>
    public bool TryStart(
        string operationId,
        Func<CancellationToken, Task> operation)
    {
        if (operationId is null)
        {
            throw new ArgumentNullException(nameof(operationId));
        }

        if (operationId.Length == 0)
        {
            throw new ArgumentException("An operation ID cannot be empty.", nameof(operationId));
        }

        if (operation is null)
        {
            throw new ArgumentNullException(nameof(operation));
        }

        GameRuntime? runtime = Volatile.Read(ref _runtime);
        return runtime is not null && runtime.TryStartOperation(this, operationId, operation);
    }

    internal string ModuleId { get; }

    internal int OutstandingCountUnderLock => _outstanding.Count;

    internal bool TryReserveUnderLock(
        string operationId,
        out OperationReservation? reservation)
    {
        if (_isSealed)
        {
            reservation = null;
            return false;
        }

        if (_outstanding.ContainsKey(operationId))
        {
            throw new InvalidOperationException(
                "An operation ID must be unique while it is outstanding in one Module.");
        }

        reservation = new OperationReservation(this, operationId, _nextOrdinal++);
        _outstanding.Add(operationId, reservation);
        _runtime!.PublishDiagnosticsChangeUnderLock();
        return true;
    }

    internal OperationRelease ReleaseUnderLock(OperationReservation reservation)
    {
        if (reservation.IsReleased ||
            !_outstanding.TryGetValue(reservation.OperationId, out OperationReservation? current) ||
            !ReferenceEquals(current, reservation))
        {
            return default;
        }

        reservation.IsReleased = true;
        _outstanding.Remove(reservation.OperationId);
        _runtime!.PublishDiagnosticsChangeUnderLock();
        TaskCompletionSource<object?>? drained =
            _isSealed && _outstanding.Count == 0
                ? _drainedCompletion
                : null;
        return new OperationRelease(drained);
    }

    internal void CopyOutstandingUnderLock(
        OperationReservation[] destination,
        ref int destinationIndex)
    {
        foreach (OperationReservation reservation in _outstanding.Values)
        {
            destination[destinationIndex++] = reservation;
        }
    }

    internal OperationSeal SealUnderLock()
    {
        _isSealed = true;
        if (_outstanding.Count != 0 && _drainedCompletion is null)
        {
            _drainedCompletion = new TaskCompletionSource<object?>(
                TaskCreationOptions.RunContinuationsAsynchronously);
        }

        bool cancel = !_stoppingCancellationCommitted;
        _stoppingCancellationCommitted = true;
        return new OperationSeal(
            cancel,
            _drainedCompletion?.Task ?? Task.CompletedTask);
    }

    internal void CancelStopping() => _stoppingSource.Cancel();

    internal OperationFaultRecord RecordStartupFaultUnderLock(
        OperationReservation reservation,
        Exception error)
    {
        var record = new OperationFaultRecord(reservation.Ordinal, error);
        reservation.StartupFault = record;
        _startupFaults.Add(record);
        return record;
    }

    internal void AppendStartupFaultsUnderLock(List<Exception> errors)
    {
        if (_startupFaults.Count > 1)
        {
            _startupFaults.Sort(static (left, right) => left.Ordinal.CompareTo(right.Ordinal));
        }

        for (int index = 0; index < _startupFaults.Count; index++)
        {
            OperationFaultRecord record = _startupFaults[index];
            if (!record.IsStartupPrimary)
            {
                errors.Add(record.Error);
            }
        }

        _startupFaults.Clear();
    }

    internal void DisposeStoppingSource() => _stoppingSource.Dispose();

    internal void ReleaseTerminalReferencesUnderLock()
    {
        _outstanding.Clear();
        _startupFaults.Clear();
        _drainedCompletion = null;
        Volatile.Write(ref _runtime, null);
    }
}

internal sealed class OperationReservation
{
    internal OperationReservation(
        ModuleOperations owner,
        string operationId,
        long ordinal)
    {
        Owner = owner;
        OperationId = operationId;
        Ordinal = ordinal;
    }

    internal ModuleOperations Owner { get; }

    internal string OperationId { get; }

    internal long Ordinal { get; }

    internal bool IsReleased { get; set; }

    internal OperationFaultRecord? StartupFault { get; set; }

    internal Task? Observation { get; set; }
}

internal sealed class OperationFaultRecord
{
    internal OperationFaultRecord(long ordinal, Exception error)
    {
        Ordinal = ordinal;
        Error = error;
    }

    internal long Ordinal { get; }

    internal Exception Error { get; }

    internal bool IsStartupPrimary { get; set; }
}

internal readonly struct OperationRelease
{
    internal OperationRelease(TaskCompletionSource<object?>? drainedCompletion)
    {
        DrainedCompletion = drainedCompletion;
    }

    internal TaskCompletionSource<object?>? DrainedCompletion { get; }
}

internal readonly struct OperationSeal
{
    internal OperationSeal(bool cancelStopping, Task drained)
    {
        CancelStopping = cancelStopping;
        Drained = drained;
    }

    internal bool CancelStopping { get; }

    internal Task Drained { get; }
}

}
