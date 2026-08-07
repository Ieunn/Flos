# Getting started

[Guidebook](README.md) · [简体中文](getting-started.zh-CN.md)

This chapter builds a small console Pong loop around ordinary C# state. The example is deliberately
complete: Flos owns the game-logic boundary and its lifecycle, while the console application still
decides when to read input, run a tick, draw, and quit.

## Requirements

The libraries target .NET Standard 2.1. Building this repository uses the SDK selected by
`global.json`.

```sh
dotnet restore Flos.slnx
dotnet build Flos.slnx -c Release --no-restore
```

When working from the source tree, an application can reference
`src/Flos.Core/Flos.Core.csproj`. `Flos.Config` is optional and independent.

## A complete console loop

Create a console application, add a reference to `Flos.Core`, and use the following program:

```csharp
using System;
using System.Threading;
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
Console.Clear();

bool running = true;
while (running) // The host owns this loop.
{
    int paddleDelta = 0;
    while (Console.KeyAvailable)
    {
        switch (Console.ReadKey(intercept: true).Key)
        {
            case ConsoleKey.UpArrow: paddleDelta = -1; break;
            case ConsoleKey.DownArrow: paddleDelta = 1; break;
            case ConsoleKey.Escape: running = false; break;
        }
    }

    if (!running)
    {
        break;
    }

    RunResult<PongFrame> result = update.Run(new PongInput(paddleDelta));

    if (result.TryGetCompleted(out CompletedRun<PongFrame> completed))
    {
        Draw(completed.Output);
    }
    else if (result.TryGetFault(out RuntimeFault? fault))
    {
        Console.Error.WriteLine(fault.Exception);
        break;
    }

    Thread.Sleep(50);
}

static void Draw(PongFrame frame)
{
    Console.SetCursorPosition(0, 0);

    for (int y = 0; y < PongGame.Height; y++)
    {
        var row = new char[PongGame.Width];
        Array.Fill(row, ' ');

        if (y == 0 || y == PongGame.Height - 1)
        {
            Array.Fill(row, '-');
        }
        else
        {
            row[PongGame.Width - 1] = '|';
        }

        if (y >= frame.PaddleY && y < frame.PaddleY + 3)
        {
            row[1] = ']';
        }

        row[frame.BallX] = 'O';
        Console.WriteLine(row);
    }

    Console.WriteLine("Up/Down: move   Esc: quit");
}

public readonly struct PongInput
{
    public PongInput(int paddleDelta) => PaddleDelta = paddleDelta;

    public int PaddleDelta { get; }
}

public readonly struct PongFrame
{
    public PongFrame(int paddleY, int ballX, int ballY)
    {
        PaddleY = paddleY;
        BallX = ballX;
        BallY = ballY;
    }

    public int PaddleY { get; }

    public int BallX { get; }

    public int BallY { get; }
}

public sealed class PongGame
{
    public const int Width = 32;
    public const int Height = 12;

    private int _paddleY = 4;
    private int _ballX = Width / 2;
    private int _ballY = Height / 2;
    private int _ballDx = -1;
    private int _ballDy = 1;

    public void Tick(in PongInput input)
    {
        _paddleY = Math.Clamp(_paddleY + input.PaddleDelta, 1, Height - 4);
        _ballX += _ballDx;
        _ballY += _ballDy;

        if (_ballY <= 1 || _ballY >= Height - 2)
        {
            _ballDy = -_ballDy;
        }

        if (_ballX >= Width - 2)
        {
            _ballDx = -1;
        }
        else if (_ballX == 1 &&
                 _ballY >= _paddleY &&
                 _ballY < _paddleY + 3)
        {
            _ballDx = 1;
        }
        else if (_ballX <= 0)
        {
            _ballX = Width / 2;
            _ballY = Height / 2;
            _ballDx = -1;
        }
    }

    public PongFrame Capture() => new PongFrame(_paddleY, _ballX, _ballY);
}
```

There are three visible pieces:

- `RuntimeBuilder` declares the static composition, including `updateSpec`.
- `Build()` validates and compiles that complete composition into one `runtime`.
- `Bind(updateSpec)` produces the typed `update` handle that the host invokes.

