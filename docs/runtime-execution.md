# Runtime and execution

[Guidebook](README.md) · [简体中文](runtime-execution.zh-CN.md)

`Flos.Core` separates asynchronous lifecycle management from synchronous game-logic execution.
This chapter describes the boundary between them.

## Runtime lifecycle

A newly built Runtime begins in `Ready`. `StartAsync` starts Modules in compiled dependency order.
If startup fails or shutdown is requested during startup, the Runtime rolls back every Module that
reached the corresponding cleanup boundary. A successful startup enters `Running`.

If an `INodeProbe` was configured, an accepted `StartAsync` invokes its `OnAttached` callback while
the Runtime is Starting, before any Module start hook or node boundary. A probe callback failure is
isolated and disables that probe; it does not fail startup. Disposing a Runtime directly from Ready
does not attach the probe.

`RequestStop` closes new execution and operation admission and initiates cleanup without joining
it. `StopAsync` requests the same transition and waits for accepted work, reverse-order Module
shutdown, and owned-resource release. `DisposeAsync` performs the required stop work and ends in
`Disposed`. Cleanup already in progress is shared by later stop or dispose calls.

For each Module, cleanup seals and cancels `ModuleOperations`, invokes the stop hook for a Module
that started successfully, joins every accepted operation, and releases resources in last-in,
first-out order. Modules are visited in reverse compiled dependency order. Individual failures are
collected while the remaining cleanup continues. Terminal cleanup also releases internal
references to hooks, node targets, completion factories, resources, probes, and cancellation
sources.

An external stop request may arrive while an invocation is active; it closes admission and waits
for that invocation boundary before cleanup. Schedule nodes and Runtime-owned hooks, operation
delegates, cancellation callbacks, and resource disposal can call `RequestStop`, then complete
through their normal path. `StopAsync` and `DisposeAsync` are lifecycle-owner join operations. A
same-Runtime join from an owned callback throws `InvalidOperationException` and follows the
callback's established failure channel because cleanup already joins that callback.

Startup cancellation applies to startup. Once cleanup begins, callers cannot cancel the required
cleanup sequence through the Runtime API.

## Modules and managed operations

A Module describes lifetime and ownership. Lifecycle hooks return ordinary `Task` values. Its
start hook receives a `ModuleStartContext`, which can take ownership of resources and exposes that
Module's `ModuleOperations` set.

The start context belongs to the structured execution of its hook. Ownership calls that reach the
Runtime before the hook's terminal seal transfer immediately; retained or concurrently racing use
has no supported lifetime. Services that need to start work after startup retain
`ModuleOperations` directly.

`ModuleOperations.TryStart` admits an asynchronous operation that the Runtime will observe and join
during shutdown. The operation delegate is invoked on the caller's thread; Core does not choose a
thread or scheduler. Each accepted operation has a stable ID while outstanding and receives the
Module's `Stopping` token.

The Boolean result is part of the protocol. `false` means admission was sealed and the delegate was
not invoked. `true` means the Runtime owns observation and shutdown joining, including a delegate
that threw synchronously. IDs must be unique while outstanding. An operation may use the supplied
token and publish a value, while lifecycle control remains with the external owner. An operation
that determines the Runtime should stop calls `RequestStop` and completes; the external owner
joins and observes cleanup.

Operation results needed by game logic should be converted to project values and handed back at a
defined boundary, commonly through `BoundedInbox<T>`.

## Schedule invocations

A Schedule is compiled to one node array. `Run` executes that array synchronously and never
starts background work on behalf of the caller. All handles in one Runtime share a single
invocation admission boundary, so two invocations cannot execute concurrently within that Runtime.

Nodes implement `ScheduleStep<TInput>`. Its `in` parameter makes `async` methods and lambdas invalid
C#, so an `async void` node cannot enter the compiled graph. Frame-spanning sequences and I/O use a
host coroutine/awaitable facility or `ModuleOperations`; results return through an explicit later
input boundary. Jobs needed by the current invocation must be joined before the node returns.

The default `BindOnFirstRun` policy binds successful execution to the managed thread that wins the
first admission. `CallerSerializedAnyThread` allows later sequential invocations on different managed
threads when the caller provides serialization. It does not queue work or make project objects
thread-safe. `TryRun` returns `Busy` instead of throwing when another thread owns admission;
reentrant execution is always rejected.

An invocation returns a discriminated `RunResult<TOutput>`:

