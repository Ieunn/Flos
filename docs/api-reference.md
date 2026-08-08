# API map

[Guidebook](README.md) · [简体中文](api-reference.zh-CN.md)

Flos 0.1 exposes two libraries. This page groups their public types by responsibility. Generated XML
documentation contains the exact contract for every member.

## Composition and static planning

| Type | Responsibility |
|---|---|
| `RuntimeBuilder` | Declare Modules, Schedules, execution policy, and optional Core observation |
| `ModuleBuilder` | Declare lifetime dependencies, hooks, and owned resources |
| `ScheduleBuilder<TInput,TOutput>` | Declare a typed node graph and its completion factory |
| `ScheduleNode` | Compose local `Before`, `After`, and Module association metadata |
| `RuntimePlan`, `ModulePlan`, `SchedulePlan`, `NodePlan`, `ScheduleEdge` | Inspect immutable compiled structure |
| `ScheduleId` | Carry a stable Schedule identifier with ordinal text equality |
| `BuildException`, `BuildError`, `BuildErrorCodes` | Report aggregated static composition errors through stable codes and ID schemas |

`Build()` is the validation and compilation boundary and returns `GameRuntime` directly. After a
successful Build, `GameRuntime.Bind` turns an exact Schedule declaration token into its stable typed
handle without lookup by string or type. Applications of every size use this same declaration,
Build, Bind, Start, Run, and dispose workflow. Successful Build freezes the tokens and releases their
payload references; the Runtime owns the compiled delegates and resources.

Schedule declarations accept either text or `ScheduleId`. Projects that expose a Schedule across
a host boundary can centralize it as a `static readonly ScheduleId`; the same value is available as
`ScheduleHandle.Id` after binding. Module dependencies, Schedule edges, Module association, and
handle binding use builder tokens, so their relationships do not depend on repeating a string for
lookup. Text IDs remain stable diagnostic and plan identities.

`BuildError.RelatedIds` uses the following positional schemas. `CyclePath` is empty except for cycle
codes, where it repeats the first ID at the end to form a closed path. `Message` and `ToString()` are
for people; only `Code` and the documented ID schema are machine contracts.

| `BuildErrorCodes` constant | `RelatedIds` positions |
|---|---|
| `DuplicateModuleId` | module ID |
| `DuplicateScheduleId` | Schedule ID |
| `DuplicateNodeId` | Schedule ID, node ID |
| `InvalidModuleToken` | owner Module ID, foreign Module ID; or Schedule ID, node ID, foreign Module ID |
| `ModuleCycle` | Module IDs in the cycle, without the closing repeat |
| `InvalidNodeToken` | target Schedule ID; or target Schedule ID, referenced Schedule ID, referenced node ID |
| `CrossScheduleNodeToken` | target Schedule ID, source Schedule ID, source node ID |
| `ScheduleCycle` | Schedule ID followed by cycle node IDs, without the closing repeat |
| `MissingCompletion` | Schedule ID |
| `DuplicateCompletion` | Schedule ID |
| `ConflictingNodeModuleAssociation` | Schedule ID, node ID, first Module ID, conflicting Module ID |
| `DuplicateOwnership` | first owning Module ID, duplicate owning Module ID |

## Lifecycle and ownership

| Type | Responsibility |
|---|---|
| `GameRuntime` | Start, request or join shutdown, dispose, expose the compiled plan, and publish the first Runtime fault |
| `ModuleStartHook`, `ModuleStopHook` | Define Task-returning asynchronous lifecycle hooks |
| `ModuleStartContext` | Transfer ownership of resources created during Module startup |
| `ModuleOperations` | Admit and observe Runtime-owned asynchronous operations |
| `LifecycleStartException` | Preserve the startup failure and ordered rollback failures |
| `RuntimeState` | Name lifecycle states exposed through diagnostics |

Prebuilt resources are registered through `ModuleBuilder.Own` or `OwnAsync`. Startup-created
resources are registered through the corresponding `ModuleStartContext` methods.

## Schedule execution

| Type | Responsibility |
|---|---|
| `ScheduleHandle<TInput,TOutput>` | Execute one compiled Schedule synchronously |
| `ScheduleHandleExtensions` | Invoke a Unit-input Schedule without spelling a Unit argument |
| `ScheduleStep<TInput>`, `ScheduleOutput<TInput,TOutput>` | Define synchronous steps and input-aware completion through a read-only `in` input parameter |
| `RunResult<TOutput>`, `RunStatus` | Discriminate completed, faulted, and busy outcomes |
| `CompletedRun<TOutput>` | Carry one completed output with its Schedule ID and sequence |
| `Unit` | Represent absent Schedule input or business output |
| `RuntimeFault` | Preserve a Schedule execution or managed-operation fault |
| `RuntimeFaultKind` | Identify the source category of a Runtime fault |
| `ExecutionThreadPolicy` | Select bound-thread or caller-serialized cross-thread admission |
| `ScheduleFailurePolicy` | Keep faults local, allow explicit retry, or stop the Runtime |
| `FlosCompatibility` | Publish the behavior-level execution identity used by persisted saves and replays |

`Run` returns `Completed` or `Faulted`; `TryRun` may also return `Busy` without executing project
code. `TryGetCompleted` yields `Output`, `ScheduleId`, and `Sequence`. The default result has
`RunStatus.Invalid`.

`FlosCompatibility.ExecutionContractId` changes only when Flos execution semantics can change a
deterministic outcome. Package versions and Git revisions remain useful provenance, but are not
persistence compatibility keys.

## Cross-thread handoff and time

| Type | Responsibility |
|---|---|
| `BoundedInbox<T>` | Accept bounded multi-producer writes and detach batches for one consumer |
| `InboxBatch<T>` | Provide synchronous zero-copy span access to one detached batch lease |
| `InboxWriteResult` | Report accepted, full, or closed writes |
| `FixedStepAccumulator` | Track due whole steps and remainder using a host-supplied duration |

## Observation

| Type | Responsibility |
|---|---|
| `RuntimeDiagnostics` | Capture a frozen best-effort view of dynamic Runtime state |
| `INodeProbe` | Observe real compiled node boundaries synchronously |
| `NodeBoundary`, `NodeBoundaryKind` | Describe one synchronous probe callback boundary |
| `ExecutionLocation`, `ExecutionStepKind` | Identify a tracked execution location |
| `ScheduleStatus`, `OutstandingOperation` | Describe Schedule progress and accepted operations in diagnostics |

Observation is part of Core's neutral contract. Core does not read a clock or require a separate
diagnostics package.

## Configuration

| Type | Responsibility |
|---|---|
| `ConfigSlot<T>` | Validate the initial root, stage candidates, and publish the latest valid pending value |
| `ConfigProposal<T>` | Preserve source arrival order across asynchronous candidate decoding |
| `ConfigSnapshot<T>` | Carry an immutable published revision and root reference |
| `ConfigChange<T>` | Carry previous and current snapshots plus the winning proposal sequence |
| `ConfigStageResult` | Report staged, superseded, or rejected validation and staging |
| `ConfigStageStatus` | Identify one staging result arm |
| `ConfigValidationIssue` | Describe one validation problem using path, code, and message; `Root` and `At` provide concise factories |
| `ConfigValidationException` | Report an invalid initial root |

See [Configuration](configuration.md) for the concurrency and publication model.
