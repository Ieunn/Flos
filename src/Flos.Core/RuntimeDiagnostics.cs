using System;
using System.Collections.Generic;
using System.Threading;

namespace Flos
{

/// <summary>Identifies the kind of compiled Schedule step represented by a diagnostic location.</summary>
public enum ExecutionStepKind : byte
{
    /// <summary>A node in the compiled Schedule array.</summary>
    Node = 0,

    /// <summary>The Schedule's output factory.</summary>
    OutputFactory = 1
}

/// <summary>Identifies one best-effort execution location using frozen Plan indices.</summary>
public readonly struct ExecutionLocation
{
    internal ExecutionLocation(
        int scheduleIndex,
        long sequence,
        ExecutionStepKind kind,
        int? nodeIndex)
    {
        ScheduleIndex = scheduleIndex;
        Sequence = sequence;
        Kind = kind;
        NodeIndex = nodeIndex;
    }

    /// <summary>Gets the Schedule index in the same Runtime's frozen Plan.</summary>
    public int ScheduleIndex { get; }

    /// <summary>Gets the candidate Invocation sequence observed at this location.</summary>
    public long Sequence { get; }

    /// <summary>Gets whether this location is a node or the output factory.</summary>
    public ExecutionStepKind Kind { get; }

    /// <summary>Gets the Node Plan index, or null for an output-factory location.</summary>
    public int? NodeIndex { get; }
}

/// <summary>Reports one Schedule's best-effort execution status.</summary>
public readonly struct ScheduleStatus
{
    internal ScheduleStatus(
        int scheduleIndex,
        long lastCompletedSequence,
        ScheduleFailurePolicy failurePolicy,
        RuntimeFault? fault,
        RuntimeFault? lastFault)
    {
        ScheduleIndex = scheduleIndex;
        LastCompletedSequence = lastCompletedSequence;
        FailurePolicy = failurePolicy;
        Fault = fault;
        LastFault = lastFault;
    }

    /// <summary>Gets the Schedule index in the same Runtime's frozen Plan.</summary>
    public int ScheduleIndex { get; }

    /// <summary>Gets the last committed sequence, or -1 when none has completed.</summary>
    public long LastCompletedSequence { get; }

    /// <summary>Gets the configured project-code failure boundary.</summary>
    public ScheduleFailurePolicy FailurePolicy { get; }

    /// <summary>Gets the cached terminal Schedule fault, or null while it remains usable.</summary>
    public RuntimeFault? Fault { get; }

    /// <summary>Gets the most recent Schedule fault, including a retryable one.</summary>
    public RuntimeFault? LastFault { get; }
}

/// <summary>Identifies one accepted operation present during a competitive capture.</summary>
public readonly struct OutstandingOperation
{
    private readonly string? _moduleId;
    private readonly string? _operationId;

    internal OutstandingOperation(string moduleId, string operationId)
    {
        _moduleId = moduleId;
        _operationId = operationId;
    }

    /// <summary>Gets the owning Module's stable ID.</summary>
    public string ModuleId => _moduleId ?? string.Empty;

    /// <summary>Gets the Module-local outstanding operation ID.</summary>
    public string OperationId => _operationId ?? string.Empty;
}

/// <summary>Contains one allocated, competitive observation of dynamic Runtime state.</summary>
/// <remarks>
/// A matching version pair does not make the object transactional. Every field remains an
/// independently valid best-effort observation of the Runtime during this capture.
/// </remarks>
public sealed class RuntimeDiagnostics
{
    internal RuntimeDiagnostics(
        bool isNodeTrackingEnabled,
        long versionBefore,
        long versionAfter,
        RuntimeState state,
        RuntimeFault? lastFault,
        Exception? nodeProbeError,
        ExecutionLocation? activeLocation,
        ExecutionLocation? lastEnteredLocation,
        ExecutionLocation? lastCompletedLocation,
        IReadOnlyList<ScheduleStatus> schedules,
        IReadOnlyList<OutstandingOperation> operations)
    {
        IsNodeTrackingEnabled = isNodeTrackingEnabled;
        VersionBefore = versionBefore;
        VersionAfter = versionAfter;
        State = state;
        LastFault = lastFault;
        NodeProbeError = nodeProbeError;
        ActiveLocation = activeLocation;
        LastEnteredLocation = lastEnteredLocation;
        LastCompletedLocation = lastCompletedLocation;
        Schedules = schedules;
        Operations = operations;
    }

    /// <summary>Gets whether opt-in node execution-location tracking is enabled.</summary>
    public bool IsNodeTrackingEnabled { get; }

    /// <summary>Gets the atomic publication version read before this capture.</summary>
    public long VersionBefore { get; }

    /// <summary>Gets the atomic publication version read after this capture.</summary>
    public long VersionAfter { get; }

