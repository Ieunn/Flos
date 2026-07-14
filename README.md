# Flos

[简体中文](README.zh-CN.md) · [Guidebook](docs/README.md)

Flos is a compact C# foundation for game logic whose execution is controlled by the application
that hosts it.

A Flos application may run in a headless process, a dedicated server, a web application, a custom
tool, or a game engine. A project may keep the same host for its entire lifetime or introduce a
different host later. Flos defines reusable runtime and execution contracts without prescribing
either path.

> **Status:** Flos 0.1 is under development. Its release scope contains `Flos.Core` and
> `Flos.Config`. The public API may change before 1.0.

## Highlights

- The application retains control of its loop, clock, threads, input, presentation, and platform
  lifecycle.
- Typed synchronous Schedules compile explicit dependency graphs before execution.
- Modules provide ordered startup, rollback, shutdown, and explicit resource ownership.
- Bounded inboxes transfer discrete results from producers to one consumer without an unbounded
  queue.
- Fixed-step arithmetic is available without an embedded runner or clock.
- Configuration candidates are validated, staged concurrently, and published atomically.
- Both 0.1 packages target .NET Standard 2.1 and have no third-party runtime dependencies.

## Packages

| Package | Purpose |
|---|---|
| `Flos.Core` | Runtime composition, lifecycle, typed execution graphs, bounded handoff, fixed-step arithmetic, and runtime fault reporting |
| `Flos.Config` | Independent validation, staging, and atomic publication of strongly typed configuration roots |

`Flos.Config` has no dependency on `Flos.Core`.

## Quick start

The following program builds one Schedule, starts its Runtime, executes the Schedule once, and
observes the completed output.

```csharp
using System;
using Flos;

var builder = new RuntimeBuilder();
ScheduleBuilder<int, int> score = builder.Schedule<int, int>("score");

score.Step("score.validate", static (in int value) =>
{
    if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
});
score.SetOutput(static (in int value) => checked(value * 2));

GameRuntime runtime = builder.Build();
ScheduleHandle<int, int> handle = runtime.GetHandle(score);

try
{
    await runtime.StartAsync();

    RunResult<int> result = handle.Run(3);
    if (result.TryGetOutput(out int output))
    {
        Console.WriteLine(output);
    }
    else if (result.TryGetFault(out RuntimeFault? fault))
    {
        Console.Error.WriteLine(fault.Exception);
    }
}
finally
{
    await runtime.DisposeAsync();
}
```

The host calls `Run`; Flos never installs or drives a loop. Schedule nodes use
`ScheduleStep<TInput>`, whose read-only `in` parameter makes an `async` implementation invalid C#.
Long-running work belongs to `ModuleOperations` or a host facility, and its immutable results can
enter a later invocation through `BoundedInbox<T>`.

## Documentation

The [Flos Guidebook](docs/README.md) covers the programming model, Runtime lifecycle, Schedule
execution, host integration, configuration, API map, and compatibility policy.

Public XML documentation is generated with each package and defines the callable contract of each
member.

## Build

The repository pins its .NET SDK in `global.json`.

```sh
dotnet restore Flos.slnx
dotnet build Flos.slnx -c Release --no-restore
```

The 0.1 solution contains only `Flos.Core` and `Flos.Config`.

## Scope

Flos supplies a foundation for project code. Rendering, physics, audio, networking, persistence,
serialization, dependency injection, and engine object models remain separate concerns. Engine
bridges can be provided by dedicated packages without adding engine dependencies to Core.

## License

Flos is available under the [MIT License](LICENSE).
