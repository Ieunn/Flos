# 入门

[开发指南](README.zh-CN.md) · [English](getting-started.md)

本章用普通 C# 状态写一个 Console Pong 骨架。入口尽量短，但生命周期、执行和提交边界仍然明确；
逻辑的执行时机始终由宿主决定。

## 环境要求

两个软件包均以 .NET Standard 2.1 为目标框架。构建当前仓库时，使用 `global.json` 选择的 SDK。

```sh
dotnet restore Flos.slnx
dotnet build Flos.slnx -c Release --no-restore
```

在源码树内开发应用时，可以引用 `src/Flos.Core/Flos.Core.csproj`。`Flos.Config` 可以按需单独引用。

## 一个完整的最小形状

输入和输出由应用程序定义。这里输入只包含本帧球拍方向，输出是一份供 Console 显示的不可变快照；
`PongGame` 仍是普通 C# 对象。

```csharp
using System;
using System.Threading;
using Flos;

var builder = new RuntimeBuilder();
var pong = new PongGame();

var updateSpec = builder.Schedule<PongInput, PongFrame>("pong.update");

updateSpec.Simulate("pong.step", pong.Step);
updateSpec.CompleteWith(pong.Capture);

await using var runtime = builder.Build();
var update = runtime.Bind(updateSpec);
await runtime.StartAsync();

for (int tick = 0; tick < 120; tick++)
{
    PongInput input = ReadInput();
    RunResult<PongFrame> result = update.Run(input);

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

static PongInput ReadInput()
{
    if (Console.IsInputRedirected || !Console.KeyAvailable) return new PongInput(0);

    return Console.ReadKey(intercept: true).Key switch
    {
        ConsoleKey.W => new PongInput(-1),
        ConsoleKey.S => new PongInput(1),
        _ => new PongInput(0)
    };
}

static void Draw(PongFrame frame) => Console.WriteLine(
    $"paddle={frame.PaddleY}, ball=({frame.BallX},{frame.BallY})");

public readonly struct PongInput
{
    public PongInput(int paddleDirection) => PaddleDirection = paddleDirection;
    public int PaddleDirection { get; }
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
    private int _paddleY = 5;
    private int _ballX = 10;
    private int _ballY = 5;
    private int _dx = 1;
    private int _dy = 1;

    public void Step(in PongInput input)
    {
        _paddleY = Math.Max(1, Math.Min(8, _paddleY + input.PaddleDirection));
        _ballX += _dx;
        _ballY += _dy;

        if (_ballY is <= 0 or >= 9) _dy = -_dy;
        if (_ballX >= 19) _dx = -1;
        if (_ballX <= 1)
        {
            if (Math.Abs(_ballY - _paddleY) <= 1)
            {
                _dx = 1;
            }
            else
            {
                _ballX = 10;
                _ballY = 5;
                _dx = 1;
            }
        }
    }

    public PongFrame Capture() => new(_paddleY, _ballX, _ballY);
}
```

这段代码只有三个 Flos 概念：

- `Schedule` 规格描述一次宿主可调用的更新；
- `Build()` 生成 Runtime，`Bind(updateSpec)` 取得强类型执行句柄；
- `runtime.StartAsync()` 与 `await using` 明确生命周期，宿主在自己的循环中调用 `update.Run(input)`。

`Build()` 会验证并编译完整组合，再返回 `GameRuntime`。`Bind` 使用原有 Schedule 规格取得句柄，
不会按字符串回查。简单 Pong 与复杂项目始终使用这一条流程；复杂项目只是声明更多 Module 与
Schedule，并绑定更多句柄。构建成功后，声明被冻结；已编译委托、资源与探针引用由 Runtime 持有。

示例中的 `Thread.Sleep` 只是 Console 宿主提供的简易节拍，并使默认 `BindOnFirstRun` 策略下的
连续调用留在同一线程。引擎通常直接从主线程帧回调调用；若某个宿主保证调用严格串行，但回调可能
在不同托管线程继续，可在 Build 前调用
`builder.UseExecutionThreadPolicy(ExecutionThreadPolicy.CallerSerializedAnyThread)`。
该策略不负责排队；需要数据化处理竞争时可调用 `TryRun` 并处理 `RunStatus.Busy`。

## 从 Pong 扩展到完整项目

复杂项目可以继续使用同一个内核。调用 Build 之前，`Ingest`、`Simulate` 与 `Observe` 可以把步骤
放进标准有序管线；自定义有向无环图则使用 `Step`、`Anchor`、`Before` 和 `After`：

