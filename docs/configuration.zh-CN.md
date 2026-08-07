# 配置管理

[开发指南](README.zh-CN.md) · [English](configuration.md)

`Flos.Config` 负责验证、暂存并发布强类型配置根对象。它独立于 `Flos.Core`，工具和宿主无需创建
运行时也能单独使用。

文件解码、JSON 或 YAML 解析、内容下载、结构迁移和引擎资源导入由应用程序负责。应用程序构造
出配置候选值后，再交给 `Flos.Config`。

## 使用不可变配置根对象

从应用程序角度看，配置根对象及其引用的对象图应保持深度不可变。相关数据表、索引和派生值由此
可以通过一次原子引用切换共同发布。

```csharp
public sealed record GameConfig(int MaximumHealth, int DamagePerHit);
```

`Flos.Config` 不会复制或冻结对象图。

`ConfigSlot<T>` 及其快照、变更和提案令牌要求 `T` 是引用类型，从而以一个原子引用发布完整根对象。
深度不可变仍是应用程序契约，不会由该泛型约束自动产生。

## 验证候选值

```csharp
using System.Collections.Generic;
using Flos.Config;

static IReadOnlyList<ConfigValidationIssue> Validate(GameConfig value)
{
    var issues = new List<ConfigValidationIssue>();

    if (value.MaximumHealth <= 0)
    {
        issues.Add(ConfigValidationIssue.At(
            "maximumHealth",
            "must-be-positive",
            "Maximum health must be greater than zero."));
    }

    if (value.DamagePerHit < 0)
    {
        issues.Add(ConfigValidationIssue.At(
            "damagePerHit",
            "must-be-nonnegative",
            "Damage cannot be negative."));
    }

    if (value.DamagePerHit > value.MaximumHealth)
    {
        issues.Add(ConfigValidationIssue.Root(
            "damage-exceeds-health",
            "Damage per hit cannot exceed maximum health."));
    }

    return issues;
}

var slot = new ConfigSlot<GameConfig>(
    new GameConfig(MaximumHealth: 100, DamagePerHit: 10),
    Validate);
```

初值会在调用线程同步验证。普通验证问题产生 `ConfigValidationException`。验证器自身抛出的异常
会原样向调用方传播。

不同调用方执行 `Stage` 时，验证器可能并发运行，因此验证器必须满足线程安全要求，并避免修改
共享状态。

## 同步候选值：直接暂存

```csharp
ConfigStageResult result = slot.Stage(candidate);

switch (result.Status)
{
    case ConfigStageStatus.Staged:
        break;
    case ConfigStageStatus.Superseded:
        break;
    case ConfigStageStatus.Rejected:
        Report(result.Issues);
        break;
}
```

`Stage(candidate)` 适合候选值已经就绪，并且调用顺序就是希望保留的来源顺序。它先分配单调递增的
提案序号，再在调用线程验证候选值。验证失败不会移除已经等待发布的有效值；分配后验证失败或
验证器抛出异常只会留下合法的序号空洞。

## 异步解码：在来源到达时保留顺序

若文件通知、网络响应或编辑器事件会在收到后异步解码，不能把“谁先解码完成”误当成“谁最后
到达”。收到来源事件时立即调用 `BeginProposal`，并把令牌带过异步边界：

```csharp
async Task ReceiveAsync(ConfigSourceEvent sourceEvent)
{
    ConfigProposal<GameConfig> proposal = slot.BeginProposal();
    GameConfig candidate = await DecodeAsync(sourceEvent);

    ConfigStageResult result = proposal.Stage(candidate);
    switch (result.Status)
    {
        case ConfigStageStatus.Staged:
            break;
        case ConfigStageStatus.Superseded:
            break;
        case ConfigStageStatus.Rejected:
            Report(result.Issues);
            break;
    }
}
```

`ConfigProposal<T>` 记录来源到达时分配的序号。即使较新的来源先解码并暂存，随后完成的旧来源
也只会得到 `Superseded`，不能覆盖它。只有有效提案参与 latest-valid-wins：较新的无效候选不会
清除较早的有效候选。提案是一次性对象；没有候选值时调用 `proposal.Discard()`，每个提案只能以
`Stage` 或 `Discard` 完成一次。

## 由单一权威写入方发布

```csharp
if (slot.TryApplyLatest(out ConfigChange<GameConfig>? change))
{
    game.UseConfiguration(change.Current.Value);
    audit.Record(
        change.Previous.Revision,
        change.Current.Revision,
        change.ProposalSequence);
}
```

`TryApplyLatest` 取出一份等待中的候选值，并原子发布完整 `ConfigSnapshot<T>`。读取 `Current` 的
线程只会观察到旧配置根对象或新配置根对象。API 支持多个并发暂存生产者，并要求由一个权威写入
方执行发布。

只需要根对象的读取方可以使用 `CurrentValue`；同时需要修订序号时使用 `Current`。

可空注解与判别结果保持一致：返回 `true` 的分支中 `change` 一定非空，返回 `false` 时可以为空。
`Stage` 完成验证，并预先创建等待发布的快照、变更对象和分离状态。`TryApplyLatest` 的发布路径与
无候选路径均不调用用户代码，也不分配对象。

运行时使用可更新配置时，应在确定的游戏逻辑边界发布，例如输入处理节点。一次调度调用期间产生
的候选值应在后续边界生效，使一次调用始终观察同一配置修订版本。

## 结构配置与运行期配置

现有拓扑直接使用的数值通常适合运行期发布，例如平衡参数、内容表、曲线和功能参数。模块或调度
拓扑、泛型类型、资源所有权、宿主能力和引擎对象构造发生变化时，需要创建新的组合与运行时。

文件监视、解码、结构迁移和候选值传输由宿主服务负责。此 API 在选定边界提供运行期原子数据
发布；代码重载和已构建运行时的结构修改不在其职责范围内。
