# Flos.Config

[English](https://github.com/Ieunn/Flos/blob/main/src/Flos.Config/README.md) ·
[配置指南](https://github.com/Ieunn/Flos/blob/main/docs/configuration.zh-CN.md)

`Flos.Config` 验证已经解码的强类型配置根对象，以 latest-valid-wins 语义接收并发生产者的候选值，
再由单一权威写入方原子发布完整快照。

配置泛型根 `T` 必须是引用类型，并由应用程序保持深度不可变。

软件包以 .NET Standard 2.1 为目标框架，没有第三方运行时依赖，也不依赖 `Flos.Core`。

```csharp
using System;
using Flos.Config;

var slot = new ConfigSlot<GameConfig>(initial, Validate);

ConfigStageResult staged = slot.Stage(candidate);
if (staged.Status == ConfigStageStatus.Rejected)
{
    Report(staged.Issues);
}

if (slot.TryApplyLatest(out ConfigChange<GameConfig>? change))
{
    Use(change.Current.Value, change.Current.Revision);
}

GameConfig current = slot.CurrentValue;
```

`Stage` 在调用线程执行项目验证器，冻结问题报告，并预先创建发布对象。`TryApplyLatest` 的发布
路径与无候选路径均不调用用户代码，也不分配对象。配置根对象由应用程序保持深度不可变；软件包
不负责文件解码或对象图复制。

同步取得候选值时，`Stage(candidate)` 是最短路径。若多个来源在收到事件后异步解码，应在事件到达
时先创建一次性提案，解码完成后再用同一提案暂存：

```csharp
ConfigProposal<GameConfig> proposal = slot.BeginProposal();
GameConfig decoded = await DecodeAsync(sourceEvent);
ConfigStageResult result = proposal.Stage(decoded);

if (result.Status == ConfigStageStatus.Staged)
{
    NotifyPending(result.ProposalSequence);
}
```

提案记录来源事件的顺序，而不是异步解码完成顺序。因此较早到达但较晚完成的有效候选值，不能
覆盖已经暂存的较新有效候选值。没有候选值时调用 `proposal.Discard()`；每个提案只能完成一次。

Flos 0.1 属于 1.0 前版本，后续 0.x 版本仍可能调整公共 API。
