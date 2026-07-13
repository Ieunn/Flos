# Flos.Core

[简体中文](https://github.com/Ieunn/Flos/blob/main/src/Flos.Core/README.zh-CN.md) ·
[Guidebook](https://github.com/Ieunn/Flos/blob/main/docs/README.md)

`Flos.Core` is a host-driven foundation for composing one-shot Runtime lifecycles and typed,
synchronous game-logic Schedules. The application keeps ownership of its loop, clock, thread,
input, presentation, and platform lifecycle.

The package targets .NET Standard 2.1 and has no third-party runtime dependencies.

## Minimal Schedule

```csharp
using System;
using Flos;

var builder = new RuntimeBuilder();
ScheduleBuilder<int, int> score = builder.Schedule<int, int>("score");

int total = 0;
score.Add("score.add", (in int value) => total += value);
score.CompleteWith(() => total);

RuntimeBuild build = builder.Build();
ScheduleHandle<int, int> handle = build.Bind(score);

try
{
    await build.Runtime.StartAsync();

    RunOutcome<int> outcome = handle.TryRun(3);
    if (outcome.TryGetCompleted(out CompletedRun<int> completed))
    {
        Console.WriteLine(completed.Output);
    }
}
finally
{
    await build.Runtime.DisposeAsync();
}
```

`ScheduleStep<TInput>` uses an `in` parameter, so C# rejects asynchronous node implementations.
Runtime-owned asynchronous work uses `ModuleOperations`; immutable results can cross into a later
invocation through `BoundedInbox<T>`.

Modules add ordered startup, complete rollback, reverse-order cleanup, and explicit ownership.
`RuntimePlan`, `RuntimeDiagnostics`, and `RuntimeFault` expose structure, competitive observation,
and the first committed execution or operation fault.

Flos 0.1 is pre-1.0 and its public API may change in later 0.x releases.
