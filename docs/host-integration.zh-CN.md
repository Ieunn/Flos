# 宿主接入

[开发指南](README.zh-CN.md) · [English](host-integration.md)

宿主是控制 Flos 外围流程的应用程序环境。无图形界面程序、服务器、Web 应用、开发工具和游戏
引擎均使用同一套接入契约。

## 职责边界

宿主负责触发工作的循环或回调、时间来源与规范化、输入采集、线程安排、表现、传输和平台生命
周期。宿主还需要决定运行时发生故障后怎样停止接收输入，以及最终平台清理应在哪个位置完成。

Flos 负责已经明确转交给运行时的生命周期和资源、每个调度的编译顺序、执行入口控制与首个运行时
故障。清楚划分两侧职责，可以避免隐藏的控制流冲突。

## 构造应用组合

应用程序可以定义一个小型项目类型，向宿主提供 Runtime 和所需句柄。单调度与多调度组合采用
同一个形状，多调度项目只会增加句柄：

```csharp
public sealed class GameComposition
{
    public GameComposition(
        GameRuntime runtime,
        ScheduleHandle<FrameInput, FrameOutput> frame)
    {
        Runtime = runtime;
        Frame = frame;
    }

    public GameRuntime Runtime { get; }
    public ScheduleHandle<FrameInput, FrameOutput> Frame { get; }
}
```

该类型属于应用程序。它直接提供强类型能力，无需全局运行时或按字符串查找服务。

## 启动完成后再开放输入

宿主应先构建组合并等待 `StartAsync`，随后建立对 `WhenFaulted` 的观察，最后开放外部输入入口。
如果启动失败，外部输入不会进入运行时，`StartAsync` 返回前会完成回滚。

异步监督任务应保存在字段或其他明确所有者中。返回 `void` 的平台生命周期方法可以启动一个受
观察的任务，并在后续关闭流程等待其结束。这样可以完整保留启动、故障观察与清理异常。

下面的模式为监督任务提供了完整所有权：

```csharp
private Task? faultMonitor;

async Task StartCompositionAsync(GameComposition composition)
{
    await composition.Runtime.StartAsync();
    faultMonitor = ObserveFaultAsync(composition.Runtime);
    OpenInput();
}

async Task ObserveFaultAsync(GameRuntime runtime)
{
    try
    {
        RuntimeFault fault = await runtime.WhenFaulted.ConfigureAwait(false);
        PostToHost(() =>
        {
            CloseInput();
            PublishFault(fault);
        });
    }
    catch (OperationCanceledException) when (runtime.WhenFaulted.IsCanceled)
    {
        // 无故障终态负责完成这次取消。
    }
}

async Task StopCompositionAsync(GameComposition composition)
{
    CloseInput();
    try
    {
        await composition.Runtime.DisposeAsync();
    }
    finally
    {
        if (faultMonitor is not null)
        {
            await faultMonitor;
        }
    }
}
```

`PostToHost` 代表项目选择的引擎、UI 或服务器派发机制。监督任务只拥有故障观察，宿主关闭路径
拥有 `DisposeAsync` 及其清理错误。

## 从宿主固有边界驱动

游戏引擎可以从帧回调调用句柄，服务器可以从完成验证的命令循环调用，无图形界面模拟程序可以
从固定步长循环调用，Web 应用可以在完成请求解析与鉴权后调用。核心处理方式保持一致：

```csharp
RunResult<FrameOutput> result = composition.Frame.Run(input);

if (result.TryGetCompleted(out CompletedRun<FrameOutput> completed))
{
    Consume(completed.ScheduleId, completed.Sequence, completed.Output);
}
else if (result.TryGetFault(out RuntimeFault? fault))
{
    ApplyScheduleFailurePolicy(fault);
}
```

只有已完成输出可以进入表现层、网络同步或响应。默认执行策略还会由首次成功调用确定线程亲和关系，
因此首次调用应来自计划负责执行的线程。

`ApplyScheduleFailurePolicy` 由项目定义：已停止调度通常只关闭自己的入口，可重试调度可以重建草稿
后再次调用，运行时级故障才关闭全部入口。`WhenFaulted` 只观察最后一种情况和受管异步操作故障。

调度节点是同步 `ScheduleStep<TInput>` 实现。宿主协程和帧感知 Awaitable 可以与 Flos 并行使用，
`ModuleOperations` 则承载由运行时持有的任务；两条路径都将不可变结果交给后续调用。节点可以用
项目输出通知生命周期所有者，也可以调用 `RequestStop`，随后完成当前调用，并将关闭等待及依赖
关闭才能结束的工作留给外部所有者。

## 时间与固定步长

宿主采样并规范化经过时间。使用 `FixedStepAccumulator` 时，宿主决定执行多少个到期步长、是否
限制或丢弃积压，以及怎样处理挂起。每个逻辑步成功完成后再调用 `ConsumeOne`，可以避免故障调用
仍然消耗模拟时间。

一次表现更新前可能连续执行多个固定步长。每份已完成输出都可能包含一次性事实。宿主可以只用
最新观察值更新画面，但仍需保留中间输出中有业务意义的事实。

## 关闭

先关闭宿主的外部输入入口，再按项目要求关闭或排空交接结构，等待
`GameRuntime.DisposeAsync`，等待宿主持有的监督任务，最后释放平台对象。生命周期较短的平台
对象不应独自持有尚未结束的异步清理过程。

`BoundedInbox<T>` 的常用顺序是停止生产者、调用 `Close`、执行最后一次
`DetachAll` 并释放批次，随后释放收件箱。关闭期间也要处理每个 `TryWrite` 结果；延迟到达的生产者
会收到普通数据结果 `Closed`。

启动期间调用释放会触发内部启动取消并等待回滚。运行时已经发生故障时，释放仍会完成全部清理。

## 宿主相关代码

平台输入类型、场景对象、物理对象、用户界面对象、传输和资源导入器应保留在面向宿主的项目
代码中。确实依赖引擎的规则可以注册为明确的引擎节点，其余规则可以继续使用普通 C# 实现。

更换宿主是项目可选择的能力，不构成规定流程。长期使用同一宿主的应用同样可以借助这些边界
明确所有权与执行关系。

Flos 0.1 不发布 Unity、Godot 或其他引擎的正式桥接软件包。项目可以直接接入 Core；后续正式
桥接需要独立确定公共 API 与兼容性策略。
