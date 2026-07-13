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

    /// <summary>Sequential Invocations may run on different managed threads.</summary>
    SerializedAnyThread = 1
}

/// <summary>Identifies which value, if any, is carried by a Schedule run outcome.</summary>
public enum RunStatus : byte
{
    /// <summary>The default, non-Core-produced outcome.</summary>
    Invalid = 0,

    /// <summary>All nodes and the output factory completed and committed.</summary>
    Completed = 1,

    /// <summary>The outcome carries the Runtime's first cached fault.</summary>
    Faulted = 2
}

/// <summary>Carries one successfully committed opaque Schedule output.</summary>
/// <typeparam name="TOutput">The project-defined opaque output type.</typeparam>
public readonly struct CompletedRun<TOutput>
{
    internal CompletedRun(ScheduleId scheduleId, long sequence, TOutput output)
    {
        ScheduleId = scheduleId;
        Sequence = sequence;
        Output = output;
    }

    /// <summary>Gets the stable Schedule ID that committed this output.</summary>
    public ScheduleId ScheduleId { get; }

    /// <summary>Gets this Schedule's committed zero-based sequence.</summary>
    public long Sequence { get; }

    /// <summary>
    /// Gets the exact opaque project value returned by the output factory.
    /// </summary>
    /// <remarks>Core does not copy, freeze, pool, own, or extend this value's lifetime.</remarks>
    public TOutput Output { get; }
}

