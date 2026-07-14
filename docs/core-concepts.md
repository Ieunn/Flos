# Core concepts

[Guidebook](README.md) · [简体中文](core-concepts.zh-CN.md)

Flos places a small execution boundary around project-owned objects. It gives the boundary precise
lifecycle, ordering, ownership, and failure semantics while leaving the surrounding application in
control.

## The host controls execution

The host decides when a Runtime starts, which thread calls a Schedule, how time is measured, and
what happens to completed outputs. Flos does not create a main loop, read a clock, call `Task.Run`,
install engine callbacks, or select an application scheduler.

This arrangement supports applications with very different operating models. A dedicated server
can call Schedules from its command loop. A headless simulation can advance fixed steps as quickly
as desired. An engine can call a Schedule from a native frame callback. A web application can map a
validated request to a typed invocation. Each remains a direct use of the same Core contracts.

## Composition has three independent structures

Flos keeps three kinds of order separate because they change for different reasons.

| Structure | Purpose | Declared by |
|---|---|---|
| Module dependency graph | Startup, rollback, shutdown, and owned-resource order | `ModuleBuilder` |
| Schedule dependency graph | Synchronous node order inside one invocation | `ScheduleBuilder<TInput,TOutput>` |
| Game state | Which rules are active for loading, play, pause, menus, turns, or other modes | Project code |

A Module dependency does not create a Schedule edge. A Schedule edge does not imply resource
ownership. A game-state transition normally changes data and rule selection without rebuilding the
static composition.

## Build is the static boundary

Builders collect declarations while the application is assembling its object graph. `Build()` is
the only point that validates and compiles the full static structure. The result contains:

- one `GameRuntime` that owns the compiled instance;
- one immutable `RuntimePlan` exposed by that Runtime;
- typed Schedule handles obtained through `GameRuntime.GetHandle`.

The successful build freezes all related tokens and clears their payload references. Structural
changes require a new builder and a new Runtime. This keeps runtime execution free from graph
discovery and string-based service lookup, while retaining a builder cannot accidentally retain a
second copy of every delegate and owned resource.

When a borrowed `INodeProbe` is configured, a successful build freezes the tree and calls
`OnAttached` with the completed `RuntimePlan` before returning. Probe exceptions are isolated and
disable that probe. Build performs no Schedule, lifecycle, I/O, clock, or task work; probe
attachment is its single user callback.

## Project objects remain ordinary C# objects

Steps are `ScheduleStep<TInput>` delegates registered at the composition root. Their `in` input
parameter is read-only and cannot be implemented by a C# `async` method or lambda. Domain objects
do not need a Flos base class, attribute, proxy, or reflection-based registration mechanism.
Projects can isolate engine or platform types at their chosen boundary while keeping portable
rules in plain C#.

Flos does not supply a dependency-injection container, service locator, global Runtime singleton,
event bus, entity model, serializer, renderer, or networking stack. A project may select separate
libraries for those concerns.

## Completion is an explicit commit point

One Schedule invocation has a typed input and one `ScheduleOutput<TInput,TOutput>`. The output
factory runs only after all compiled steps complete and receives the same input by read-only
reference. A `RunResult<T>` with `Status == Completed` is the commit point visible to the host. If execution
faults, Flos returns the cached `RuntimeFault` and no completed output is created for that
invocation.

Flos treats an output as an opaque project value. It does not copy, freeze, pool, or extend the
value's lifetime. If an output references storage that a later invocation reuses, the host must
consume or copy it before the next call.

The commit point controls the outcome and Schedule sequence. Project memory, a configuration
publication, and effects already sent to native systems keep their own semantics when a later node
or output factory fails.

## Ownership is explicit

Modules can transfer ownership of prebuilt resources during composition and of newly created
resources during startup. The Runtime releases them in deterministic last-in, first-out order at
the correct lifecycle boundary. The same object reference cannot be owned twice by one Runtime.

Resources owned by the host stay outside this mechanism. This distinction prevents both parties
from assuming that the other will perform cleanup.

Runtime replacement is an explicit host operation: build and start the new composition, switch the
host boundary, then dispose the old one according to project policy. `ConfigSlot<T>` provides live
publication for decoded immutable data. In-place code reload and mutation of a built topology are
outside the 0.1 contracts.

The next chapter, [Runtime and execution](runtime-execution.md), describes the lifecycle and
invocation rules in detail.
