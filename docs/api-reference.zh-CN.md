# 公共 API 导航

[开发指南](README.zh-CN.md) · [English](api-reference.md)

Flos 0.1 对外提供两个库。本页按职责整理公共类型。生成的 XML 文档记录每个成员的精确契约。

## 组合与静态计划

| 类型 | 职责 |
|---|---|
| `RuntimeBuilder` | 声明模块、调度、执行策略和可选的 Core 观察功能 |
| `ModuleBuilder` | 声明生命周期依赖、钩子和由运行时持有的资源 |
| `ScheduleBuilder<TInput,TOutput>` | 声明强类型节点图及其输出工厂 |
| `ScheduleNode` | 就地组合 `Before`、`After` 与模块关联元数据 |
| `RuntimePlan`、`ModulePlan`、`SchedulePlan`、`NodePlan`、`ScheduleEdge` | 检查不可变的已编译结构 |
| `ScheduleId` | 保存采用顺序比较的稳定调度标识符 |
| `BuildException`、`BuildError`、`BuildErrorCodes` | 通过稳定代码与 ID 结构报告汇总后的静态组合错误 |

`Build()` 是验证与编译边界，并直接返回 `GameRuntime`。`GameRuntime.Bind` 使用原有调度规格，
不按字符串或类型执行查找。构建成功后声明被冻结并释放其中的载荷引用；已编译委托与资源归
Runtime 所有。单调度与多调度组合采用相同流程，多调度组合只是绑定更多规格。

模块依赖和节点顺序通过 builder token 建边，不按字符串回查。跨宿主边界的调度身份可以集中声明
为 `static readonly ScheduleId`，通过强类型 `Schedule` 重载注册，并由 `ScheduleHandle.Id` 读取。

`BuildError.RelatedIds` 使用下表中的位置结构。除成环错误外，`CyclePath` 为空；成环路径会在末尾
再次写入首个 ID，形成闭合路径。`Message` 与 `ToString()` 面向开发者；只有 `Code` 和已记录的
ID 结构属于机器契约。

| `BuildErrorCodes` 常量 | `RelatedIds` 位置 |
|---|---|
| `DuplicateModuleId` | 模块 ID |
| `DuplicateScheduleId` | 调度 ID |
| `DuplicateNodeId` | 调度 ID、节点 ID |
| `InvalidModuleToken` | 所属模块 ID、外部模块 ID；或调度 ID、节点 ID、外部模块 ID |
| `ModuleCycle` | 成环模块 ID，不含末尾重复项 |
| `InvalidNodeToken` | 目标调度 ID；或目标调度 ID、引用调度 ID、引用节点 ID |
| `CrossScheduleNodeToken` | 目标调度 ID、来源调度 ID、来源节点 ID |
| `ScheduleCycle` | 调度 ID，随后为成环节点 ID，不含末尾重复项 |
| `MissingCompletion` | 调度 ID |
| `DuplicateCompletion` | 调度 ID |
| `ConflictingNodeModuleAssociation` | 调度 ID、节点 ID、首个模块 ID、冲突模块 ID |
| `DuplicateOwnership` | 首个所有者模块 ID、重复所有者模块 ID |

## 生命周期与所有权

| 类型 | 职责 |
|---|---|
| `GameRuntime` | 启动、请求或等待停止、释放、公开编译计划并发布首个运行时故障 |
| `ModuleStartHook`、`ModuleStopHook` | 定义返回 Task 的异步生命周期钩子 |
| `ModuleStartContext` | 转移模块启动期间创建的资源所有权 |
| `ModuleOperations` | 接收并观察由运行时管理的异步操作 |
| `LifecycleStartException` | 保留启动失败及按顺序记录的回滚失败 |
| `RuntimeState` | 标识诊断信息中公开的生命周期状态 |

预先创建的资源通过 `ModuleBuilder.Own` 或 `OwnAsync` 注册。启动期间创建的资源通过
`ModuleStartContext` 上的对应方法注册。

## 调度执行

