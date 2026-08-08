using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;

namespace Flos
{

/// <summary>Selects the Runtime-wide caller-thread contract for passive Schedule execution.</summary>
public enum ExecutionThreadPolicy : byte
{
    /// <summary>The first successful admission binds every Handle to that managed thread.</summary>
    BindOnFirstRun = 0,

    /// <summary>
    /// Caller-serialized Invocations may run on different managed threads.
    /// </summary>
    CallerSerializedAnyThread = 1
}

/// <summary>Selects the failure boundary for one Schedule's project-code exceptions.</summary>
public enum ScheduleFailurePolicy : byte
{
    /// <summary>Cache the first fault on this Schedule while other Schedules remain usable.</summary>
    StopSchedule = 0,

    /// <summary>
    /// Return each fault without caching it, allowing a later Invocation to retry the same
    /// sequence. Flos does not roll back project state between attempts.
    /// </summary>
    Retryable = 1,

    /// <summary>Commit the first fault to the whole Runtime and close all admission.</summary>
    StopRuntime = 2
}

/// <summary>Identifies which value, if any, is carried by a Schedule run result.</summary>
public enum RunStatus : byte
{
    /// <summary>The default, non-Core-produced result.</summary>
    Invalid = 0,

    /// <summary>All nodes and the output factory completed successfully.</summary>
    Completed = 1,

    /// <summary>The result carries a Schedule or Runtime fault.</summary>
    Faulted = 2,

    /// <summary>A non-reentrant TryRun lost admission to another active Invocation.</summary>
    Busy = 3
}

/// <summary>Contains one Schedule output and its successful-run metadata.</summary>
/// <typeparam name="TOutput">The project-defined opaque output type.</typeparam>
public readonly struct CompletedRun<TOutput>
{
    internal CompletedRun(
        ScheduleId scheduleId,
        long sequence,
        TOutput output)
    {
        ScheduleId = scheduleId;
        Sequence = sequence;
        Output = output;
    }

    /// <summary>Gets the Schedule whose Invocation produced this output.</summary>
    public ScheduleId ScheduleId { get; }

    /// <summary>Gets the successful zero-based sequence.</summary>
    public long Sequence { get; }

    /// <summary>Gets the completed opaque output.</summary>
    public TOutput Output { get; }
}

/// <summary>Discriminates a completed Schedule run, a fault, or lost non-blocking admission.</summary>
/// <typeparam name="TOutput">The project-defined opaque output type.</typeparam>
public readonly struct RunResult<TOutput>
{
    private readonly CompletedRun<TOutput> _completed;
    private readonly RuntimeFault? _fault;

    private RunResult(
        RunStatus status,
        CompletedRun<TOutput> completed,
        RuntimeFault? fault)
    {
        Status = status;
        _completed = completed;
        _fault = fault;
    }

    /// <summary>Gets the active result arm; default is <see cref="RunStatus.Invalid"/>.</summary>
    public RunStatus Status { get; }

    /// <summary>Attempts to read the completed-run arm.</summary>
    /// <param name="completed">The completed run, or default when false.</param>
    /// <returns>True only when <see cref="Status"/> is <see cref="RunStatus.Completed"/>.</returns>
    public bool TryGetCompleted(out CompletedRun<TOutput> completed)
    {
        if (Status == RunStatus.Completed)
        {
            completed = _completed;
            return true;
        }

        completed = default;
        return false;
    }

    /// <summary>Attempts to read the fault arm.</summary>
    /// <param name="fault">The Schedule or Runtime fault, or null when false.</param>
    /// <returns>True only when <see cref="Status"/> is <see cref="RunStatus.Faulted"/>.</returns>
    public bool TryGetFault([MaybeNullWhen(false)] out RuntimeFault fault)
    {
        if (Status == RunStatus.Faulted)
        {
            fault = _fault!;
            return true;
        }

        fault = null!;
        return false;
    }

    internal static RunResult<TOutput> FromCompleted(
        ScheduleId scheduleId,
        long sequence,
        TOutput output) =>
        new RunResult<TOutput>(
            RunStatus.Completed,
            new CompletedRun<TOutput>(scheduleId, sequence, output),
            fault: null);

    internal static RunResult<TOutput> FromFault(RuntimeFault fault) =>
        new RunResult<TOutput>(
            RunStatus.Faulted,
            completed: default,
            fault);

    internal static RunResult<TOutput> FromBusy() =>
        new RunResult<TOutput>(
            RunStatus.Busy,
            completed: default,
            fault: null);
}

/// <summary>Executes one frozen typed Schedule synchronously when called by its Host.</summary>
/// <typeparam name="TInput">The per-Invocation input type.</typeparam>
/// <typeparam name="TOutput">The completed opaque output type.</typeparam>
public sealed class ScheduleHandle<TInput, TOutput>
{
    private readonly GameRuntime _runtime;

