# Flos

[English](README.md) · [开发指南](docs/README.zh-CN.md)

Flos 是一个用于组织 C# 游戏逻辑的轻量基础库，由应用程序控制其执行时机与运行环境。

宿主可以是无图形界面进程、专用服务器、Web 应用、自定义工具或游戏引擎。项目可以长期使用
同一种宿主，也可以在需要时接入其他宿主。Flos 提供可复用的运行时与执行契约，不预设项目的
开发和部署路径。

> **当前状态：** Flos 0.1 正在开发，发布范围仅包含 `Flos.Core` 与 `Flos.Config`。
> 1.0 发布前，公共 API 仍可能调整。

## 主要能力

- 应用程序继续控制主循环、时钟、线程、输入、表现层和平台生命周期。
- 强类型同步调度在执行前编译显式依赖图。
- 模块提供有序启动、失败回滚、关闭流程和明确的资源所有权。
- 有界收件箱负责将离散结果从多个生产者交给单一消费者，容量不会无限增长。
- 固定步长运算不附带主循环或时钟。
- 配置候选值可以并发验证和暂存，并通过原子操作发布。
- 两个 0.1 软件包均以 .NET Standard 2.1 为目标框架，没有第三方运行时依赖。

## 软件包

| 软件包 | 用途 |
|---|---|
| `Flos.Core` | 运行时组合、生命周期、强类型执行图、有界交接、固定步长运算和运行时故障报告 |
| `Flos.Config` | 强类型配置根的独立验证、暂存与原子发布 |

`Flos.Config` 不依赖 `Flos.Core`。

## 快速开始：Console Pong

下面就是一个最小游戏循环的完整形状：声明 Pong 更新规格，构建并绑定 Runtime，再由 Console
宿主逐帧采集输入、执行和显示结果。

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
    int direction = !Console.IsInputRedirected && Console.KeyAvailable
        ? Console.ReadKey(intercept: true).Key switch
        {
            ConsoleKey.W => -1,
            ConsoleKey.S => 1,
            _ => 0
        }
        : 0;

    RunResult<PongFrame> result = update.Run(new PongInput(direction));
    if (result.TryGetCompleted(out CompletedRun<PongFrame> completed))
    {
        Console.WriteLine(
            $"#{completed.Sequence}: paddle={completed.Output.PaddleY}, " +
            $"ball=({completed.Output.BallX},{completed.Output.BallY})");
    }
    else if (result.TryGetFault(out RuntimeFault? fault))
    {
        Console.Error.WriteLine(fault.Exception);
        break;
    }

    Thread.Sleep(50);
}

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

`Build()` 只生成拥有生命周期与资源的 `GameRuntime`，`Bind(updateSpec)` 只生成该规格的强类型
执行句柄；循环、时钟、输入和表现清楚地留在宿主。简单与复杂项目完全使用同一路径，复杂项目只是
继续增加 Module、Schedule 规格和绑定后的句柄。

示例中的 `Thread.Sleep` 只是 Console 宿主的简易节拍，并让默认 `BindOnFirstRun` 下的调用留在
同一线程；真实宿主通常从自己的帧回调驱动。若宿主保证顺序执行但回调可能换线程，可在构建前选择
`ExecutionThreadPolicy.CallerSerializedAnyThread`。

调度节点使用 `ScheduleStep<TInput>`；其只读 `in` 参数使 C# 编译器直接拒绝异步实现。长时间工作
由 `ModuleOperations` 或宿主设施承载，完成后可将不可变结果写入 `BoundedInbox<T>`，由后续调用
读取。

## 文档

[Flos 开发指南](docs/README.zh-CN.md)中系统说明编程模型、运行时生命周期、调度执行、宿主接入、
配置管理、公共 API 和兼容性策略。

每个软件包都会生成公共 XML 文档，其中记录可调用成员的契约。

## 构建

仓库通过 `global.json` 固定 .NET SDK 版本。

```sh
dotnet restore Flos.slnx --locked-mode --force
dotnet build Flos.slnx -c Release --no-restore
dotnet test Flos.slnx -c Release --no-build
```

0.1 解决方案包含两个正式软件包，以及分别覆盖组合、生命周期、执行准入、宿主工具与配置发布的
黑盒测试项目。GitHub Actions 会在每次推送与拉取请求中重放锁定依赖的 Release 构建和完整测试矩阵。

## 范围

Flos 为项目代码提供基础能力。渲染、物理、音频、网络、持久化、序列化、依赖注入和引擎对象
模型由项目或宿主负责。后续可以通过独立软件包提供引擎桥接，同时保持 Core 不依赖具体引擎。

## 许可证

Flos 使用 [MIT 许可证](LICENSE)。