| 类型 | 职责 |
|---|---|
| `ScheduleHandle<TInput,TOutput>` | 同步执行一个已编译调度 |
| `ScheduleHandleExtensions` | 调用 Unit 输入调度时省略显式 Unit 实参 |
| `ScheduleStep<TInput>`、`ScheduleOutput<TInput,TOutput>` | 通过只读 `in` 输入定义同步步骤和输出 |
| `RunResult<TOutput>`、`RunStatus` | 判别完成、故障与忙碌结果 |
| `CompletedRun<TOutput>` | 将一次完成的调度 ID、序号和输出放在同一结果分支中 |
| `Unit` | 表示调度没有输入或业务输出 |
| `RuntimeFault` | 保留调度执行故障或由运行时管理的异步操作故障 |
| `RuntimeFaultKind` | 标识运行时故障的来源类别 |
| `ExecutionThreadPolicy` | 选择绑定线程或由调用方串行化的跨线程策略 |
| `ScheduleFailurePolicy` | 选择调度局部停止、显式重试或停止整个运行时 |
| `FlosCompatibility` | 发布供存档与回放使用的行为级执行身份 |

`Run` 返回 `Completed` 或 `Faulted`；`TryRun` 还可能在不执行项目代码时返回 `Busy`。成功路径使用 `TryGetCompleted` 取得
`CompletedRun<TOutput>`，再读取 `ScheduleId`、`Sequence` 与 `Output`；故障路径使用
`TryGetFault`。结果结构的默认值为 `RunStatus.Invalid`。`CompleteWith` 可以接收读取本次输入的
`ScheduleOutput<TInput,TOutput>`，也可以接收输入无关的 `Func<TOutput>`。执行策略值为默认的
`BindOnFirstRun` 与允许跨托管线程顺序调用的 `CallerSerializedAnyThread`。

只有当 Flos 的执行语义可能改变确定性结果时，`FlosCompatibility.ExecutionContractId` 才会变化。
软件包版本与 Git 修订仍可用于追踪来源，但不应作为持久化兼容键。

## 跨线程交接与时间

| 类型 | 职责 |
|---|---|
| `BoundedInbox<T>` | 接收有界的多生产者写入，并向单一消费者分离批次 |
| `InboxBatch<T>` | 在同步租约内以零拷贝 span 读取一个已分离批次 |
| `InboxWriteResult` | 报告写入已接收、容量已满或已经关闭 |
| `FixedStepAccumulator` | 根据宿主提供的时长计算到期完整步数与余量 |

`BoundedInbox<T>.TryWrite` 以 `Accepted`、`Full` 或 `Closed` 返回同步数据结果，不会等待容量变为可用。

## 运行时观察

| 类型 | 职责 |
|---|---|
| `RuntimeDiagnostics` | 保存一份无需等待当前执行结束的不可变动态状态快照 |
| `INodeProbe` | 同步观察实际编译节点边界 |
| `NodeBoundary`、`NodeBoundaryKind` | 描述一次同步探针回调边界 |
| `ExecutionLocation`、`ExecutionStepKind` | 标识正在跟踪的执行位置 |
| `ScheduleStatus`、`OutstandingOperation` | 在诊断信息中描述调度进度与已接收异步操作 |

观察功能属于 Core 的通用契约。Core 不读取时钟，也不依赖独立诊断软件包。

## 配置

| 类型 | 职责 |
|---|---|
| `ConfigSlot<T>` | 验证初始根对象、暂存候选值并发布最新有效值 |
| `ConfigProposal<T>` | 保留来源事件到达时的提案顺序，供异步解码完成后暂存 |
| `ConfigSnapshot<T>` | 携带不可变的已发布修订版本与根对象引用 |
| `ConfigChange<T>` | 携带前后快照与胜出候选序号 |
| `ConfigStageResult` | 报告候选值已暂存、已被取代或验证失败 |
| `ConfigStageStatus` | 标识暂存结果分支 |
| `ConfigValidationIssue` | 使用路径、代码和消息描述一项验证问题 |
| `ConfigValidationException` | 报告无效的初始配置根对象 |

同步候选值可直接调用 `Stage(candidate)`。存在异步解码时，应在来源事件到达时调用
`BeginProposal()`，完成解码后再调用 `proposal.Stage(candidate)`，使 latest-valid-wins 依据来源顺序
而不是完成顺序判定。配置泛型根 `T` 必须是由应用程序保持深度不可变的引用类型。
`ConfigValidationIssue.Root` 与 `At` 分别创建根级和指定项目路径的问题。

并发与发布模型详见[配置管理](configuration.zh-CN.md)。
