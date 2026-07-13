# 公共 API 导航

[开发指南](README.zh-CN.md) · [English](api-reference.md)

Flos 0.1 对外提供两个库。本页按职责整理公共类型。生成的 XML 文档记录每个成员的精确契约。

## 组合与静态计划

| 类型 | 职责 |
|---|---|
| `RuntimeBuilder` | 声明模块、调度、执行策略和可选的 Core 观察功能 |
| `ModuleBuilder` | 声明生命周期依赖、钩子和由运行时持有的资源 |
| `ScheduleBuilder<TInput,TOutput>` | 声明强类型节点图及其输出工厂 |
| `StandardLogicLayout<TInput>` | 建立有序的输入处理、模拟和结果观察区域 |
| `NodeRef` | 在声明边与关联关系时标识一个构建期节点 |
| `RuntimeBuild` | 保存成功构建的运行时，并绑定原有调度构建器对象 |
| `RuntimePlan`、`ModulePlan`、`SchedulePlan`、`NodePlan` | 检查不可变的已编译结构 |
| `BuildException`、`BuildError`、`BuildErrorCodes` | 通过稳定代码与 ID 结构报告汇总后的静态组合错误 |

`Build()` 是验证与编译边界。`RuntimeBuild.Bind` 使用原有构建器对象，不按字符串或类型执行查找。

`BuildError.RelatedIds` 使用下表中的位置结构。除成环错误外，`CyclePath` 为空；成环路径会在末尾
再次写入首个 ID，形成闭合路径。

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
| `ScheduleStep<TInput>` | 通过只读 `in` 输入参数定义同步节点 |
| `RunOutcome<TOutput>` | 区分已完成输出与运行时故障 |
| `CompletedRun<TOutput>` | 携带调度标识符、已提交序号和项目输出 |
| `RuntimeFault` | 保留首个执行故障或由运行时管理的异步操作故障 |
| `ExecutionThreadPolicy` | 选择绑定线程或可跨线程顺序执行策略 |

Core 只返回 `Completed` 与 `Faulted` 两种结果分支。结果结构的默认值为 `RunStatus.Invalid`，不能
作为成功结果使用。

## 跨线程交接与时间

| 类型 | 职责 |
|---|---|
| `BoundedInbox<T>` | 接收有界的多生产者写入，并向单一消费者分离批次 |
| `InboxBatch<T>`、`InboxBatchReader<T>` | 在同步作用域内零拷贝读取一个已分离批次 |
| `InboxWriteResult` | 报告写入已接收、容量已满或已经关闭 |
| `FixedStepAccumulator` | 根据宿主提供的时长计算到期完整步数与余量 |

## 运行时观察

| 类型 | 职责 |
|---|---|
| `RuntimeDiagnostics` | 保存一份无需等待当前执行结束的不可变动态状态快照 |
| `INodeProbe` | 同步观察实际编译节点边界 |
| `ExecutionLocation`、`ExecutionStepKind` | 标识正在跟踪的执行位置 |
| `OutstandingOperation` | 在诊断信息中描述一项已接收异步操作 |

观察功能属于 Core 的通用契约。Core 不读取时钟，也不依赖独立诊断软件包。

## 配置

| 类型 | 职责 |
|---|---|
| `ConfigSlot<T>` | 验证初始根对象、暂存候选值并发布最新有效值 |
| `ConfigSnapshot<T>` | 携带不可变的已发布修订版本与根对象引用 |
| `ConfigChange<T>` | 携带前后快照与胜出候选序号 |
| `ConfigStageResult` | 报告候选值已接收、已被取代或验证失败 |
| `ConfigValidationIssue` | 使用路径、代码和消息描述一项验证问题 |
| `ConfigValidationException` | 报告无效的初始配置根对象 |

并发与发布模型详见[配置管理](configuration.zh-CN.md)。