    internal ScheduleHandle(
        GameRuntime runtime,
        CompiledSchedule compiled,
        SchedulePlan plan)
    {
        _runtime = runtime;
        Compiled = compiled;
        Plan = plan;
    }

    /// <summary>Executes the precompiled node array once and returns its control-plane result.</summary>
    /// <param name="input">The opaque project input passed unchanged to every node.</param>
    /// <returns>A Core-produced Completed or Faulted result; never Invalid.</returns>
    /// <exception cref="ObjectDisposedException">The Runtime is Disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// The Runtime is not executable, another Invocation is active, the bound thread is
    /// violated, the sequence is exhausted, or the call is reentrant.
    /// </exception>
    public RunResult<TOutput> Run(in TInput input) =>
        _runtime.RunSchedule(this, in input, returnBusy: false);

    /// <summary>
    /// Executes once when admission is free, or returns <see cref="RunStatus.Busy"/> when
    /// another thread is currently executing a Schedule in this Runtime.
    /// </summary>
    /// <remarks>
    /// Reentrant calls still throw because they indicate a cyclic project callback. This method
    /// does not wait, queue, or make project objects thread-safe.
    /// </remarks>
    /// <returns>A Completed, Faulted, or Busy result; never Invalid.</returns>
    public RunResult<TOutput> TryRun(in TInput input) =>
        _runtime.RunSchedule(this, in input, returnBusy: true);

    /// <summary>Gets the stable ID of this bound Schedule.</summary>
    public ScheduleId Id => Plan.Id;

    /// <summary>
    /// Gets the cached terminal Schedule fault, or null for a usable or retryable Schedule.
    /// </summary>
    public RuntimeFault? Fault => _runtime.GetScheduleFault(Compiled);

    internal CompiledSchedule Compiled { get; }

    internal SchedulePlan Plan { get; }
}

/// <summary>Provides the no-argument invocation form for Unit-input Schedules.</summary>
public static class ScheduleHandleExtensions
{
    /// <summary>Executes one Unit-input Schedule without spelling the Unit value.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="handle"/> is null.</exception>
    public static RunResult<TOutput> Run<TOutput>(
        this ScheduleHandle<Unit, TOutput> handle)
    {
        if (handle is null)
        {
            throw new ArgumentNullException(nameof(handle));
        }

        return handle.Run(Unit.Value);
    }

    /// <summary>Attempts one Unit-input Invocation without waiting for concurrent admission.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="handle"/> is null.</exception>
    public static RunResult<TOutput> TryRun<TOutput>(
        this ScheduleHandle<Unit, TOutput> handle)
    {
        if (handle is null)
        {
            throw new ArgumentNullException(nameof(handle));
        }

        return handle.TryRun(Unit.Value);
    }
}

public sealed partial class GameRuntime
{
    private readonly ExecutionThreadPolicy _executionThreadPolicy;
    private bool _scheduleAdmissionOpen;
    private bool _invocationActive;
    private int _activeInvocationThreadId;
    private bool _executionThreadBound;
    private int _executionThreadId;
    private TaskCompletionSource<object?>? _activeInvocationCompletion;
    private RuntimeFault? _pendingRuntimeFault;