```csharp
ScheduleNode read = updateSpec.Step("world.read", ReadWorld);
ScheduleNode solve = updateSpec.Step("world.solve", SolveWorld).After(read);
updateSpec.Step("world.publish", PublishWorld).After(solve);
```

标准管线会在每个阶段内按声明顺序自动建边；只有自定义 DAG 的无约束节点才把注册顺序作为稳定
排序规则。`node.In(module)` 添加生命周期模块元数据。
模块可以表达启动依赖、资源所有权和受管理异步操作。

一个 Runtime 也可以公开多个调度。此时使用完整路径并逐个绑定：

```csharp
var fullBuilder = new RuntimeBuilder();
var fullPong = new PongGame();

ScheduleBuilder<PongInput, PongFrame> frameSchedule =
    fullBuilder.Schedule<PongInput, PongFrame>("game.frame");
frameSchedule.Simulate("pong.step", fullPong.Step);
frameSchedule.CompleteWith(fullPong.Capture);

ScheduleBuilder<Unit, Unit> saveSchedule = fullBuilder.Schedule("game.save");

GameRuntime runtime = fullBuilder.Build();
ScheduleHandle<PongInput, PongFrame> frame = runtime.Bind(frameSchedule);
ScheduleHandle<Unit, Unit> save = runtime.Bind(saveSchedule);
```

不需要业务输出时，`builder.Schedule<TInput>(id)` 自动提供 `Unit` 输出；`builder.Schedule(id)` 同时
使用 `Unit` 输入与输出，绑定后的句柄可以直接调用无实参 `Run()`。Quick Start 可以直接写字符串；
跨宿主边界复用的调度 ID 更适合集中为强类型字段：

```csharp
var typedBuilder = new RuntimeBuilder();
var typedPong = new PongGame();
ScheduleBuilder<PongInput, PongFrame> frame =
    typedBuilder.Schedule<PongInput, PongFrame>(GameSchedules.Frame);
frame.Simulate("pong.step", typedPong.Step);
frame.CompleteWith(typedPong.Capture);

GameRuntime typedRuntime = typedBuilder.Build();
ScheduleId boundId = typedRuntime.Bind(frame).Id;

public static class GameSchedules
{
    public static readonly ScheduleId Frame = new("game.frame");
}
```

模块依赖、节点前后关系和模块关联都通过 `ModuleBuilder`、`ScheduleNode` 等 builder token 建边，
不会在 Build 或执行时用字符串回查对象。字符串 ID 负责稳定身份、诊断与错误报告。

## 重要执行契约

`ScheduleStep<TInput>` 通过只读 `in` 引用传递输入。带 `in` 参数的普通方法可以直接作为方法组；
lambda 需要显式写出参数类型和 `in`。C# 会拒绝该签名的异步实现，使一次调用完整停留在宿主发起
的同步边界内。输入无关的输出可以像示例一样用 `CompleteWith(Func<TOutput>)`；需要读取本次输入时，
使用 `ScheduleOutput<TInput,TOutput>` 形式。

`Run` 在调用线程上执行，全部节点和输出工厂成功后才返回 `CompletedRun<TOutput>`。其中的
`ScheduleId`、`Sequence` 与 `Output` 属于同一次已完成执行。节点抛出异常时，本次调用不产生完成
结果；默认只停止当前调度，`Retryable` 可由会自行重建草稿的项目显式选择，`StopRuntime` 则升级为
运行时级故障。此前项目已经写入的状态、配置或原生系统效果不会自动回滚。

标识符为 null 或空字符串时，声明调用分别抛出 `ArgumentNullException` 或
`ArgumentException`。重复标识符、依赖图成环、缺少输出工厂、混用其他构建器对象、关联冲突和
重复所有权需要检查完整组合，会集中记录在 `BuildException.Errors` 中。资源所有权在构建成功后
才发生转移。

`GameRuntime` 采用一次性生命周期。静态组合需要变化时，应释放当前 Runtime，并用新构建器创建
新实例。Runtime 会保留已注册委托的目标对象，直到终态清理；捕获变量的 lambda 也遵循同一规则。

## 后续阅读

[核心概念](core-concepts.zh-CN.md)说明生命周期顺序、执行顺序和游戏状态之间的关系。
[运行时与执行](runtime-execution.zh-CN.md)进一步说明故障、并发和长时间任务。
[宿主接入](host-integration.zh-CN.md)说明这些契约在不同应用环境中的放置方式。