    /// <summary>Gets the observed Runtime lifecycle state.</summary>
    public RuntimeState State { get; }

    /// <summary>Gets the first committed Runtime fault, when one was visible.</summary>
    public RuntimeFault? LastFault { get; }

    /// <summary>Gets the first isolated callback exception from this Runtime's probe.</summary>
    public Exception? NodeProbeError { get; }

    /// <summary>Gets the observed active step, or null when unavailable or between steps.</summary>
    public ExecutionLocation? ActiveLocation { get; }

    /// <summary>Gets the most recently entered step, or null when unavailable.</summary>
    public ExecutionLocation? LastEnteredLocation { get; }

    /// <summary>Gets the most recently completed step, or null when unavailable.</summary>
    public ExecutionLocation? LastCompletedLocation { get; }

    /// <summary>Gets Schedule progress in frozen Plan index order.</summary>
    public IReadOnlyList<ScheduleStatus> Schedules { get; }

    /// <summary>Gets operations in ordinal (Module ID, operation ID) order.</summary>
    public IReadOnlyList<OutstandingOperation> Operations { get; }
}

/// <summary>Observes synchronous boundaries of compiled Schedule nodes.</summary>
public interface INodeProbe
{
    /// <summary>
    /// Attaches the borrowed probe during accepted Start, before Modules and node boundaries.
    /// </summary>
    /// <param name="plan">The exact frozen Plan used to interpret later boundary indices.</param>
    void OnAttached(RuntimePlan plan);

    /// <summary>Observes one node boundary synchronously on the Invocation thread.</summary>
    /// <param name="boundary">The boundary value, which never contains gameplay data.</param>
    void OnNodeBoundary(in NodeBoundary boundary);
}

/// <summary>Identifies the synchronous boundary observed for a compiled node.</summary>
public enum NodeBoundaryKind : byte
{
    /// <summary>The node is about to execute.</summary>
    Entered = 0,

    /// <summary>The node completed successfully.</summary>
    Completed = 1,

    /// <summary>The node threw an exception.</summary>
    Faulted = 2
}

/// <summary>Describes one probe callback using only frozen Plan indices and sequence metadata.</summary>
public readonly struct NodeBoundary
{
    internal NodeBoundary(
        int scheduleIndex,
        int nodeIndex,
        long sequence,
        NodeBoundaryKind kind)
    {
        ScheduleIndex = scheduleIndex;
        NodeIndex = nodeIndex;
        Sequence = sequence;
        Kind = kind;
    }

    /// <summary>Gets the Schedule index in the attached Runtime Plan.</summary>
    public int ScheduleIndex { get; }

    /// <summary>Gets the Node index in that Schedule's compiled Plan order.</summary>
    public int NodeIndex { get; }

    /// <summary>Gets the candidate Invocation sequence.</summary>
    public long Sequence { get; }

    /// <summary>Gets the observed boundary kind.</summary>
    public NodeBoundaryKind Kind { get; }
}

public sealed partial class GameRuntime
{
    private readonly bool _isNodeTrackingEnabled;
    private readonly NodeTrackingState? _nodeTracking;
    private INodeProbe? _nodeProbe;
    private Exception? _nodeProbeError;
    private long _diagnosticsVersion;