    internal RunResult<TOutput> RunSchedule<TInput, TOutput>(
        ScheduleHandle<TInput, TOutput> handle,
        in TInput input,
        bool returnBusy)
    {
        CompiledSchedule compiled = handle.Compiled;
        long candidateSequence;
        int callerThreadId = Environment.CurrentManagedThreadId;

        // Admission and thread binding are one short control-plane section. Project code
        // never runs under this lock, and all Handles share these same active fields.
        lock (_lifecycleGate)
        {
            if (_lifecycleState == RuntimeState.Faulted)
            {
                return RunResult<TOutput>.FromFault(_runtimeFault!);
            }

            if (_lifecycleState == RuntimeState.Disposed)
            {
                throw new ObjectDisposedException(nameof(GameRuntime));
            }

            if (_lifecycleState != RuntimeState.Running)
            {
                throw new InvalidOperationException(
                    "A Schedule can execute only while its Runtime is Running.");
            }

            if (compiled.Fault is not null)
            {
                return RunResult<TOutput>.FromFault(compiled.Fault);
            }

            if (_invocationActive)
            {
                if (_activeInvocationThreadId != callerThreadId && returnBusy)
                {
                    return RunResult<TOutput>.FromBusy();
                }

                throw new InvalidOperationException(
                    "Schedule Invocations cannot run concurrently or reentrantly.");
            }

            if (!_scheduleAdmissionOpen)
            {
                throw new InvalidOperationException("Schedule admission is closed.");
            }

            if (compiled.LastCompletedSequence == long.MaxValue)
            {
                // Preserve the public monotonic-sequence invariant instead of wrapping signed
                // sequence values after the final representable completed invocation.
                throw new InvalidOperationException(
                    "The Schedule has no representable next sequence.");
            }

            if (_executionThreadPolicy == ExecutionThreadPolicy.BindOnFirstRun)
            {
                if (_executionThreadBound)
                {
                    if (_executionThreadId != callerThreadId)
                    {
                        throw new InvalidOperationException(
                            "The Runtime is bound to another managed execution thread.");
                    }
                }
                else
                {
                    _executionThreadId = callerThreadId;
                    _executionThreadBound = true;
                }
            }

            candidateSequence = compiled.LastCompletedSequence + 1;
            _invocationActive = true;
            _activeInvocationThreadId = callerThreadId;
        }

        bool trackNodes = _isNodeTrackingEnabled;
        bool probeNodes = Volatile.Read(ref _nodeProbe) is not null;
        if (!trackNodes && !probeNodes)
        {
            return ExecuteUnobservedSchedule(handle, compiled, candidateSequence, in input);
        }

        return ExecuteObservedSchedule(
            handle,
            compiled,
            candidateSequence,
            in input,
            trackNodes,
            probeNodes);
    }

    private RunResult<TOutput> ExecuteUnobservedSchedule<TInput, TOutput>(
        ScheduleHandle<TInput, TOutput> handle,
        CompiledSchedule compiled,
        long candidateSequence,
        in TInput input)
    {
        // Tracking-off/probe-free execution retains the direct compiled-array loop. It performs
        // no per-node diagnostic read or write and invokes no diagnostic helper.
        Delegate?[] steps = compiled.Steps;
        for (int nodeIndex = 0; nodeIndex < steps.Length; nodeIndex++)
        {
            Delegate? step = steps[nodeIndex];
            if (step is null)
            {
                continue;
            }

            try
            {
                ((ScheduleStep<TInput>)step)(in input);
            }
            catch (Exception error)
            {
                return CompleteFaultedInvocation<TOutput>(
                    compiled,
                    handle.Plan,
                    candidateSequence,
                    RuntimeFaultKind.ScheduleNode,
                    nodeIndex,
                    error);
            }
        }

        TOutput output;
        try
        {
            output = ((ScheduleOutput<TInput, TOutput>)compiled.OutputFactory!)(in input);
        }
        catch (Exception error)
        {
            return CompleteFaultedInvocation<TOutput>(
                compiled,
                handle.Plan,
                candidateSequence,
                RuntimeFaultKind.ScheduleOutputFactory,
                nodeIndex: null,
                error);
        }

        return CompleteSuccessfulInvocation(
            compiled,
            handle.Plan.Id,
            candidateSequence,
            output,
            completeTrackedOutput: false);
    }

