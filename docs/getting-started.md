# Getting started

[Guidebook](README.md) · [简体中文](getting-started.zh-CN.md)

This chapter creates a minimal Runtime around ordinary C# state. The host remains responsible for
deciding when to execute the logic.

## Requirements

The libraries target .NET Standard 2.1. Building this repository uses the SDK selected by
`global.json`.

```sh
dotnet restore Flos.slnx
dotnet build Flos.slnx -c Release --no-restore
```

When working from the source tree, an application can reference
`src/Flos.Core/Flos.Core.csproj`. `Flos.Config` is optional and independent.

## Define the input and output

Inputs and outputs belong to the application. They should express the data crossing one execution
boundary without exposing host objects unnecessarily.

```csharp
public sealed record TurnInput(int Movement, bool Interact);

public sealed record TurnOutput(int Position, bool InteractionOccurred);
```

## Compose a Schedule

`RuntimeBuilder` is the composition root. A Schedule declares synchronous nodes and the ordering
between them. `UseStandardLogicLayout` provides three ordered regions for input ingestion,
simulation, and observation.

```csharp
using Flos;

var builder = new RuntimeBuilder();
ScheduleBuilder<TurnInput, TurnOutput> turn =
    builder.Schedule<TurnInput, TurnOutput>("game.turn");

int position = 0;
bool interactionOccurred = false;

StandardLogicLayout<TurnInput> layout = turn.UseStandardLogicLayout();
layout.Ingest("input.reset", (in TurnInput _) => interactionOccurred = false);
layout.Simulate("movement.apply", (in TurnInput input) => position += input.Movement);
layout.Simulate("interaction.apply", (in TurnInput input) =>
{
    interactionOccurred = input.Interact;
});
turn.CompleteWith(() => new TurnOutput(position, interactionOccurred));
```

Applications may also use `Add`, `Anchor`, and `AddEdge` to declare a custom directed acyclic graph.
Node registration order is not a substitute for an ordering edge.

`ScheduleStep<TInput>` passes the input through a read-only reference. Lambdas therefore declare
the parameter type and `in` modifier, while method groups bind directly to methods with an `in`
parameter. C# rejects `async` implementations of this signature, keeping every invocation within
one synchronous host boundary.

## Build and bind

`Build` validates the complete composition and compiles every Schedule. A successful build freezes
the builder tree. The exact Schedule builder token is then used to obtain its typed execution
handle.

```csharp
RuntimeBuild build = builder.Build();
GameRuntime runtime = build.Runtime;
ScheduleHandle<TurnInput, TurnOutput> handle = build.Bind(turn);
```

Null and empty identifiers fail at the declaration call with `ArgumentNullException` or
`ArgumentException`. Errors that require the complete composition—duplicate identifiers, graph
cycles, missing output factories, foreign tokens, conflicting associations, and duplicate
ownership—are reported together through `BuildException.Errors`. Resource ownership transfers
only after a successful build.

## Start, execute, and stop

```csharp
try
{
    await runtime.StartAsync();

    RunOutcome<TurnOutput> outcome =
        handle.TryRun(new TurnInput(Movement: 1, Interact: false));

    if (outcome.TryGetCompleted(out CompletedRun<TurnOutput> completed))
    {
        Present(completed.Output);
    }
    else if (outcome.TryGetFault(out RuntimeFault? fault))
    {
        ReportRuntimeFault(fault);
    }
}
finally
{
    await runtime.DisposeAsync();
}
```

`TryRun` executes on the caller's thread and returns only after all nodes and the output factory
finish. The host must inspect the outcome before using the output. A node exception commits the
Runtime's first execution fault and prevents a partial result from being presented as completed.
The completion boundary governs Core's output publication and sequence; changes already made to
project state, configuration, or native systems remain in place when a later node faults.

`GameRuntime` has a one-use lifecycle. To change the static composition, dispose the current
Runtime and build a new one.

## Continue reading

[Core concepts](core-concepts.md) explains why lifecycle order, execution order, and game state are
separate structures. [Runtime and execution](runtime-execution.md) covers faults, concurrency, and
long-running work. [Host integration](host-integration.md) shows how these contracts fit different
application environments.
