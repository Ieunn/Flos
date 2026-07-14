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

public sealed class TurnState
{
    private int _position;
    private bool _interactionOccurred;

    public void ResetInput(in TurnInput input) => _interactionOccurred = false;

    public void ApplyMovement(in TurnInput input) => _position += input.Movement;

    public void ApplyInteraction(in TurnInput input) =>
        _interactionOccurred = input.Interact;

    public TurnOutput Capture(in TurnInput input) =>
        new TurnOutput(_position, _interactionOccurred);
}
```

## Compose a Schedule

`RuntimeBuilder` is the composition root. A Schedule declares synchronous steps and their local
ordering. `Ingest`, `Simulate`, and `Observe` opt a step into the standard ordered pipeline.

```csharp
using Flos;

var builder = new RuntimeBuilder();
ScheduleBuilder<TurnInput, TurnOutput> turn =
    builder.Schedule<TurnInput, TurnOutput>("game.turn");

var state = new TurnState();
turn.Ingest("input.reset", state.ResetInput);
turn.Simulate("movement.apply", state.ApplyMovement);
turn.Simulate("interaction.apply", state.ApplyInteraction);
turn.SetOutput(state.Capture);
```

For a custom directed acyclic graph, use `Step` or `Anchor`, then compose constraints next to the
node they describe:

```csharp
ScheduleNode read = turn.Step("world.read", ReadWorld);
ScheduleNode solve = turn.Step("world.solve", SolveWorld).After(read);
turn.Step("world.publish", PublishWorld).After(solve);
```

Node registration order is a deterministic tie-breaker, not an ordering edge. `node.In(module)`
adds lifecycle Module metadata without returning to the Schedule builder.

When no business output is needed, `builder.Schedule<TInput>(id)` supplies Unit output
automatically. `builder.Schedule(id)` supplies both Unit input and output; its handle can be invoked
as `handle.Run()`.

`ScheduleStep<TInput>` passes the input through a read-only reference. Lambdas therefore declare
the parameter type and `in` modifier, while method groups bind directly to methods with an `in`
parameter. C# rejects `async` implementations of this signature, keeping every invocation within
one synchronous host boundary.

## Build and bind

`Build` validates the complete composition, compiles every Schedule, and returns the Runtime
directly. A successful build freezes the builder tokens and releases their delegate, resource, and
probe references; the compiled Runtime owns the live copies. The exact Schedule token obtains its
typed execution handle.

```csharp
GameRuntime runtime = builder.Build();
ScheduleHandle<TurnInput, TurnOutput> handle = runtime.GetHandle(turn);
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

    RunResult<TurnOutput> result =
        handle.Run(new TurnInput(Movement: 1, Interact: false));

    if (result.TryGetOutput(out TurnOutput output))
    {
        Present(output);
    }
    else if (result.TryGetFault(out RuntimeFault? fault))
    {
        ReportRuntimeFault(fault);
    }
}
finally
{
    await runtime.DisposeAsync();
}
```

`Run` executes on the caller's thread and returns only after all steps and the output factory
finish. The host must inspect the result before using the output. `ScheduleOutput` receives the
same read-only input as the steps. A step exception commits the
Runtime's first execution fault and prevents a partial result from being presented as completed.
The completion boundary governs Core's output publication and sequence; changes already made to
project state, configuration, or native systems remain in place when a later node faults.

`GameRuntime` has a one-use lifecycle. To change the static composition, dispose the current
Runtime and build a new one.

The Runtime retains registered delegate targets until terminal cleanup. The explicit `TurnState`
above makes that lifetime visible; a capturing lambda follows the same rule.

## Continue reading

[Core concepts](core-concepts.md) explains why lifecycle order, execution order, and game state are
separate structures. [Runtime and execution](runtime-execution.md) covers faults, concurrency, and
long-running work. [Host integration](host-integration.md) shows how these contracts fit different
application environments.