/// <summary>Discriminates a completed Schedule output from the Runtime's cached fault.</summary>
/// <typeparam name="TOutput">The project-defined opaque output type.</typeparam>
public readonly struct RunOutcome<TOutput>
{
    private readonly CompletedRun<TOutput> _completed;
    private readonly RuntimeFault? _fault;

    private RunOutcome(
        RunStatus status,
        CompletedRun<TOutput> completed,
        RuntimeFault? fault)
    {
        Status = status;
        _completed = completed;
        _fault = fault;
    }

    /// <summary>Gets the active outcome arm; default is <see cref="RunStatus.Invalid"/>.</summary>
    public RunStatus Status { get; }

    /// <summary>Attempts to read the completed-output arm.</summary>
    /// <param name="completed">The committed value, or default when false.</param>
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

    /// <summary>Attempts to read the cached-fault arm.</summary>
    /// <param name="fault">The cached Runtime fault, or null when false.</param>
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

    internal static RunOutcome<TOutput> FromCompleted(
        ScheduleId scheduleId,
        long sequence,
        TOutput output) =>
        new RunOutcome<TOutput>(
            RunStatus.Completed,
            new CompletedRun<TOutput>(scheduleId, sequence, output),
            fault: null);

    internal static RunOutcome<TOutput> FromFault(RuntimeFault fault) =>
        new RunOutcome<TOutput>(RunStatus.Faulted, default, fault);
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

    /// <summary>Executes the precompiled node array once and returns its committed outcome.</summary>
    /// <param name="input">The opaque project input passed unchanged to every node.</param>
    /// <returns>A Core-produced Completed or Faulted outcome; never Invalid.</returns>
    /// <exception cref="ObjectDisposedException">The Runtime is Disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// The Runtime is not executable, another Invocation is active, the bound thread is
    /// violated, the sequence is exhausted, or the call is reentrant.
    /// </exception>
    public RunOutcome<TOutput> TryRun(TInput input) =>
        _runtime.TryRunSchedule(this, input);

    internal CompiledSchedule Compiled { get; }

    internal SchedulePlan Plan { get; }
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

    internal RunOutcome<TOutput> TryRunSchedule<TInput, TOutput>(
        ScheduleHandle<TInput, TOutput> handle,
        TInput input)
    {
        CompiledSchedule compiled = handle.Compiled;
        long candidateSequence;
        int callerThreadId = Environment.CurrentManagedThreadId;

        // Admission and thread binding are one short control-plane section. Project code
        // never runs under this lock, and all Handles share these same active fields.
        lock (_lifecycleGate)
        {
            if (!ReferenceEquals(compiled.Handle, handle))
            {
                throw new InvalidOperationException(
                    "The Schedule Handle does not belong to this Runtime.");
            }

            if (_lifecycleState == RuntimeState.Faulted)
            {
                return RunOutcome<TOutput>.FromFault(_runtimeFault!);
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

            if (_invocationActive)
            {
                throw new InvalidOperationException(
                    "Schedule Invocations cannot run concurrently or reentrantly.");
            }

            if (!_scheduleAdmissionOpen)
            {
                throw new InvalidOperationException("Schedule admission is closed.");
            }

            if (compiled.LastCompletedSequence == long.MaxValue)
            {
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

        // This deliberately reacquires the control lock after admission/thread validation.
        // A background fault that wins between the two acquisitions aborts before any node.
        RuntimeFault? preExecutionFault = null;
        lock (_lifecycleGate)
        {
            if (_pendingRuntimeFault is not null)
            {
                preExecutionFault = CommitPendingRuntimeFaultUnderLock();
            }
        }

        if (preExecutionFault is not null)
        {
            PublishInvocationBoundary(preExecutionFault);
            return RunOutcome<TOutput>.FromFault(preExecutionFault);
        }

        bool trackNodes = _isNodeTrackingEnabled;
        bool probeNodes =
            (_executionObservationMode == ExecutionObservationMode.Probe ||
             _executionObservationMode == ExecutionObservationMode.TrackingAndProbe) &&
            Volatile.Read(ref _nodeProbe) is not null;
        if (!trackNodes && !probeNodes)
        {
            return ExecuteUnobservedSchedule(handle, compiled, candidateSequence, input);
        }

        return ExecuteObservedSchedule(
            handle,
            compiled,
            candidateSequence,
            input,
            trackNodes,
            probeNodes);
    }

    private RunOutcome<TOutput> ExecuteUnobservedSchedule<TInput, TOutput>(
        ScheduleHandle<TInput, TOutput> handle,
        CompiledSchedule compiled,
        long candidateSequence,
        TInput input)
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
            output = ((Func<TOutput>)compiled.OutputFactory!)();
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

    private RunOutcome<TOutput> ExecuteObservedSchedule<TInput, TOutput>(
        ScheduleHandle<TInput, TOutput> handle,
        CompiledSchedule compiled,
        long candidateSequence,
        TInput input,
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
            output = ((Func<TOutput>)compiled.OutputFactory!)();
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

    private RunOutcome<TOutput> CompleteSuccessfulInvocation<TOutput>(
        CompiledSchedule compiled,
        ScheduleId scheduleId,
        long candidateSequence,
        TOutput output,
        bool completeTrackedOutput)
    {
        RuntimeFault? publishFault = null;
        lock (_lifecycleGate)
        {
            // An admitted Invocation is allowed to finish after Stop or a during-execution
            // background fault. The completed output commits before that pending fault does.
            compiled.LastCompletedSequence = candidateSequence;
            PublishDiagnosticsChangeUnderLock();
            if (_pendingRuntimeFault is not null)
            {
                publishFault = CommitPendingRuntimeFaultUnderLock();
            }
        }

        if (completeTrackedOutput)
        {
            TrackStepCompleted(
                compiled.ScheduleIndex,
                candidateSequence,
                ExecutionStepKind.OutputFactory,
                nodeIndex: -1);
        }

        PublishInvocationBoundary(publishFault);
        return RunOutcome<TOutput>.FromCompleted(scheduleId, candidateSequence, output);
    }

    private RunOutcome<TOutput> CompleteFaultedInvocation<TOutput>(
        CompiledSchedule compiled,
        SchedulePlan plan,
        long candidateSequence,
        RuntimeFaultKind kind,
        int? nodeIndex,
        Exception error)
    {
        RuntimeFault fault;
        RuntimeFault? publishFault = null;
        lock (_lifecycleGate)
        {
            if (_pendingRuntimeFault is not null)
            {
                fault = CommitPendingRuntimeFaultUnderLock();
                publishFault = fault;
            }
            else if (_runtimeFault is not null)
            {
                fault = _runtimeFault;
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
                _runtimeFault = fault;
                _scheduleAdmissionOpen = false;
                _operationAdmissionOpen = false;
                if (_lifecycleState == RuntimeState.Running)
                {
                    _lifecycleState = RuntimeState.Faulted;
                }

                publishFault = fault;
                PublishDiagnosticsChangeUnderLock();
            }
        }

        PublishInvocationBoundary(publishFault);
        return RunOutcome<TOutput>.FromFault(fault);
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

    private void PublishInvocationBoundary(RuntimeFault? fault)
    {
        TaskCompletionSource<object?>? waiter = null;
        RuntimeFault? boundaryFault = fault;
        if (boundaryFault is null)
        {
            lock (_lifecycleGate)
            {
                // This is the final control-lock recheck before releasing admission. It
                // catches a background fault that arrived after output/sequence commit.
                if (_pendingRuntimeFault is not null)
                {
                    boundaryFault = CommitPendingRuntimeFaultUnderLock();
                }
                else
                {
                    waiter = ReleaseActiveInvocationUnderLock();
                }
            }
        }

        // Keep the Invocation active until a newly committed fault is visible. A Stop that
        // enters during lock-external publication therefore joins the same active drain.
        if (boundaryFault is not null)
        {
            _faultCompletion.TrySetResult(boundaryFault);

            lock (_lifecycleGate)
            {
                waiter = ReleaseActiveInvocationUnderLock();
            }
        }

        // The waiter that can resume terminal cleanup is always published second. Both
        // signals use asynchronous continuations and neither is completed under the gate.
        waiter?.TrySetResult(null);
    }
}

}
