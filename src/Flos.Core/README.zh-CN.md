# Flos.Core

[English](https://github.com/Ieunn/Flos/blob/main/src/Flos.Core/README.md) ·
[开发指南](https://github.com/Ieunn/Flos/blob/main/docs/README.zh-CN.md)

`Flos.Core` 是由宿主驱动的轻量基础库，用于组合一次性 Runtime 生命周期和强类型同步游戏逻辑
调度。应用程序继续拥有主循环、时钟、线程、输入、表现和平台生命周期。

软件包以 .NET Standard 2.1 为目标框架，没有第三方运行时依赖。

## 最小调度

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

`ScheduleStep<TInput>` 使用 `in` 参数，C# 会拒绝异步节点实现。由运行时持有的异步工作使用
`ModuleOperations`，不可变结果可通过 `BoundedInbox<T>` 进入后续调用。

模块提供有序启动、完整回滚、逆序清理和显式所有权。`RuntimePlan`、`RuntimeDiagnostics` 与
`RuntimeFault` 分别公开静态结构、竞争性观察和首个调度或操作故障。

Flos 0.1 属于 1.0 前版本，后续 0.x 版本仍可能调整公共 API。
