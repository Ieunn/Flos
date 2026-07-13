# 入门

[开发指南](README.zh-CN.md) · [English](getting-started.md)

本章围绕普通 C# 状态创建一个最小运行时。逻辑的执行时机仍由宿主决定。

## 环境要求

两个软件包均以 .NET Standard 2.1 为目标框架。构建当前仓库时，使用 `global.json` 选择的 SDK。

```sh
dotnet restore Flos.slnx
dotnet build Flos.slnx -c Release --no-restore
```

在源码树内开发应用时，可以引用 `src/Flos.Core/Flos.Core.csproj`。`Flos.Config` 可以按需单独引用。

## 定义输入与输出

输入和输出由应用程序定义。它们负责表达一次执行边界上传递的数据，并尽量避免暴露宿主对象。

```csharp
public sealed record TurnInput(int Movement, bool Interact);

public sealed record TurnOutput(int Position, bool InteractionOccurred);
```

## 组合调度

`RuntimeBuilder` 是组合根。调度声明同步节点及其先后关系。`UseStandardLogicLayout` 提供输入处理、
模拟和结果观察三个有序区域。

```csharp
using Flos;

var builder = new RuntimeBuilder();
ScheduleBuilder<TurnInput, TurnOutput> turn =
    builder.Schedule<TurnInput, TurnOutput>("game.turn");

int position = 0;
bool interactionOccurred = false;

StandardLogicLayout<TurnInput> layout = turn.UseStandardLogicLayout();
layout.Ingest("input.reset", (in TurnInput _) => interactionOccurred = false);
layout.Simulate("movement.apply", (in TurnInput input) => position += input.Movement);
layout.Simulate("interaction.apply", (in TurnInput input) =>
{
    interactionOccurred = input.Interact;
});
turn.CompleteWith(() => new TurnOutput(position, interactionOccurred));
```

需要自定义有向无环图时，可以使用 `Add`、`Anchor` 和 `AddEdge`。节点注册顺序不会自动形成
依赖关系；需要先后约束的节点必须声明边。

`ScheduleStep<TInput>` 通过只读引用传递输入。lambda 需要声明参数类型和 `in` 修饰符，参数带
`in` 的普通方法可以直接作为方法组注册。C# 会拒绝该签名的异步实现，使一次调用完整停留在宿主
发起的同步边界内。

## 构建与绑定

`Build` 验证完整组合并编译所有调度。构建成功后，相关构建器全部冻结。随后使用原有的调度
构建器对象取得强类型执行句柄。

```csharp
RuntimeBuild build = builder.Build();
GameRuntime runtime = build.Runtime;
ScheduleHandle<TurnInput, TurnOutput> handle = build.Bind(turn);
```

标识符为 null 或空字符串时，声明调用分别抛出 `ArgumentNullException` 或
`ArgumentException`。重复标识符、依赖图成环、缺少输出工厂、混用其他构建器对象、关联冲突和
重复所有权需要查看完整组合，会集中记录在 `BuildException.Errors` 中。资源所有权在构建成功后
才发生转移。

## 启动、执行与关闭

```csharp
try
{
    await runtime.StartAsync();

    RunOutcome<TurnOutput> outcome =
        handle.TryRun(new TurnInput(Movement: 1, Interact: false));

    if (outcome.TryGetCompleted(out CompletedRun<TurnOutput> completed))
    {
        Present(completed.Output);
    }
    else if (outcome.TryGetFault(out RuntimeFault? fault))
    {
        ReportRuntimeFault(fault);
    }
}
finally
{
    await runtime.DisposeAsync();
}
```

`TryRun` 在调用线程上执行，所有节点和输出工厂结束后才会返回。宿主必须先检查执行结果，再使用
其中的输出。节点抛出异常时，运行时会记录首个执行故障，本次调用不会产生已完成输出。
该完成边界负责 Core 的输出发布与序号提交；此前已经写入的项目状态、配置和原生系统状态会继续
保留。

`GameRuntime` 采用一次性生命周期。静态组合需要变化时，应释放当前运行时，并重新构建实例。

## 后续阅读

[核心概念](core-concepts.zh-CN.md)说明生命周期顺序、执行顺序和游戏状态之间的关系。
[运行时与执行](runtime-execution.zh-CN.md)进一步说明故障、并发和长时间任务。
[宿主接入](host-integration.zh-CN.md)说明这些契约在不同应用环境中的放置方式。
