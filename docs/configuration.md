# Configuration

[Guidebook](README.md) · [简体中文](configuration.zh-CN.md)

`Flos.Config` validates, stages, and publishes strongly typed configuration roots. It is independent
of `Flos.Core`, so tools and hosts can use it without creating a Runtime.

Decoding files, parsing JSON or YAML, downloading content, migrating schemas, and importing engine
resources remain application responsibilities. `Flos.Config` begins after the application has
constructed a candidate value.

## Use an immutable root

A configuration root should be deeply immutable from the application's perspective. Related
tables, indexes, and derived values can then cross one atomic reference boundary together.

```csharp
public sealed record GameConfig(int MaximumHealth, int DamagePerHit);
```

`Flos.Config` does not clone or freeze the object graph.

## Validate candidates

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

    return issues;
}

var slot = new ConfigSlot<GameConfig>(
    new GameConfig(MaximumHealth: 100, DamagePerHit: 10),
    Validate);
```

The initial value is validated synchronously. Ordinary validation issues produce a
`ConfigValidationException`. An exception thrown by the validator itself propagates unchanged.

`ConfigSlot<T>` requires a reference-type root. Validators may run concurrently when different
callers invoke `Stage`, so the validator must be thread-safe and free of shared mutable side
effects. `ConfigValidationIssue.At(path, code, message)` describes a field or nested path;
`ConfigValidationIssue.Root(code, message)` avoids a magic empty path for a root-level issue.

## Stage from producers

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

For an already decoded candidate, `Stage(candidate)` allocates a monotonically increasing proposal
sequence, validates on the caller, and attempts to make a valid candidate pending. A rejected
proposal does not remove an already pending valid value. A null candidate throws
`ArgumentNullException`; validation issues produce a Rejected result.

When decoding or loading is asynchronous, allocate the sequence when the source event arrives—not
when its decoding happens to finish:

```csharp
async Task DecodeAndStageAsync(ConfigSlot<GameConfig> slot, SourceEvent sourceEvent)
{
    ConfigProposal<GameConfig> proposal = slot.BeginProposal();
    GameConfig candidate = await DecodeAsync(sourceEvent);

    ConfigStageResult result = proposal.Stage(candidate);
    if (result.Status == ConfigStageStatus.Rejected)
    {
        Report(result.Issues);
    }
}
```

The single-use proposal preserves source arrival order across the asynchronous gap. If event 2 finishes decoding
and stages a valid candidate before event 1, the later attempt to stage event 1 is Superseded. If
event 2 is invalid, it does not prevent the older valid candidate from becoming pending; the rule
is latest-valid-wins. If decoding produces no candidate, call `proposal.Discard()`; every proposal
can be completed exactly once.

## Apply from one authoritative writer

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

`TryApplyLatest` detaches one pending proposal and atomically publishes a complete
`ConfigSnapshot<T>`. Readers of `Current` observe either the previous root or the new root. The API
supports concurrent staging producers and requires one authoritative applying writer.

Readers that need only the root can use `CurrentValue`; use `Current` when the revision is also
part of the read.

The nullable annotation reflects the discriminated result: `change` is non-null on the `true`
branch and may be null on `false`. `Stage` performs validation and preallocates the pending snapshot,
change, and detached state. `TryApplyLatest` invokes no user code and allocates no objects on either
the publish or no-pending path.

When a Runtime uses live configuration, apply it at a defined game-logic boundary, such as an
ingestion node. A proposal staged during an invocation should become visible at a later boundary so
that one invocation sees one configuration revision.

## Structural and live configuration

Values consumed by an existing topology can usually be published live: tuning values, content
tables, curves, and feature parameters are common examples. Changes to Module or Schedule topology,
generic types, resource ownership, host capabilities, or engine object construction require a new
composition and Runtime.

File watching, decoding, schema migration, and candidate transport remain host services. This API
therefore provides live atomic data publication at a chosen boundary; it does not reload code or
mutate a built Runtime.
