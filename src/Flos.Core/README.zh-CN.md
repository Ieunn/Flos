# Flos.Core

[English](https://github.com/Ieunn/Flos/blob/main/src/Flos.Core/README.md) ·
[开发指南](https://github.com/Ieunn/Flos/blob/main/docs/README.zh-CN.md)

`Flos.Core` 是由宿主驱动的轻量基础库，用于组合一次性 Runtime 生命周期和强类型同步游戏逻辑
调度。应用程序继续拥有主循环、时钟、线程、输入、表现和平台生命周期。

软件包以 .NET Standard 2.1 为目标框架，没有第三方运行时依赖。

## 最小 Console 游戏循环

```csharp
using Flos;

var builder = new RuntimeBuilder();
var pong = new PongGame();
var updateSpec = builder.Schedule<PongInput, PongFrame>("pong.update");

updateSpec.Simulate("pong.step", pong.Step);
updateSpec.CompleteWith(pong.Capture);

await using var runtime = builder.Build();
var update = runtime.Bind(updateSpec);
await runtime.StartAsync();

while (ShouldContinue())
{
    RunResult<PongFrame> result = update.Run(ReadInput());
    if (result.TryGetCompleted(out CompletedRun<PongFrame> completed))
    {
        Draw(completed.Output);
    }
    else if (result.TryGetFault(out RuntimeFault? fault))
    {
        Report(fault);
        break;
    }
}
```

其中 `PongGame`、`PongInput`、`PongFrame`、输入与显示函数都是项目自己的普通 C# 代码。
`PongGame.Step(in PongInput)` 更新普通 C# 状态，`PongGame.Capture()` 返回表现所需的快照。
`Build()` 生成管理生命周期和资源的 Runtime，`Bind(updateSpec)` 生成执行句柄。宿主仍然拥有循环、
输入和表现。简单与复杂项目使用完全相同的路径；规模扩大时只需增加 Module、Schedule 规格与句柄。

`ScheduleStep<TInput>` 使用 `in` 参数，C# 会拒绝异步节点实现。由运行时持有的异步工作使用
`ModuleOperations`，不可变结果可通过 `BoundedInbox<T>` 进入后续调用。

模块提供有序启动、完整回滚、逆序清理和显式所有权。`RuntimePlan`、`RuntimeDiagnostics` 与
`RuntimeFault` 分别公开静态结构、竞争性观察以及调度局部或运行时级故障。标准逻辑阶段按声明顺序
组成管线，自定义 DAG 与失败边界仍保持显式。`FlosCompatibility.ExecutionContractId` 为确定性
持久化数据提供不依赖每次源码修订的行为级身份。

Flos 0.1 属于 1.0 前版本，后续 0.x 版本仍可能调整公共 API。
