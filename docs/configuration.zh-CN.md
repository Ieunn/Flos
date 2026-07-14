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

## 验证候选值

```csharp
using System.Collections.Generic;
using Flos.Config;

static IReadOnlyList<ConfigValidationIssue> Validate(GameConfig value)
{
    var issues = new List<ConfigValidationIssue>();

    if (value.MaximumHealth <= 0)
    {
        issues.Add(new ConfigValidationIssue(
            "maximumHealth",
            "must-be-positive",
            "Maximum health must be greater than zero."));
    }

    if (value.DamagePerHit < 0)
    {
        issues.Add(new ConfigValidationIssue(
            "damagePerHit",
            "must-be-nonnegative",
            "Damage cannot be negative."));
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

## 从生产者暂存

```csharp
ConfigStageResult result = slot.Stage(candidate);

switch (result.Status)
{
    case ConfigStageStatus.Accepted:
        break;
    case ConfigStageStatus.Superseded:
        break;
    case ConfigStageStatus.Rejected:
        Report(result.Issues);
        break;
}
```

每次调用都会在验证前取得单调递增的候选序号。较早且耗时更长的候选值不能覆盖已经先完成的
较新有效候选值。验证失败也不会移除已经等待发布的有效值。null 候选值会在分配序号前被拒绝。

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
