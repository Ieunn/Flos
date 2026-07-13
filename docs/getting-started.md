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
layout.Ingest("input.reset", _ => interactionOccurred = false);
layout.Simulate("movement.apply", input => position += input.Movement);
layout.Simulate("interaction.apply", input =>
{
    interactionOccurred = input.Interact;
});
turn.CompleteWith(() => new TurnOutput(position, interactionOccurred));
```

Applications may also use `Add`, `Anchor`, and `AddEdge` to declare a custom directed acyclic graph.
Node registration order is not a substitute for an ordering edge.

## Build and bind

`Build` validates the complete composition and compiles every Schedule. A successful build freezes
the builder tree. The exact Schedule builder token is then used to obtain its typed execution
handle.

```csharp
RuntimeBuild build = builder.Build();
GameRuntime runtime = build.Runtime;
ScheduleHandle<TurnInput, TurnOutput> handle = build.Bind(turn);
```

Invalid identifiers, graph cycles, missing output factories, foreign builder tokens, and invalid
ownership declarations are reported together through `BuildException.Errors`. No resource
ownership is transferred when a build fails.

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
    else if (outcome.TryGetFault(out RuntimeFault fault))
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

`GameRuntime` has a one-use lifecycle. To change the static composition, dispose the current
Runtime and build a new one.

## Continue reading

[Core concepts](core-concepts.md) explains why lifecycle order, execution order, and game state are
separate structures. [Runtime and execution](runtime-execution.md) covers faults, concurrency, and
long-running work. [Host integration](host-integration.md) shows how these contracts fit different
application environments.