    /// <summary>Captures one allocated, best-effort view of dynamic Runtime state.</summary>
    /// <returns>
    /// A competitive snapshot whose version pair reports publication observed during capture.
    /// </returns>
    /// <remarks>
    /// This method never waits for an active Invocation and does not acquire its execution
    /// gate. It may briefly acquire the Runtime control lock to copy operation identities.
    /// </remarks>
    public RuntimeDiagnostics GetDiagnostics()
    {
        long versionBefore = ReadDiagnosticsVersion();
        CompiledSchedule[] compiledSchedules = Compiled.Schedules;
        var schedules = new ScheduleStatus[compiledSchedules.Length];
        CompiledModule[] compiledModules = Compiled.Modules;

        RuntimeState state;
        RuntimeFault? lastFault;
        Exception? nodeProbeError;
        OperationReservation[] reservations;
        lock (_lifecycleGate)
        {
            state = _lifecycleState;
            lastFault = _runtimeFault;
            nodeProbeError = _nodeProbeError;
            for (int scheduleIndex = 0;
                 scheduleIndex < compiledSchedules.Length;
                 scheduleIndex++)
            {
                CompiledSchedule schedule = compiledSchedules[scheduleIndex];
                schedules[scheduleIndex] = new ScheduleStatus(
                    scheduleIndex,
                    schedule.LastCompletedSequence,
                    schedule.FailurePolicy,
                    schedule.Fault,
                    schedule.LastFault);
            }

            int operationCount = 0;
            for (int moduleIndex = 0;
                 moduleIndex < compiledModules.Length;
                 moduleIndex++)
            {
                ModuleOperations? moduleOperations = compiledModules[moduleIndex].Operations;
                int count = moduleOperations?.OutstandingCountUnderLock ?? 0;
                operationCount = checked(operationCount + count);
            }

            reservations = operationCount == 0
                ? Array.Empty<OperationReservation>()
                : new OperationReservation[operationCount];
            int reservationIndex = 0;
            for (int moduleIndex = 0;
                 moduleIndex < compiledModules.Length;
                 moduleIndex++)
            {
                compiledModules[moduleIndex].Operations?.CopyOutstandingUnderLock(
                    reservations,
                    ref reservationIndex);
            }
        }

        var operations = new OutstandingOperation[reservations.Length];
        for (int operationIndex = 0;
             operationIndex < reservations.Length;
             operationIndex++)
        {
            OperationReservation reservation = reservations[operationIndex];
            operations[operationIndex] = new OutstandingOperation(
                reservation.Owner.ModuleId,
                reservation.OperationId);
        }

        if (operations.Length > 1)
        {
            Array.Sort(operations, OutstandingOperationOrdinalComparer.Instance);
        }

        NodeTrackingCapture tracking = _nodeTracking?.Capture() ?? default;
        long versionAfter = ReadDiagnosticsVersion();

        return new RuntimeDiagnostics(
            _isNodeTrackingEnabled,
            versionBefore,
            versionAfter,
            state,
            lastFault,
            nodeProbeError,
            tracking.Active.ToPublicLocation(),
            tracking.LastEntered.ToPublicLocation(),
            tracking.LastCompleted.ToPublicLocation(),
            FrozenList.Wrap(schedules),
            FrozenList.Wrap(operations));
    }

    internal void AttachNodeProbe()
    {
        INodeProbe? probe = Volatile.Read(ref _nodeProbe);
        if (probe is null)
        {
            return;
        }

        try
        {
            // Start has committed Starting, Builder freeze is complete, and no Runtime lock
            // is held. Joining shutdown from this Runtime-owned callback is rejected.
            using (EnterRuntimeOwnedCallback())
            {
                probe.OnAttached(Plan);
            }
        }
        catch (Exception error)
        {
            DisableNodeProbe(error);
        }
    }

    internal void PublishDiagnosticsChangeUnderLock() =>
        Interlocked.Increment(ref _diagnosticsVersion);

    private void TrackStepEntered(
        int scheduleIndex,
        long sequence,
        ExecutionStepKind kind,
        int nodeIndex)
    {
        NodeTrackingState? tracking = _nodeTracking;
        if (tracking is null)
        {
            return;
        }

        tracking.Enter(
            scheduleIndex,
            sequence,
            kind,
            nodeIndex,
            ref _diagnosticsVersion);
    }

    private void TrackStepCompleted(
        int scheduleIndex,
        long sequence,
        ExecutionStepKind kind,
        int nodeIndex)
    {
        NodeTrackingState? tracking = _nodeTracking;
        if (tracking is null)
        {
            return;
        }

        tracking.Complete(
            scheduleIndex,
            sequence,
            kind,
            nodeIndex,
            ref _diagnosticsVersion);
    }

    private void TrackStepFaulted()
    {
        NodeTrackingState? tracking = _nodeTracking;
        if (tracking is null)
        {
            return;
        }

        tracking.Fault(ref _diagnosticsVersion);
    }

    private void InvokeNodeProbe(
        int scheduleIndex,
        int nodeIndex,
        long sequence,
        NodeBoundaryKind kind)
    {
        INodeProbe? probe = Volatile.Read(ref _nodeProbe);
        if (probe is null)
        {
            return;
        }

        var boundary = new NodeBoundary(scheduleIndex, nodeIndex, sequence, kind);
        try
        {
            // Probe code runs synchronously with no Runtime control lock held.
            probe.OnNodeBoundary(in boundary);
        }
        catch (Exception error)
        {
            DisableNodeProbe(error);
        }
    }

    private void DisableNodeProbe(Exception error)
    {
        lock (_lifecycleGate)
        {
            if (_nodeProbeError is null)
            {
                _nodeProbeError = error;
                Volatile.Write(ref _nodeProbe, null);
                PublishDiagnosticsChangeUnderLock();
            }
        }
    }

    private long ReadDiagnosticsVersion() =>
        Interlocked.Read(ref _diagnosticsVersion);
}

internal sealed class NodeTrackingState
{
    private const long UnavailableIdentity = -1L;
    private const uint OutputFactoryNodeCode = uint.MaxValue;

