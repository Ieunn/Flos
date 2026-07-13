# Runtime and execution

[Guidebook](README.md) · [简体中文](runtime-execution.zh-CN.md)

`Flos.Core` separates asynchronous lifecycle management from synchronous game-logic execution.
This chapter describes the boundary between them.

## Runtime lifecycle

A newly built Runtime begins in `Ready`. `StartAsync` starts Modules in compiled dependency order.
If startup fails or shutdown is requested during startup, the Runtime rolls back every Module that
reached the corresponding cleanup boundary. A successful startup enters `Running`.

`StopAsync` closes new execution and operation admission, waits for accepted work, stops Modules in
reverse order, and releases their owned resources. `DisposeAsync` performs the same required stop
work and ends in `Disposed`. Cleanup already in progress is shared by later stop or dispose calls.

Startup cancellation applies to startup. Once cleanup begins, callers cannot cancel the required
cleanup sequence through the Runtime API.

## Modules and managed operations

A Module describes lifetime and ownership. Its start hook receives a `ModuleStartContext`, which
can take ownership of resources and exposes that Module's `ModuleOperations` set.

`ModuleOperations.TryStart` admits an asynchronous operation that the Runtime will observe and join
during shutdown. The operation delegate is invoked on the caller's thread; Core does not choose a
thread or scheduler. Each accepted operation has a stable ID while outstanding and receives the
Module's `Stopping` token.

Operation results needed by game logic should be converted to project values and handed back at a
defined boundary, commonly through `BoundedInbox<T>`.

## Schedule invocations

A Schedule is compiled to one node array. `TryRun` executes that array synchronously and never
starts background work on behalf of the caller. All handles in one Runtime share a single
invocation admission boundary, so two invocations cannot execute concurrently within that Runtime.

The default `BindOnFirstRun` policy binds successful execution to the managed thread that wins the
first admission. `SerializedAnyThread` allows later sequential invocations on different managed
threads. It does not make project objects thread-safe and does not permit concurrent or reentrant
execution.

An invocation returns a `RunOutcome<TOutput>`:

| Status | Meaning |
|---|---|
| `Completed` | Every node and the output factory completed; the result carries `CompletedRun<TOutput>` |
| `Faulted` | Execution committed the Runtime's first fault; the result carries `RuntimeFault` |
| `Invalid` | The default value of the result struct; Core does not return this status |

Caller contract violations, such as executing before startup or violating thread affinity, throw
synchronously. They are distinct from project-code exceptions captured as Runtime faults.

## Fault observation

`GameRuntime.WhenFaulted` completes once with the first committed Runtime fault. Hosts can retain a
managed task that observes this signal and closes their own input route. Thread-affine platform
cleanup should then be performed from the appropriate host callback.

Failure channels retain their specific meaning. `BuildException` reports static composition
errors. `LifecycleStartException` reports startup plus rollback failures. Shutdown can report an
`AggregateException` for cleanup failures. `RuntimeFault` reports execution or accepted-operation
failure. Consumers should branch on result, exception, enum, and documented codes rather than
parsing message text.

## Bounded cross-thread handoff

`BoundedInbox<T>` accepts writes from multiple producers and provides detached batches to one
consumer. `TryWrite` reports `Accepted`, `Full`, or `Closed`; it never waits for capacity. The
consumer calls `DetachAll`, processes the returned `InboxBatch<T>` synchronously, and disposes the
batch before detaching another.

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

For application-loop placement and teardown order, continue with
[Host integration](host-integration.md).
