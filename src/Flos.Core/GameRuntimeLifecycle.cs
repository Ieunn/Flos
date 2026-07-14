using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Flos
{

public sealed partial class GameRuntime : IAsyncDisposable
{
    private static readonly AsyncLocal<object?> RuntimeOwnedCallback =
        new AsyncLocal<object?>();

    private readonly object _lifecycleGate = new object();
    private readonly object _runtimeOwnedCallbackToken = new object();
    private readonly HashSet<object> _ownedReferences =
        new HashSet<object>(ReferenceIdentityComparer.Instance);
    private readonly TaskCompletionSource<object?> _shutdownCompletion =
        new TaskCompletionSource<object?>(
            TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<RuntimeFault> _faultCompletion =
        new TaskCompletionSource<RuntimeFault>(
            TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly List<Exception> _startupPostPrimaryErrors =
        new List<Exception>();

    private RuntimeState _lifecycleState;
    private RuntimeState _shutdownTarget;
    private CancellationTokenSource? _startupStopSource;
    private CancellationTokenSource? _linkedStartupSource;
    private bool _operationAdmissionOpen;
    private bool _startupShutdownRequested;
    private bool _startupRollbackStarted;
    private bool _startupInternalCancellationRequested;
    private TaskCompletionSource<object?>? _startupCancellationDispatchCompletion;
    private Exception? _startupCancellationError;
    private Exception? _startupPrimaryException;
    private bool _startupPrimaryIsRuntimeFault;
    private RuntimeFault? _runtimeFault;

    /// <summary>
    /// Gets the stable one-shot Task that succeeds with the first committed Runtime fault.
    /// </summary>
    /// <remarks>
    /// A terminal Runtime with no Runtime fault cancels this Task after all accepted work and
    /// cleanup finish, including when cleanup itself reports an AggregateException.
    /// </remarks>
    public Task<RuntimeFault> WhenFaulted => _faultCompletion.Task;

    /// <summary>Gets a coherent snapshot of the current lifecycle state.</summary>
    public RuntimeState State
    {
        get
        {
            lock (_lifecycleGate)
            {
                return _lifecycleState;
            }
        }
    }

    /// <summary>Gets the first committed Runtime fault, or null before one commits.</summary>
    public RuntimeFault? Fault
    {
        get
        {
            lock (_lifecycleGate)
            {
                return _runtimeFault;
            }
        }
    }

    /// <summary>
    /// Starts Modules once in the exact stable topology exposed by <see cref="RuntimePlan"/>.
    /// </summary>
    /// <param name="startupCancellation">
    /// A caller-owned token linked with an internal Stop request for this startup attempt.
    /// </param>
    /// <returns>
    /// The accepted Start call's Task, which may be awaited repeatedly and completes only
    /// after startup or complete rollback.
    /// </returns>
    /// <remarks>
    /// True linked-token cancellation with error-free rollback produces a canceled Task.
    /// Non-cancellation failure, or cancellation with rollback errors, produces a faulted
    /// Task with <see cref="LifecycleStartException"/>. The node probe attaches before any
    /// Module starts; attach failures are isolated and recorded in diagnostics. Project
    /// callback exceptions never escape this method entry synchronously. Start begins on the
    /// caller's current thread; Core captures no synchronization context, so after an incomplete
    /// await the continuation and later Module hooks may run on another thread. The first
    /// background-operation fault that commits the Runtime fault during startup is also
    /// published through <see cref="WhenFaulted"/>; startup operation faults are projected by
    /// this Task as either the primary startup error or a rollback error.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The Runtime is disposed.</exception>
    /// <exception cref="InvalidOperationException">The one-shot Runtime is not Ready.</exception>
    public Task StartAsync(CancellationToken startupCancellation = default)
    {
        CancellationToken linkedToken;
        lock (_lifecycleGate)
        {
            if (_lifecycleState == RuntimeState.Disposed)
            {
                throw new ObjectDisposedException(nameof(GameRuntime));
            }

            if (_lifecycleState != RuntimeState.Ready)
            {
                throw new InvalidOperationException(
                    "A Runtime can start only once from the Ready state.");
            }

            var stopSource = new CancellationTokenSource();
            CancellationTokenSource linkedSource;
            try
            {
                linkedSource = CancellationTokenSource.CreateLinkedTokenSource(
                    startupCancellation,
                    stopSource.Token);
            }
            catch
            {
                stopSource.Dispose();
                throw;
            }

            _startupStopSource = stopSource;
            _linkedStartupSource = linkedSource;
            _startupShutdownRequested = false;
            _startupRollbackStarted = false;
            _startupInternalCancellationRequested = false;
            _startupCancellationDispatchCompletion = null;
            _startupCancellationError = null;
            _startupPrimaryException = null;
            _startupPrimaryIsRuntimeFault = false;
            _startupPostPrimaryErrors.Clear();
            _shutdownTarget = RuntimeState.Stopped;
            _operationAdmissionOpen = true;
            _scheduleAdmissionOpen = false;
            _lifecycleState = RuntimeState.Starting;
            PublishDiagnosticsChangeUnderLock();
            linkedToken = linkedSource.Token;
        }

        // The async method begins on the caller thread. Core selects no scheduler; only
        // incomplete awaits move continuation according to ordinary Task semantics.
        return RunStartAsync(linkedToken);
    }

    /// <summary>Requests orderly shutdown without joining the cleanup Task.</summary>
    /// <remarks>
    /// Runtime-owned callbacks and Schedule nodes use this method when they need to initiate
    /// shutdown, then return through their normal completion path. The lifecycle owner later
    /// joins the same cleanup through <see cref="StopAsync"/> or <see cref="DisposeAsync"/>.
    /// Repeated requests are idempotent.
    /// </remarks>
    public void RequestStop() =>
        _ = RequestShutdown(dispose: false, requestOnly: true);

    /// <summary>
    /// Requests non-cancelable shutdown and joins the Runtime's shared cleanup outcome.
    /// </summary>
    /// <remarks>
    /// Cleanup continues after individual failures. One or more failures fault the shared
    /// Task with one unflattened <see cref="AggregateException"/> in attempt order. Runtime-owned
    /// callbacks initiate shutdown with <see cref="RequestStop"/>; joining from their logical
    /// async flow is rejected because cleanup already joins that callback.
    /// </remarks>
    public Task StopAsync() => RequestShutdown(dispose: false, requestOnly: false);

    /// <summary>
    /// Ensures the same shared shutdown and monotonically upgrades its terminal target.
    /// </summary>
    /// <remarks>
    /// This method owns no second resource set. It joins the same cleanup and error outcome
    /// as <see cref="StopAsync"/> and makes later Stop/Dispose calls terminal no-ops.
    /// </remarks>
    public ValueTask DisposeAsync() =>
        new ValueTask(RequestShutdown(dispose: true, requestOnly: false));

    internal int GetOutstandingOperationCount(ModuleOperations operations)
    {
        lock (_lifecycleGate)
        {
            return operations.OutstandingCountUnderLock;
        }
    }

    internal bool TryStartOperation(
        ModuleOperations operations,
        string operationId,
        Func<CancellationToken, Task> operation)
    {
        OperationReservation? reservation;
        lock (_lifecycleGate)
        {
            if (!_operationAdmissionOpen ||
                (_lifecycleState != RuntimeState.Starting &&
                 _lifecycleState != RuntimeState.Running))
            {
                return false;
            }

            if (!operations.TryReserveUnderLock(operationId, out reservation))
            {
                return false;
            }
        }

        Task? task;
        try
        {
            // Reservation precedes this caller-thread invocation, so Stop can see and join
            // the factory window without Core selecting a scheduler.
            using (EnterRuntimeOwnedCallback())
            {
                task = operation(operations.Stopping);
            }
        }
        catch (Exception error)
        {
            CompleteOperation(
                reservation!,
                error,
                isReturnedTask: false,
                returnedTaskWasCanceled: false);
            return true;
        }

        if (task is null)
        {
            CompleteOperation(
                reservation!,
                error: null,
                isReturnedTask: false,
                returnedTaskWasCanceled: false);
            throw new InvalidOperationException(
                "An accepted operation delegate must return a non-null Task.");
        }

        // An incomplete async method is retained by the awaited Task's continuation. The
        // reservation count remains the single source of truth for shutdown draining.
        _ = ObserveOperationAsync(reservation!, task);

        return true;
    }

    internal void RegisterStartOwned(
        ModuleStartContext context,
        CompiledModule module,
        object resource,
        bool isAsync)
    {
        lock (_lifecycleGate)
        {
            if (_lifecycleState != RuntimeState.Starting ||
                context.IsSealedOrHookTerminal())
            {
                throw new InvalidOperationException(
                    "A ModuleStartContext cannot register ownership after its hook returns.");
            }

            if (!_ownedReferences.Add(resource))
            {
                throw new InvalidOperationException(
                    "The same reference cannot be owned more than once by one Runtime.");
            }

            // Adding the entry is the ownership-transfer linearization point. No user
            // disposal code runs while the control-state lock is held.
            module.Resources.Add(new OwnedResource(resource, isAsync));
        }
    }

    private void InitializeLifecycle()
    {
        _lifecycleState = RuntimeState.Ready;
        _shutdownTarget = RuntimeState.Stopped;
        _operationAdmissionOpen = false;
        _scheduleAdmissionOpen = false;

        CompiledModule[] modules = Compiled.Modules;
        for (int moduleIndex = 0; moduleIndex < modules.Length; moduleIndex++)
        {
            CompiledModule module = modules[moduleIndex];
            module.Operations = new ModuleOperations(this, Plan.Modules[moduleIndex].Id);
            List<OwnedResource> resources = module.Resources;
            for (int resourceIndex = 0; resourceIndex < resources.Count; resourceIndex++)
            {
                // Build validation establishes uniqueness. Recheck at the ownership boundary
                // because violating it would otherwise permit two releases of one reference.
                if (!_ownedReferences.Add(resources[resourceIndex].Value!))
                {
                    throw new InvalidOperationException(
                        "Build admitted duplicate prebuilt ownership.");
                }
            }
        }
    }

    private Task RequestShutdown(bool dispose, bool requestOnly)
    {
        if (!requestOnly &&
            ReferenceEquals(RuntimeOwnedCallback.Value, _runtimeOwnedCallbackToken))
        {
            throw new InvalidOperationException(
                "Runtime shutdown cannot be joined from Runtime-owned callback work; " +
                "call RequestStop to initiate it.");
        }

        CancellationTokenSource? cancelStartup = null;
        bool launchShutdown = false;
        Task? activeInvocationDrain = null;
        Task result;

        lock (_lifecycleGate)
        {
            if (!requestOnly &&
                _invocationActive &&
                _activeInvocationThreadId == Environment.CurrentManagedThreadId)
            {
                throw new InvalidOperationException(
                    "Runtime shutdown cannot be joined from an active Invocation; " +
                    "call RequestStop to initiate it.");
            }

            switch (_lifecycleState)
            {
                case RuntimeState.Disposed:
                    // Terminal state commits before the shared completion is published
                    // outside this gate. A caller in that window must still join cleanup
                    // (and observe its error); only a fully published terminal Runtime is
                    // the documented no-op.
                    return _shutdownCompletion.Task.IsCompleted
                        ? Task.CompletedTask
                        : _shutdownCompletion.Task;

                case RuntimeState.Stopped:
                    if (dispose)
                    {
                        _lifecycleState = RuntimeState.Disposed;
                        PublishDiagnosticsChangeUnderLock();
                    }

                    return _shutdownCompletion.Task;

                case RuntimeState.Stopping:
                    if (dispose)
                    {
                        _shutdownTarget = RuntimeState.Disposed;
                    }

                    return _shutdownCompletion.Task;

                case RuntimeState.Starting:
                    _operationAdmissionOpen = false;
                    _scheduleAdmissionOpen = false;
                    _startupShutdownRequested = true;
                    if (dispose)
                    {
                        _shutdownTarget = RuntimeState.Disposed;
                    }

                    if (!_startupRollbackStarted)
                    {
                        cancelStartup = PrepareStartupCancellationUnderLock();
                    }

                    result = _shutdownCompletion.Task;
                    break;

                case RuntimeState.Ready:
                case RuntimeState.Running:
                case RuntimeState.Faulted:
                    _operationAdmissionOpen = false;
                    _scheduleAdmissionOpen = false;
                    _shutdownTarget = dispose
                        ? RuntimeState.Disposed
                        : RuntimeState.Stopped;
                    _lifecycleState = RuntimeState.Stopping;
                    PublishDiagnosticsChangeUnderLock();
                    if (_invocationActive)
                    {
                        _activeInvocationCompletion ??=
                            new TaskCompletionSource<object?>(
                                TaskCreationOptions.RunContinuationsAsynchronously);
                        activeInvocationDrain = _activeInvocationCompletion.Task;
                    }

                    launchShutdown = true;
                    result = _shutdownCompletion.Task;
                    break;

                default:
                    throw new InvalidOperationException("Unknown Runtime lifecycle state.");
            }
        }

        if (cancelStartup is not null)
        {
            DispatchStartupCancellation(cancelStartup);
        }

        if (launchShutdown)
        {
            _ = RunShutdownAsync(activeInvocationDrain);
        }

        return result;
    }

    private async Task RunStartAsync(CancellationToken startupCancellation)
    {
        Exception startError;
        bool startErrorIsRuntimeFault;

        try
        {
            lock (_lifecycleGate)
            {
                ThrowIfStartupCannotContinueUnderLock(startupCancellation);
            }

            AttachNodeProbe();

            // A probe may request stop. Recheck before admitting the first Module hook.
            lock (_lifecycleGate)
            {
                ThrowIfStartupCannotContinueUnderLock(startupCancellation);
            }

            CompiledModule[] modules = Compiled.Modules;
            for (int moduleIndex = 0; moduleIndex < modules.Length; moduleIndex++)
            {
                startupCancellation.ThrowIfCancellationRequested();
                CompiledModule module = modules[moduleIndex];
                var context = new ModuleStartContext(this, module);
                try
                {
                    ModuleStartHook? hook = module.StartHook;
                    if (hook is not null)
                    {
                        Task completion;
                        using (EnterRuntimeOwnedCallback())
                        {
                            completion = hook(context, startupCancellation) ??
                                throw new InvalidOperationException(
                                    "A Module Start hook returned null.");
                        }

                        lock (_lifecycleGate)
                        {
                            context.TrackHookCompletion(completion);
                        }

                        await completion.ConfigureAwait(false);
                    }
                }
                finally
                {
                    lock (_lifecycleGate)
                    {
                        context.Seal();
                    }
                }

                lock (_lifecycleGate)
                {
                    module.IsStarted = true;
                    ThrowIfStartupCannotContinueUnderLock(startupCancellation);
                }
            }

            lock (_lifecycleGate)
            {
                // A final operation fault and the Running commit are ordered here. The
                // winner determines whether Start rolls back or the fault observes Running.
                ThrowIfStartupCannotContinueUnderLock(startupCancellation);
                _lifecycleState = RuntimeState.Running;
                _scheduleAdmissionOpen = true;
                PublishDiagnosticsChangeUnderLock();
            }

            DisposeStartupSources();
            return;
        }
        catch (Exception error)
        {
            lock (_lifecycleGate)
            {
                _operationAdmissionOpen = false;
                _scheduleAdmissionOpen = false;
                if (_startupPrimaryException is null)
                {
                    _startupPrimaryException = error;
                    _startupPrimaryIsRuntimeFault = false;
                }
                else if (_startupPrimaryIsRuntimeFault &&
                         !IsExpectedPostPrimaryStartupExitUnderLock(error))
                {
                    // The background fault remains Start's primary, but a later genuine
                    // hook fault is still surfaced at its deterministic pre-cleanup point.
                    _startupPostPrimaryErrors.Add(error);
                }

                startError = _startupPrimaryException;
                startErrorIsRuntimeFault = _startupPrimaryIsRuntimeFault;
                // Publishing rollback ownership under the same gate prevents a late Stop
                // from dispatching a second internal startup cancellation.
                _startupRollbackStarted = true;
            }
        }

        await AwaitStartupCancellationDispatchAsync().ConfigureAwait(false);
        Exception primaryException = startErrorIsRuntimeFault
            ? startError
            : NormalizeStartPrimary(startError, startupCancellation);
        List<Exception> rollbackExceptions =
            await RollbackStartAsync().ConfigureAwait(false);
        FinishStartRollback();

        if (primaryException is OperationCanceledException cancellation &&
            !startErrorIsRuntimeFault &&
            startupCancellation.IsCancellationRequested &&
            rollbackExceptions.Count == 0)
        {
            // Throwing an OCE tied to an actually canceled token gives the returned Task
            // the Canceled state without losing the complete-rollback ordering above.
            throw cancellation;
        }

        throw new LifecycleStartException(primaryException, rollbackExceptions);
    }

    private void ThrowIfStartupCannotContinueUnderLock(
        CancellationToken startupCancellation)
    {
        if (_startupPrimaryException is not null)
        {
            // The cached project exception is data for RuntimeFault/Start projection. An
            // internal marker exits startup without rethrowing and rewriting that object's
            // original stack trace.
            throw new StartupFaultCommittedException();
        }

        if (_startupShutdownRequested)
        {
            throw new OperationCanceledException(startupCancellation);
        }

        startupCancellation.ThrowIfCancellationRequested();
    }

    private static Exception NormalizeStartPrimary(
        Exception error,
        CancellationToken startupCancellation)
    {
        if (error is OperationCanceledException cancellation &&
            startupCancellation.IsCancellationRequested)
        {
            if (cancellation.CancellationToken == startupCancellation)
            {
                return cancellation;
            }

            return new OperationCanceledException(
                cancellation.Message,
                cancellation,
                startupCancellation);
        }

        return error;
    }

    private async Task<List<Exception>> RollbackStartAsync()
    {
        var errors = new List<Exception>();
        CompiledModule[] modules = Compiled.Modules;

        lock (_lifecycleGate)
        {
            if (_startupCancellationError is not null)
            {
                errors.Add(_startupCancellationError);
            }

            for (int errorIndex = 0;
                 errorIndex < _startupPostPrimaryErrors.Count;
                 errorIndex++)
            {
                errors.Add(_startupPostPrimaryErrors[errorIndex]);
            }
        }

        // One reverse compiled traversal is the cross-Module invariant. Unstarted and
        // failed-current Modules skip their Stop hook but still cancel/join operations and
        // release transferred entries at their own position.
        for (int moduleIndex = modules.Length - 1; moduleIndex >= 0; moduleIndex--)
        {
            await CleanupModuleAsync(
                    modules[moduleIndex],
                    includeStartupOperationErrors: true,
                    errors)
                .ConfigureAwait(false);
        }

        return errors;
    }

    private bool IsExpectedPostPrimaryStartupExitUnderLock(Exception error)
    {
        if (error is StartupFaultCommittedException ||
            ReferenceEquals(error, _startupPrimaryException))
        {
            return true;
        }

        // Background-fault cancellation is a control signal for the current hook. As with
        // ordinary startup cancellation, an OCE is expected only when that linked token has
        // actually been canceled; it is not a second fault projection.
        return error is OperationCanceledException &&
            _linkedStartupSource?.IsCancellationRequested == true;
    }

    private async Task AwaitStartupCancellationDispatchAsync()
    {
        Task? dispatch;
        lock (_lifecycleGate)
        {
            dispatch = _startupCancellationDispatchCompletion?.Task;
        }

        if (dispatch is not null)
        {
            await dispatch.ConfigureAwait(false);
        }
    }

    private async Task RunShutdownAsync(Task? activeInvocationDrain)
    {
        if (activeInvocationDrain is not null)
        {
            await activeInvocationDrain.ConfigureAwait(false);
        }

        List<Exception> errors = await CleanupAllModulesAsync().ConfigureAwait(false);
        CancellationTokenSource? stopSource;
        CancellationTokenSource? linkedSource;
        bool cancelFaultSignal;

        lock (_lifecycleGate)
        {
            _lifecycleState = _shutdownTarget;
            PublishDiagnosticsChangeUnderLock();
            stopSource = _startupStopSource;
            linkedSource = _linkedStartupSource;
            _startupStopSource = null;
            _linkedStartupSource = null;
            cancelFaultSignal = _runtimeFault is null;
            ReleaseTerminalReferencesUnderLock();
        }

        linkedSource?.Dispose();
        stopSource?.Dispose();

        // Both terminal signal publications happen after the state commit and outside the
        // gate. Fault classification precedes reservation drain, so no accepted late fault
        // can race this cancellation after cleanup has finished.
        if (cancelFaultSignal)
        {
            _faultCompletion.TrySetCanceled();
        }

        if (errors.Count == 0)
        {
            _shutdownCompletion.TrySetResult(null);
        }
        else
        {
            _shutdownCompletion.TrySetException(new AggregateException(errors));
        }
    }

    private async Task<List<Exception>> CleanupAllModulesAsync()
    {
        var errors = new List<Exception>();
        CompiledModule[] modules = Compiled.Modules;
        for (int moduleIndex = modules.Length - 1; moduleIndex >= 0; moduleIndex--)
        {
            await CleanupModuleAsync(
                    modules[moduleIndex],
                    includeStartupOperationErrors: false,
                    errors)
                .ConfigureAwait(false);
        }

        return errors;
    }

    private async Task CleanupModuleAsync(
        CompiledModule module,
        bool includeStartupOperationErrors,
        List<Exception> errors)
    {
        ModuleOperations operations = module.Operations!;
        OperationSeal seal;
        lock (_lifecycleGate)
        {
            seal = operations.SealUnderLock();
        }

        if (seal.CancelStopping)
        {
            try
            {
                // User cancellation callbacks never run while the control-state gate is held.
                using (EnterRuntimeOwnedCallback())
                {
                    operations.CancelStopping();
                }
            }
            catch (Exception error)
            {
                errors.Add(error);
            }
        }

        if (module.IsStarted)
        {
            await InvokeStopHookAsync(module, errors).ConfigureAwait(false);
            module.IsStarted = false;
        }

        // The drain includes accepted factories that have not returned a Task yet. Observer
        // completion performs fault handoff before it completes this Task.
        await seal.Drained.ConfigureAwait(false);

        if (includeStartupOperationErrors)
        {
            lock (_lifecycleGate)
            {
                operations.AppendStartupFaultsUnderLock(errors);
            }
        }

        await ReleaseResourcesAsync(
                module,
                errors)
            .ConfigureAwait(false);
        operations.DisposeStoppingSource();
    }

    private async Task InvokeStopHookAsync(
        CompiledModule module,
        List<Exception> errors)
    {
        ModuleStopHook? hook = module.StopHook;
        if (hook is null)
        {
            return;
        }

        try
        {
            Task returned;
            using (EnterRuntimeOwnedCallback())
            {
                returned = hook() ??
                    throw new InvalidOperationException(
                        "A Module Stop hook returned null.");
            }

            await returned.ConfigureAwait(false);
        }
        catch (Exception error)
        {
            errors.Add(error);
        }
    }

    private async Task ReleaseResourcesAsync(
        CompiledModule module,
        List<Exception> errors)
    {
        List<OwnedResource> resources = module.Resources;
        for (int resourceIndex = resources.Count - 1; resourceIndex >= 0; resourceIndex--)
        {
            OwnedResource resource = resources[resourceIndex];
            if (resource.IsReleased)
            {
                continue;
            }

            // Mark before invoking project code so reentrancy can never release twice.
            resource.IsReleased = true;
            object value = resource.Value!;
            resource.Value = null;
            try
            {
                if (resource.IsAsync)
                {
                    ValueTask returned;
                    using (EnterRuntimeOwnedCallback())
                    {
                        returned = ((IAsyncDisposable)value).DisposeAsync();
                    }

                    await returned.ConfigureAwait(false);
                }
                else
                {
                    using (EnterRuntimeOwnedCallback())
                    {
                        ((IDisposable)value).Dispose();
                    }
                }
            }
            catch (Exception error)
            {
                errors.Add(error);
            }
        }
    }

    private async Task ObserveOperationAsync(
        OperationReservation reservation,
        Task operation)
    {
        try
        {
            await operation.ConfigureAwait(false);
            CompleteOperation(
                reservation,
                error: null,
                isReturnedTask: true,
                returnedTaskWasCanceled: false);
        }
        catch (Exception error)
        {
            CompleteOperation(
                reservation,
                error,
                isReturnedTask: true,
                returnedTaskWasCanceled: operation.IsCanceled);
        }
    }

    private void CompleteOperation(
        OperationReservation reservation,
        Exception? error,
        bool isReturnedTask,
        bool returnedTaskWasCanceled)
    {
        RuntimeFault? publishFault = null;
        CancellationTokenSource? cancelStartup = null;
        OperationRelease release = default;
        bool releaseAfterFaultPublication = false;

        lock (_lifecycleGate)
        {
            if (reservation.IsReleased)
            {
                return;
            }

            bool expectedCancellation = IsExpectedOperationCancellation(
                reservation.Owner.Stopping,
                error,
                isReturnedTask,
                returnedTaskWasCanceled);
            if (error is not null && !expectedCancellation)
            {
                OperationFaultRecord? startupRecord = null;
                if (_lifecycleState == RuntimeState.Starting)
                {
                    startupRecord = reservation.Owner.RecordStartupFaultUnderLock(
                        reservation,
                        error);
                }

                if (_runtimeFault is null && _pendingRuntimeFault is null)
                {
                    RuntimeFault fault = RuntimeFault.FromBackgroundOperation(
                        reservation.Owner.ModuleId,
                        reservation.OperationId,
                        error);
                    _operationAdmissionOpen = false;
                    _scheduleAdmissionOpen = false;

                    if (_invocationActive &&
                        (_lifecycleState == RuntimeState.Running ||
                         _lifecycleState == RuntimeState.Stopping))
                    {
                        // The Invocation return boundary owns first-fault publication and
                        // preserves a successfully produced output when project execution wins.
                        _pendingRuntimeFault = fault;
                    }
                    else
                    {
                        _runtimeFault = fault;

                        if (_lifecycleState == RuntimeState.Starting)
                        {
                            bool linkedCancellationAlreadyWon =
                                _linkedStartupSource?.IsCancellationRequested == true;
                            if (_startupPrimaryException is null &&
                                !_startupShutdownRequested &&
                                !_startupRollbackStarted &&
                                !linkedCancellationAlreadyWon)
                            {
                                _startupPrimaryException = error;
                                _startupPrimaryIsRuntimeFault = true;
                                if (startupRecord is not null)
                                {
                                    startupRecord.IsStartupPrimary = true;
                                }
                            }

                            if (!_startupRollbackStarted)
                            {
                                cancelStartup = PrepareStartupCancellationUnderLock();
                            }
                        }
                        else if (_lifecycleState == RuntimeState.Running)
                        {
                            _lifecycleState = RuntimeState.Faulted;
                        }
                        // Stopping remains Stopping when shutdown won the shared gate.

                        publishFault = fault;
                        PublishDiagnosticsChangeUnderLock();
                    }
                }
            }

            // Keep the first fault's reservation live through lock-external publication.
            // A shutdown that seals in this window must join the reservation instead of
            // reaching its terminal completion while the fixed fault channel is pending.
            releaseAfterFaultPublication = publishFault is not null;
            if (!releaseAfterFaultPublication)
            {
                release = reservation.Owner.ReleaseUnderLock(reservation);
            }
        }

        if (publishFault is not null)
        {
            _faultCompletion.TrySetResult(publishFault);
        }

        if (cancelStartup is not null)
        {
            DispatchStartupCancellation(cancelStartup);
        }

        if (releaseAfterFaultPublication)
        {
            lock (_lifecycleGate)
            {
                release = reservation.Owner.ReleaseUnderLock(reservation);
            }
        }

        release.DrainedCompletion?.TrySetResult(null);
    }

    private static bool IsExpectedOperationCancellation(
        CancellationToken stopping,
        Exception? error,
        bool isReturnedTask,
        bool returnedTaskWasCanceled)
    {
        if (!stopping.IsCancellationRequested ||
            error is not OperationCanceledException cancellation)
        {
            return false;
        }

        // A faulted Task may carry an OCE as ordinary error data. Only Task's Canceled
        // terminal state proves that the returned async operation took a cancellation path.
        // A synchronous factory throw has no Task state, so require the exact supplied token.
        return isReturnedTask
            ? returnedTaskWasCanceled
            : cancellation.CancellationToken == stopping;
    }

    private CancellationTokenSource? PrepareStartupCancellationUnderLock()
    {
        if (_startupInternalCancellationRequested || _startupStopSource is null)
        {
            return null;
        }

        _startupInternalCancellationRequested = true;
        _startupCancellationDispatchCompletion =
            new TaskCompletionSource<object?>(
                TaskCreationOptions.RunContinuationsAsynchronously);
        return _startupStopSource;
    }

    private void DispatchStartupCancellation(CancellationTokenSource source)
    {
        try
        {
            using (EnterRuntimeOwnedCallback())
            {
                source.Cancel();
            }
        }
        catch (Exception error)
        {
            lock (_lifecycleGate)
            {
                _startupCancellationError = error;
            }
        }
        finally
        {
            TaskCompletionSource<object?>? completion;
            lock (_lifecycleGate)
            {
                completion = _startupCancellationDispatchCompletion;
            }

            completion?.TrySetResult(null);
        }
    }

    private void FinishStartRollback()
    {
        CancellationTokenSource? stopSource;
        CancellationTokenSource? linkedSource;
        bool cancelFaultSignal;
        lock (_lifecycleGate)
        {
            _lifecycleState = _shutdownTarget == RuntimeState.Disposed
                ? RuntimeState.Disposed
                : RuntimeState.Stopped;
            PublishDiagnosticsChangeUnderLock();
            stopSource = _startupStopSource;
            linkedSource = _linkedStartupSource;
            _startupStopSource = null;
            _linkedStartupSource = null;
            cancelFaultSignal = _runtimeFault is null;
            ReleaseTerminalReferencesUnderLock();
        }

        linkedSource?.Dispose();
        stopSource?.Dispose();

        if (cancelFaultSignal)
        {
            _faultCompletion.TrySetCanceled();
        }

        // Joining Stop/Dispose observes completion but does not receive startup errors a
        // second time; those remain the independent StartAsync projection.
        _shutdownCompletion.TrySetResult(null);
    }

    private void DisposeStartupSources()
    {
        CancellationTokenSource? stopSource;
        CancellationTokenSource? linkedSource;
        lock (_lifecycleGate)
        {
            stopSource = _startupStopSource;
            linkedSource = _linkedStartupSource;
            _startupStopSource = null;
            _linkedStartupSource = null;
        }

        linkedSource?.Dispose();
        stopSource?.Dispose();
    }

    private RuntimeOwnedCallbackScope EnterRuntimeOwnedCallback() =>
        new RuntimeOwnedCallbackScope(_runtimeOwnedCallbackToken);

    private void ReleaseTerminalReferencesUnderLock()
    {
        _ownedReferences.Clear();
        _startupPostPrimaryErrors.Clear();
        _startupCancellationDispatchCompletion = null;
        _startupCancellationError = null;
        _startupPrimaryException = null;
        Volatile.Write(ref _nodeProbe, null);
        Compiled.ReleaseTerminalReferencesUnderLock();
    }

    private sealed class StartupFaultCommittedException : Exception
    {
    }

    private readonly struct RuntimeOwnedCallbackScope : IDisposable
    {
        private readonly object? _previous;

        internal RuntimeOwnedCallbackScope(object token)
        {
            _previous = RuntimeOwnedCallback.Value;
            RuntimeOwnedCallback.Value = token;
        }

        public void Dispose() => RuntimeOwnedCallback.Value = _previous;
    }
}

}
