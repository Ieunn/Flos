# Flos.Core

[简体中文](https://github.com/Ieunn/Flos/blob/main/src/Flos.Core/README.zh-CN.md) ·
[Guidebook](https://github.com/Ieunn/Flos/blob/main/docs/README.md)

`Flos.Core` is a host-driven foundation for composing one-shot Runtime lifecycles and typed,
synchronous game-logic Schedules. The application keeps ownership of its loop, clock, thread,
input, presentation, and platform lifecycle.

The package targets .NET Standard 2.1 and has no third-party runtime dependencies.

## Console Pong shape

```csharp
using Flos;

var pong = new PongGame();
var builder = new RuntimeBuilder();
var updateSpec =
    builder.Schedule<PongInput, PongFrame>("pong.update");

updateSpec.Simulate("pong.tick", pong.Tick);
updateSpec.CompleteWith(pong.Capture);

await using var runtime = builder.Build();
var update = runtime.Bind(updateSpec);
await runtime.StartAsync();

while (!ShouldQuit())
{
    RunResult<PongFrame> result = update.Run(ReadInput());
    if (result.TryGetCompleted(out CompletedRun<PongFrame> completed))
    {
        Draw(completed.Output);
    }
}
```

The host owns the `while` loop. `runtime` owns lifecycle and resources; `update` is the typed handle
bound from the exact `updateSpec` declaration token. See the
[complete console example](https://github.com/Ieunn/Flos/blob/main/docs/getting-started.md) for the
plain C# Pong types and renderer.

Large and small compositions use the same `Build()` and `Bind(spec)` workflow; larger ones only add
Modules, Schedule specs, and handles. `ScheduleStep<TInput>` uses an `in` parameter, so C# rejects
asynchronous node implementations. Runtime-owned asynchronous work uses `ModuleOperations`;
immutable results can cross into a later invocation through `BoundedInbox<T>`.

Modules add ordered startup, complete rollback, reverse-order cleanup, and explicit ownership.
`RuntimePlan`, `RuntimeDiagnostics`, and `RuntimeFault` expose structure, competitive observation,
and Schedule-local or Runtime-wide execution faults. Standard logic regions form declaration-order
pipelines; custom DAGs and failure boundaries remain explicit.
`FlosCompatibility.ExecutionContractId` provides a behavior-level identity for deterministic
persisted data without coupling it to every source revision.

Flos 0.1 is pre-1.0 and its public API may change in later 0.x releases.
