# API map

[Guidebook](README.md) · [简体中文](api-reference.zh-CN.md)

Flos 0.1 exposes two libraries. This page groups their public types by responsibility. Generated XML
documentation contains the exact contract for every member.

## Composition and static planning

| Type | Responsibility |
|---|---|
| `RuntimeBuilder` | Declare Modules, Schedules, execution policy, and optional Core observation |
| `ModuleBuilder` | Declare lifetime dependencies, hooks, and owned resources |
| `ScheduleBuilder<TInput,TOutput>` | Declare a typed node graph and its output factory |
| `StandardLogicLayout<TInput>` | Create ordered ingestion, simulation, and observation regions |
| `NodeRef` | Identify one build-time node when declaring edges and associations |
| `RuntimeBuild` | Hold a successful Runtime build and bind exact Schedule tokens |
| `RuntimePlan`, `ModulePlan`, `SchedulePlan`, `NodePlan` | Inspect immutable compiled structure |
| `BuildException`, `BuildError`, `BuildErrorCodes` | Report aggregated static composition errors through stable codes and ID schemas |

`Build()` is the validation and compilation boundary. `RuntimeBuild.Bind` uses the exact builder
token and does not perform lookup by string or type.

`BuildError.RelatedIds` uses the following positional schemas. `CyclePath` is empty except for cycle
codes, where it repeats the first ID at the end to form a closed path.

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
| `ScheduleStep<TInput>` | Define a synchronous node through a read-only `in` input parameter |
| `RunOutcome<TOutput>` | Discriminate completed output from a Runtime fault |
| `CompletedRun<TOutput>` | Carry Schedule ID, committed sequence, and project output |
| `RuntimeFault` | Preserve the first committed execution or managed-operation fault |
| `ExecutionThreadPolicy` | Select bound-thread or sequential-any-thread admission |

Core returns only the `Completed` and `Faulted` outcome arms. The default result struct has
`RunStatus.Invalid` and should not be treated as a successful result.

## Cross-thread handoff and time

| Type | Responsibility |
|---|---|
| `BoundedInbox<T>` | Accept bounded multi-producer writes and detach batches for one consumer |
| `InboxBatch<T>`, `InboxBatchReader<T>` | Provide a synchronous zero-copy read lease over one detached batch |
| `InboxWriteResult` | Report accepted, full, or closed writes |
| `FixedStepAccumulator` | Track due whole steps and remainder using a host-supplied duration |

## Observation

| Type | Responsibility |
|---|---|
| `RuntimeDiagnostics` | Capture a frozen best-effort view of dynamic Runtime state |
| `INodeProbe` | Observe real compiled node boundaries synchronously |
| `ExecutionLocation`, `ExecutionStepKind` | Identify a tracked execution location |
| `OutstandingOperation` | Describe one accepted managed operation in diagnostics |

Observation is part of Core's neutral contract. Core does not read a clock or require a separate
diagnostics package.

## Configuration

| Type | Responsibility |
|---|---|
| `ConfigSlot<T>` | Validate the initial root, stage candidates, and publish the latest valid pending value |
| `ConfigSnapshot<T>` | Carry an immutable published revision and root reference |
| `ConfigChange<T>` | Carry previous and current snapshots plus the winning proposal sequence |
| `ConfigStageResult` | Report accepted, superseded, or rejected staging |
| `ConfigValidationIssue` | Describe one validation problem using path, code, and message |
| `ConfigValidationException` | Report an invalid initial root |

See [Configuration](configuration.md) for the concurrency and publication model.
