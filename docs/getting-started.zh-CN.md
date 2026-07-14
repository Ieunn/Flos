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

public sealed class TurnState
{
    private int _position;
    private bool _interactionOccurred;

    public void ResetInput(in TurnInput input) => _interactionOccurred = false;

    public void ApplyMovement(in TurnInput input) => _position += input.Movement;

    public void ApplyInteraction(in TurnInput input) =>
        _interactionOccurred = input.Interact;

    public TurnOutput Capture(in TurnInput input) =>
        new TurnOutput(_position, _interactionOccurred);
}
```

## 组合调度

`RuntimeBuilder` 是组合根。调度声明同步步骤及其局部顺序。`Ingest`、`Simulate` 与 `Observe`
把步骤放入标准有序管线。

```csharp
using Flos;

var builder = new RuntimeBuilder();
ScheduleBuilder<TurnInput, TurnOutput> turn =
    builder.Schedule<TurnInput, TurnOutput>("game.turn");

var state = new TurnState();
turn.Ingest("input.reset", state.ResetInput);
turn.Simulate("movement.apply", state.ApplyMovement);
turn.Simulate("interaction.apply", state.ApplyInteraction);
turn.SetOutput(state.Capture);
```

自定义有向无环图使用 `Step` 或 `Anchor`，并把约束写在相关节点旁边：

```csharp
ScheduleNode read = turn.Step("world.read", ReadWorld);
ScheduleNode solve = turn.Step("world.solve", SolveWorld).After(read);
turn.Step("world.publish", PublishWorld).After(solve);
```

节点注册顺序只负责确定无约束节点的稳定顺序，不代表依赖边。`node.In(module)` 可以就地添加
生命周期模块元数据。

不需要业务输出时，`builder.Schedule<TInput>(id)` 会自动提供 Unit 输出；`builder.Schedule(id)`
同时使用 Unit 输入与输出，其句柄可以直接调用 `handle.Run()`。

`ScheduleStep<TInput>` 通过只读引用传递输入。lambda 需要声明参数类型和 `in` 修饰符，参数带
`in` 的普通方法可以直接作为方法组注册。C# 会拒绝该签名的异步实现，使一次调用完整停留在宿主
发起的同步边界内。

## 构建与绑定

`Build` 验证完整组合、编译全部调度并直接返回运行时。构建成功后，构建令牌被冻结，其中保存的
委托、资源与探针引用会被释放；有效副本归已编译运行时所有。原有调度令牌用于取得强类型句柄。

```csharp
GameRuntime runtime = builder.Build();
ScheduleHandle<TurnInput, TurnOutput> handle = runtime.GetHandle(turn);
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

    RunResult<TurnOutput> result =
        handle.Run(new TurnInput(Movement: 1, Interact: false));

    if (result.TryGetOutput(out TurnOutput output))
    {
        Present(output);
    }
    else if (result.TryGetFault(out RuntimeFault? fault))
    {
        ReportRuntimeFault(fault);
    }
}
finally
{
    await runtime.DisposeAsync();
}
```

`Run` 在调用线程上执行，所有步骤和输出工厂结束后才会返回。宿主必须先检查执行结果，再使用
其中的输出。`ScheduleOutput` 接收与步骤相同的只读输入。步骤抛出异常时，运行时会记录首个执行
故障，本次调用不会产生已完成输出。
该完成边界负责 Core 的输出发布与序号提交；此前已经写入的项目状态、配置和原生系统状态会继续
保留。

`GameRuntime` 采用一次性生命周期。静态组合需要变化时，应释放当前运行时，并重新构建实例。

运行时会保留已注册委托的目标对象，直到终态清理。上例显式声明 `TurnState`，便于看清其生命周期；
捕获变量的 lambda 也遵循同一规则。

## 后续阅读

[核心概念](core-concepts.zh-CN.md)说明生命周期顺序、执行顺序和游戏状态之间的关系。
[运行时与执行](runtime-execution.zh-CN.md)进一步说明故障、并发和长时间任务。
[宿主接入](host-integration.zh-CN.md)说明这些契约在不同应用环境中的放置方式。
