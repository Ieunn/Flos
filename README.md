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

A first experiment can be a console Pong loop. Game state stays in an ordinary object, one
Schedule describes a tick, and the console application decides when each tick runs:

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

while (!ShouldQuit()) // This is the host's loop.
{
    RunResult<PongFrame> result = update.Run(ReadInput());
    if (result.TryGetCompleted(out CompletedRun<PongFrame> completed))
    {
        Draw(completed.Output);
    }
    else if (result.TryGetFault(out RuntimeFault? fault))
    {
        Console.Error.WriteLine(fault.Exception);
        break;
    }
}
```

`PongGame`, `PongInput`, `PongFrame`, keyboard reading, and drawing are plain application code.
The complete runnable version is in [Getting started](docs/getting-started.md). `Build()` compiles
the complete composition, and `Bind(updateSpec)` turns the exact declaration token into its typed
execution handle. Neither operation installs or drives a loop.

Larger applications use these exact same steps; they only declare more Modules, Schedule specs,
and bound handles. Schedule nodes remain synchronous; long-running work belongs to
`ModuleOperations` or a host facility, and immutable results can enter a later invocation through
`BoundedInbox<T>`.

## Documentation

The [Flos Guidebook](docs/README.md) covers the programming model, Runtime lifecycle, Schedule
execution, host integration, configuration, API map, and compatibility policy.

Public XML documentation is generated with each package and defines the callable contract of each
member.

## Build

The repository pins its .NET SDK in `global.json`.

```sh
dotnet restore Flos.slnx --locked-mode --force
dotnet build Flos.slnx -c Release --no-restore
dotnet test Flos.slnx -c Release --no-build
```

The 0.1 solution contains the two production packages and separate black-box test projects for
composition, lifecycle, execution admission, host utilities, and configuration publication.
GitHub Actions repeats the locked Release build and complete test matrix on every push and pull
request.

## Scope

Flos supplies a foundation for project code. Rendering, physics, audio, networking, persistence,
serialization, dependency injection, and engine object models remain separate concerns. Engine
bridges can be provided by dedicated packages without adding engine dependencies to Core.

## License

Flos is available under the [MIT License](LICENSE).