| Status | Meaning |
|---|---|
| `Completed` | Every node and the completion factory completed; `TryGetCompleted` yields a `CompletedRun<TOutput>` containing `Output`, `ScheduleId`, and `Sequence` |
| `Faulted` | Project execution failed, this Schedule is already stopped, or the Runtime has a fault; `TryGetFault` yields the corresponding `RuntimeFault` |
| `Busy` | `TryRun` observed another thread executing an Invocation; no project code ran |
| `Invalid` | The default value of the result struct; Core does not return this status |

Caller contract violations, such as executing before startup or violating thread affinity, throw
synchronously. They are distinct from project-code exceptions captured as Runtime faults.

Completed output and sequence form a Core control-plane completion. A failed invocation does not undo
project state writes, a `ConfigSlot` publication, or effects already sent to engine and platform
APIs. Projects place irreversible presentation effects after a completed outcome when that ordering
matters.

Each Schedule selects a `ScheduleFailurePolicy`. `StopSchedule` is the default and caches the first
fault only on that Schedule. `Retryable` leaves it usable and retries the same sequence; projects
must rebuild their own draft because Flos performs no rollback. `StopRuntime` closes all Schedule
and operation admission. `ScheduleHandle.Fault` and `ScheduleStatus` expose Schedule-local faults.

Once an invocation passes admission, it runs to its boundary even if Stop or a background fault
arrives concurrently. A successful completion is recorded before that pending background fault;
the fault signal becomes visible before shutdown can pass the invocation drain.

## Fault observation

`GameRuntime.WhenFaulted` completes once with the first Runtime-wide fault from a `StopRuntime`
Schedule or managed operation. A `StopSchedule` or `Retryable` fault remains local and is returned
by that handle instead. Hosts can retain a
managed task that observes this signal and closes their own input route. Thread-affine platform
cleanup should then be performed from the appropriate host callback.

If shutdown finishes without a Runtime fault, `WhenFaulted` becomes Canceled after accepted
invocations, operations, and cleanup have finished. This also happens when cleanup reports its own
`AggregateException`, because cleanup failures remain on the shutdown task.

Failure channels retain their specific meaning. `BuildException` reports static composition
errors. `LifecycleStartException` reports startup plus rollback failures. Shutdown can report an
`AggregateException` for cleanup failures. `RuntimeFault` reports execution or accepted-operation
failure. Consumers branch on result, exception, enum, and documented codes; message text has no
parsing contract.

## Bounded cross-thread handoff

`BoundedInbox<T>` accepts writes from multiple producers and provides detached batches to one
consumer. `TryWrite` reports `Accepted`, `Full`, or `Closed`; it never waits for capacity to become
free, though it may briefly wait for the inbox's internal synchronization. The
consumer calls `DetachAll`, processes the returned `InboxBatch<T>` synchronously, and disposes the
batch before detaching another.

Every producer handles all three write results according to project policy. A non-empty batch is a
borrowed lease. Its `Items` property exposes the detached values as a zero-copy span until the batch
is disposed. A `using` scope with no `await` keeps the lease lifetime visible, and the span is
consumed within that scope. Generation checks reject invalid buffer returns made through stale batch
copies.

```csharp
using InboxBatch<Message> batch = inbox.DetachAll();
foreach (Message message in batch.Items)
{
    Consume(message);
}
```

Closing an inbox rejects later writes while preserving already accepted values for a final drain.
The inbox does not define business ordering between racing producers, clone values, retry writes,
or acknowledge delivery.

## Fixed-step arithmetic

`FixedStepAccumulator` stores a positive canonical step and an accumulated duration. The host adds
elapsed time, checks `WholeStepsDue`, invokes its game logic, and calls `ConsumeOne` only after a
step completes successfully. Backlog capping, suspension, catch-up, and presentation policy remain
host decisions.

## Diagnostics

`RuntimePlan` describes immutable compiled structure. `GameRuntime.GetDiagnostics()` returns a
best-effort snapshot of dynamic state. Optional node tracking can report the current compiled node
location, while an `INodeProbe` can observe node boundaries synchronously. Core does not read a
diagnostic clock or require an external diagnostics package.

With tracking and probing disabled, Core keeps the direct precompiled node loop and adds no
per-node observation work. A normal successful invocation uses one short admission lock and one
short commit/release lock; project delegates never execute while either is held. The Runtime
callback scope used for lifecycle and managed-operation
cycle prevention stays on cold asynchronous paths and does not enter `Run`.

For application-loop placement and teardown order, continue with
[Host integration](host-integration.md).