    private RunResult<TOutput> ExecuteObservedSchedule<TInput, TOutput>(
        ScheduleHandle<TInput, TOutput> handle,
        CompiledSchedule compiled,
        long candidateSequence,
        in TInput input,
        bool trackNodes,
        bool probeNodes)
    {
        int scheduleIndex = compiled.ScheduleIndex;
        Delegate?[] steps = compiled.Steps;
        for (int nodeIndex = 0; nodeIndex < steps.Length; nodeIndex++)
        {
            // Anchors are ordinary compiled nodes for diagnostic purposes even though their
            // delegate slot is null. This keeps every boundary index mappable through Plan.
            if (trackNodes)
            {
                TrackStepEntered(
                    scheduleIndex,
                    candidateSequence,
                    ExecutionStepKind.Node,
                    nodeIndex);
            }

            if (probeNodes)
            {
                InvokeNodeProbe(
                    scheduleIndex,
                    nodeIndex,
                    candidateSequence,
                    NodeBoundaryKind.Entered);
            }

            Delegate? step = steps[nodeIndex];
            if (step is not null)
            {
                try
                {
                    ((ScheduleStep<TInput>)step)(in input);
                }
                catch (Exception error)
                {
                    if (trackNodes)
                    {
                        TrackStepFaulted();
                    }

                    if (probeNodes)
                    {
                        InvokeNodeProbe(
                            scheduleIndex,
                            nodeIndex,
                            candidateSequence,
                            NodeBoundaryKind.Faulted);
                    }

                    return CompleteFaultedInvocation<TOutput>(
                        compiled,
                        handle.Plan,
                        candidateSequence,
                        RuntimeFaultKind.ScheduleNode,
                        nodeIndex,
                        error);
                }
            }

            if (trackNodes)
            {
                TrackStepCompleted(
                    scheduleIndex,
                    candidateSequence,
                    ExecutionStepKind.Node,
                    nodeIndex);
            }

            if (probeNodes)
            {
                InvokeNodeProbe(
                    scheduleIndex,
                    nodeIndex,
                    candidateSequence,
                    NodeBoundaryKind.Completed);
            }
        }

        if (trackNodes)
        {
            TrackStepEntered(
                scheduleIndex,
                candidateSequence,
                ExecutionStepKind.OutputFactory,
                nodeIndex: -1);
        }

        TOutput output;
        try
        {
            // Output factories participate in Core tracking but deliberately have no probe
            // boundary, because INodeProbe observes only the compiled node array.
            output = ((ScheduleOutput<TInput, TOutput>)compiled.OutputFactory!)(in input);
        }
        catch (Exception error)
        {
            if (trackNodes)
            {
                TrackStepFaulted();
            }

            return CompleteFaultedInvocation<TOutput>(
                compiled,
                handle.Plan,
                candidateSequence,
                RuntimeFaultKind.ScheduleOutputFactory,
                nodeIndex: null,
                error);
        }

        return CompleteSuccessfulInvocation(
            compiled,
            handle.Plan.Id,
            candidateSequence,
            output,
            completeTrackedOutput: trackNodes);
    }

    private RunResult<TOutput> CompleteSuccessfulInvocation<TOutput>(
        CompiledSchedule compiled,
        ScheduleId scheduleId,
        long candidateSequence,
        TOutput output,
        bool completeTrackedOutput)
    {
        if (completeTrackedOutput)
        {
            TrackStepCompleted(
                compiled.ScheduleIndex,
                candidateSequence,
                ExecutionStepKind.OutputFactory,
                nodeIndex: -1);
        }

        RuntimeFault? publishFault = null;
        TaskCompletionSource<object?>? waiter = null;
        lock (_lifecycleGate)
        {
            // Once admitted, an Invocation finishes even if Stop or a background fault wins
            // during project execution. Its successful completion is recorded first.
            compiled.LastCompletedSequence = candidateSequence;
            PublishDiagnosticsChangeUnderLock();
            if (_pendingRuntimeFault is not null)
            {
                publishFault = CommitPendingRuntimeFaultUnderLock();
            }
            else
            {
                waiter = ReleaseActiveInvocationUnderLock();
            }
        }

        if (publishFault is not null)
        {
            waiter = PublishFaultAndReleaseInvocation(publishFault);
        }

        waiter?.TrySetResult(null);
        return RunResult<TOutput>.FromCompleted(scheduleId, candidateSequence, output);
    }

