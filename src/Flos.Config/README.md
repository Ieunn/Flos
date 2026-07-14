# Flos.Config

[简体中文](https://github.com/Ieunn/Flos/blob/main/src/Flos.Config/README.zh-CN.md) ·
[Configuration guide](https://github.com/Ieunn/Flos/blob/main/docs/configuration.md)

`Flos.Config` validates decoded, strongly typed configuration roots, stages candidates from
concurrent producers with latest-valid-wins semantics, and atomically publishes complete snapshots
from one authoritative writer.

The package targets .NET Standard 2.1, has no third-party runtime dependencies, and has no
dependency on `Flos.Core`.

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

`Stage` runs the application validator on its caller, freezes the issue report, and preallocates
the publication objects. `TryApplyLatest` invokes no user code and allocates no objects on its
publish and no-pending paths. Configuration roots remain application-owned deeply immutable object
graphs; the package does not decode files or clone roots.

Flos 0.1 is pre-1.0 and its public API may change in later 0.x releases.