    // A location is one logical (identity, sequence) publication. Two independent atomic
    // longs can be observed from different boundaries, so a dedicated short gate protects
    // only these preallocated fields. It is never held while a node or probe executes.
    private readonly object _gate = new object();
    private long _activeIdentity = UnavailableIdentity;
    private long _activeSequence;
    private long _lastEnteredIdentity = UnavailableIdentity;
    private long _lastEnteredSequence;
    private long _lastCompletedIdentity = UnavailableIdentity;
    private long _lastCompletedSequence;

    internal void Enter(
        int scheduleIndex,
        long sequence,
        ExecutionStepKind kind,
        int nodeIndex,
        ref long diagnosticsVersion)
    {
        lock (_gate)
        {
            long identity = PackIdentity(scheduleIndex, kind, nodeIndex);
            PublishLocation(
                ref _activeSequence,
                ref _activeIdentity,
                sequence,
                identity);
            PublishLocation(
                ref _lastEnteredSequence,
                ref _lastEnteredIdentity,
                sequence,
                identity);
            Interlocked.Increment(ref diagnosticsVersion);
        }
    }

    internal void Complete(
        int scheduleIndex,
        long sequence,
        ExecutionStepKind kind,
        int nodeIndex,
        ref long diagnosticsVersion)
    {
        lock (_gate)
        {
            _activeIdentity = UnavailableIdentity;
            long identity = PackIdentity(scheduleIndex, kind, nodeIndex);
            PublishLocation(
                ref _lastCompletedSequence,
                ref _lastCompletedIdentity,
                sequence,
                identity);
            Interlocked.Increment(ref diagnosticsVersion);
        }
    }

    internal void Fault(ref long diagnosticsVersion)
    {
        lock (_gate)
        {
            _activeIdentity = UnavailableIdentity;
            Interlocked.Increment(ref diagnosticsVersion);
        }
    }

    internal NodeTrackingCapture Capture()
    {
        lock (_gate)
        {
            return new NodeTrackingCapture(
                ReadLocation(_activeSequence, _activeIdentity),
                ReadLocation(_lastEnteredSequence, _lastEnteredIdentity),
                ReadLocation(_lastCompletedSequence, _lastCompletedIdentity));
        }
    }

    private static void PublishLocation(
        ref long targetSequence,
        ref long targetIdentity,
        long sequence,
        long identity)
    {
        targetSequence = sequence;
        targetIdentity = identity;
    }

    private static TrackedLocation ReadLocation(
        long sourceSequence,
        long sourceIdentity) =>
        new TrackedLocation(sourceIdentity, sourceSequence);

    private static long PackIdentity(
        int scheduleIndex,
        ExecutionStepKind kind,
        int nodeIndex)
    {
        uint nodeCode = kind == ExecutionStepKind.OutputFactory
            ? OutputFactoryNodeCode
            : (uint)nodeIndex;
        return ((long)(uint)scheduleIndex << 32) | nodeCode;
    }
}

internal readonly struct NodeTrackingCapture
{
    internal NodeTrackingCapture(
        TrackedLocation active,
        TrackedLocation lastEntered,
        TrackedLocation lastCompleted)
    {
        Active = active;
        LastEntered = lastEntered;
        LastCompleted = lastCompleted;
    }

    internal TrackedLocation Active { get; }

    internal TrackedLocation LastEntered { get; }

    internal TrackedLocation LastCompleted { get; }
}

internal readonly struct TrackedLocation
{
    private const uint OutputFactoryNodeCode = uint.MaxValue;

    internal TrackedLocation(long identity, long sequence)
    {
        IsInitialized = true;
        Identity = identity;
        Sequence = sequence;
    }

    private bool IsInitialized { get; }

    private long Identity { get; }

    internal long Sequence { get; }

    internal ExecutionLocation? ToPublicLocation()
    {
        if (!IsInitialized || Identity < 0)
        {
            return null;
        }

        int scheduleIndex = (int)((ulong)Identity >> 32);
        uint nodeCode = (uint)Identity;
        bool isOutputFactory = nodeCode == OutputFactoryNodeCode;
        return new ExecutionLocation(
            scheduleIndex,
            Sequence,
            isOutputFactory
                ? ExecutionStepKind.OutputFactory
                : ExecutionStepKind.Node,
            isOutputFactory ? (int?)null : (int)nodeCode);
    }
}

internal sealed class OutstandingOperationOrdinalComparer : IComparer<OutstandingOperation>
{
    internal static OutstandingOperationOrdinalComparer Instance { get; } =
        new OutstandingOperationOrdinalComparer();

    public int Compare(OutstandingOperation left, OutstandingOperation right)
    {
        int moduleComparison = StringComparer.Ordinal.Compare(
            left.ModuleId,
            right.ModuleId);
        if (moduleComparison != 0)
        {
            return moduleComparison;
        }

        return StringComparer.Ordinal.Compare(left.OperationId, right.OperationId);
    }
}

}