    internal RuntimeFault? GetScheduleFault(CompiledSchedule compiled)
    {
        lock (_lifecycleGate)
        {
            return compiled.Fault;
        }
    }

    private RunResult<TOutput> CompleteFaultedInvocation<TOutput>(
        CompiledSchedule compiled,
        SchedulePlan plan,
        long candidateSequence,
        RuntimeFaultKind kind,
        int? nodeIndex,
        Exception error)
    {
        RuntimeFault fault;
        TaskCompletionSource<object?>? waiter = null;
        bool publishRuntimeFault = false;
        lock (_lifecycleGate)
        {
            if (_pendingRuntimeFault is not null)
            {
                fault = CommitPendingRuntimeFaultUnderLock();
                publishRuntimeFault = true;
            }
            else
            {
                fault = kind == RuntimeFaultKind.ScheduleNode
                    ? RuntimeFault.FromScheduleNode(
                        plan.Id,
                        compiled.LastCompletedSequence,
                        candidateSequence,
                        plan.Nodes[nodeIndex!.Value].Id,
                        error)
                    : RuntimeFault.FromScheduleOutputFactory(
                        plan.Id,
                        compiled.LastCompletedSequence,
                        candidateSequence,
                        error);

                compiled.LastFault = fault;
                switch (compiled.FailurePolicy)
                {
                    case ScheduleFailurePolicy.StopSchedule:
                        compiled.Fault = fault;
                        waiter = ReleaseActiveInvocationUnderLock();
                        break;
                    case ScheduleFailurePolicy.Retryable:
                        waiter = ReleaseActiveInvocationUnderLock();
                        break;
                    case ScheduleFailurePolicy.StopRuntime:
                        _runtimeFault = fault;
                        _scheduleAdmissionOpen = false;
                        _operationAdmissionOpen = false;
                        if (_lifecycleState == RuntimeState.Running)
                        {
                            _lifecycleState = RuntimeState.Faulted;
                        }

                        publishRuntimeFault = true;
                        break;
                    default:
                        throw new InvalidOperationException(
                            "The compiled Schedule has an unknown failure policy.");
                }

                PublishDiagnosticsChangeUnderLock();
            }
        }

        if (publishRuntimeFault)
        {
            waiter = PublishFaultAndReleaseInvocation(fault);
        }

        waiter?.TrySetResult(null);
        return RunResult<TOutput>.FromFault(fault);
    }

    private RuntimeFault CommitPendingRuntimeFaultUnderLock()
    {
        RuntimeFault fault = _pendingRuntimeFault!;
        _pendingRuntimeFault = null;
        _runtimeFault = fault;
        if (_lifecycleState == RuntimeState.Running)
        {
            _lifecycleState = RuntimeState.Faulted;
        }

        PublishDiagnosticsChangeUnderLock();

        return fault;
    }

    private TaskCompletionSource<object?>? ReleaseActiveInvocationUnderLock()
    {
        _invocationActive = false;
        _activeInvocationThreadId = 0;
        TaskCompletionSource<object?>? waiter = _activeInvocationCompletion;
        _activeInvocationCompletion = null;
        return waiter;
    }

    private TaskCompletionSource<object?>? PublishFaultAndReleaseInvocation(
        RuntimeFault fault)
    {
        // Keep the Invocation active until the committed fault is externally visible. A Stop
        // entering in this window therefore joins the same active drain.
        _faultCompletion.TrySetResult(fault);
        lock (_lifecycleGate)
        {
            return ReleaseActiveInvocationUnderLock();
        }
    }
}

}