`Build()`, `Bind`, `StartAsync`, each `Run`, and disposal are explicit host decisions. `await using`
invokes asynchronous Runtime disposal when control leaves the scope, including through an
exception. Flos never creates a loop or implicitly selects which handle the host invokes.

`Thread.Sleep` only paces this tiny console loop and keeps it on the thread bound by the default
`BindOnFirstRun` policy. A host whose sequential callbacks legitimately move between managed
threads can select `ExecutionThreadPolicy.CallerSerializedAnyThread`; this still forbids concurrent and
reentrant invocations. It does not queue; callers that prefer a data result can use `TryRun` and
handle `RunStatus.Busy`.

## Understand the Schedule

`Simulate` places `PongGame.Tick` in the standard simulation region. Larger Schedules can also use
`Ingest` and `Observe`, or compose a custom directed acyclic graph with `Step`, `Anchor`, `Before`,
and `After`. Standard-region declarations are connected in declaration order; unconstrained nodes
in a custom DAG use registration order only as a deterministic tie-breaker.

`ScheduleStep<TInput>` passes input through a read-only `in` reference. A method group therefore
binds directly to `Tick(in PongInput)`, and C# rejects an `async` implementation of that signature.
Every invocation remains inside one synchronous host boundary.

`CompleteWith(pong.Capture)` creates the output only after all nodes succeed. This overload is
useful when output depends only on game state. When it also needs the current input, use a method
with the `ScheduleOutput<TInput,TOutput>` shape and an `in TInput` parameter.

When a Schedule has Unit input, its bound handle provides `Run()` so the host does not need to spell
`Unit.Value`.

## Read the result

`RunResult<TOutput>` is a discriminated result. `TryGetCompleted` returns one `CompletedRun<TOutput>`
containing `Output`, `ScheduleId`, and the completed zero-based `Sequence`. `TryGetFault` returns a
Schedule-local or Runtime-wide fault. `TryRun` can additionally return `Busy`; the default result
has `RunStatus.Invalid`.

A failed invocation does not produce a `CompletedRun`. Effects that project code already applied
to its own state or a platform API are not rolled back, so presentation and replication normally
consume only the completed arm.

The default `StopSchedule` failure policy keeps other Schedules usable. A Schedule whose project
state is rebuilt for every attempt can explicitly select `Retryable`; lifecycle-critical execution
can select `StopRuntime`.

## Grow the composition

A larger application follows the same workflow. It declares more Schedule specs and Modules,
builds once, binds the required handles, starts once, and invokes those handles from host-owned
boundaries:

```csharp
var builder = new RuntimeBuilder();
ScheduleBuilder<FrameInput, FrameOutput> frameSpec =
    builder.Schedule<FrameInput, FrameOutput>(GameSchedules.Frame);
ScheduleBuilder<ServerCommand, CommandResult> commandSpec =
    builder.Schedule<ServerCommand, CommandResult>(GameSchedules.ServerCommand);

// Add nodes, completion factories, Modules, dependencies, and owned resources here.

await using var runtime = builder.Build();
ScheduleHandle<FrameInput, FrameOutput> frame = runtime.Bind(frameSpec);
ScheduleHandle<ServerCommand, CommandResult> command = runtime.Bind(commandSpec);
await runtime.StartAsync();

public static class GameSchedules
{
    public static readonly ScheduleId Frame = new ScheduleId("game.frame");
    public static readonly ScheduleId ServerCommand = new ScheduleId("server.command");
}
```

Using shared `static readonly ScheduleId` values gives larger projects a typed identifier at public
boundaries; a bound handle exposes that value through `handle.Id`. Schedule and Module declaration
tokens—not text lookup—connect dependencies and obtain handles. Build validates the complete
graphs, reports structural errors together, freezes the builder tokens, and transfers the compiled
delegates and owned resources to the Runtime.

Modules add ordered startup, rollback, shutdown, managed asynchronous operations, and deterministic
resource ownership without changing how the host invokes Schedules. This is the same foundation
used by the console example; scale comes from adding explicit capabilities rather than replacing
the simple entry path.

## Continue reading

[Core concepts](core-concepts.md) explains why lifecycle order, execution order, and game state are
separate structures. [Runtime and execution](runtime-execution.md) covers faults, concurrency, and
long-running work. [Host integration](host-integration.md) shows how these contracts fit different
application environments.
