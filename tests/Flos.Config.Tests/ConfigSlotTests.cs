using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Flos.Config;
using Xunit;

namespace Flos.Config.Tests;

public sealed class ConfigSlotTests
{
    [Fact]
    public void InvalidInitialValueThrowsFrozenAggregateReport()
    {
        ConfigValidationException error = Assert.Throws<ConfigValidationException>(
            () => new ConfigSlot<TestConfig>(new TestConfig(-1), Validate));

        ConfigValidationIssue issue = Assert.Single(error.Issues);
        Assert.Equal("value", issue.Path);
        Assert.Equal("negative", issue.Code);
        Assert.Throws<NotSupportedException>(
            () => ((IList<ConfigValidationIssue>)error.Issues).Clear());
    }

    [Fact]
    public void StageAndApplyPublishOneCoherentRevisionAndChange()
    {
        var initial = new TestConfig(0);
        var candidate = new TestConfig(1);
        var slot = new ConfigSlot<TestConfig>(initial, Validate);

        ConfigStageResult staged = slot.Stage(candidate);

        Assert.Equal(ConfigStageStatus.Staged, staged.Status);
        Assert.Equal(0, staged.ProposalSequence);
        Assert.Empty(staged.Issues);
        Assert.True(slot.TryApplyLatest(out ConfigChange<TestConfig>? maybeChange));
        ConfigChange<TestConfig> change = Assert.IsType<ConfigChange<TestConfig>>(maybeChange);
        Assert.Equal(0, change.Previous.Revision);
        Assert.Same(initial, change.Previous.Value);
        Assert.Equal(1, change.Current.Revision);
        Assert.Same(candidate, change.Current.Value);
        Assert.Equal(staged.ProposalSequence, change.ProposalSequence);
        Assert.Same(change.Current, slot.Current);
        Assert.Same(candidate, slot.CurrentValue);
        Assert.False(slot.TryApplyLatest(out _));
    }

    [Fact]
    public void NewerValidProposalWinsEvenWhenOlderFinishesLater()
    {
        var slot = new ConfigSlot<TestConfig>(new TestConfig(0), Validate);
        ConfigProposal<TestConfig> older = slot.BeginProposal();
        ConfigProposal<TestConfig> newer = slot.BeginProposal();

        ConfigStageResult newerResult = newer.Stage(new TestConfig(2));
        ConfigStageResult olderResult = older.Stage(new TestConfig(1));

        Assert.Equal(ConfigStageStatus.Staged, newerResult.Status);
        Assert.Equal(ConfigStageStatus.Superseded, olderResult.Status);
        Assert.True(slot.TryApplyLatest(out ConfigChange<TestConfig>? maybeChange));
        ConfigChange<TestConfig> change = Assert.IsType<ConfigChange<TestConfig>>(maybeChange);
        Assert.Equal(newer.ProposalSequence, change.ProposalSequence);
        Assert.Equal(2, change.Current.Value.Value);
    }

    [Fact]
    public void NewerInvalidProposalDoesNotSuppressOlderValidProposal()
    {
        var slot = new ConfigSlot<TestConfig>(new TestConfig(0), Validate);
        ConfigProposal<TestConfig> older = slot.BeginProposal();
        ConfigProposal<TestConfig> newer = slot.BeginProposal();

        ConfigStageResult rejected = newer.Stage(new TestConfig(-2));
        ConfigStageResult staged = older.Stage(new TestConfig(1));

        Assert.Equal(ConfigStageStatus.Rejected, rejected.Status);
        Assert.Single(rejected.Issues);
        Assert.Equal(ConfigStageStatus.Staged, staged.Status);
        Assert.True(slot.TryApplyLatest(out ConfigChange<TestConfig>? maybeChange));
        ConfigChange<TestConfig> change = Assert.IsType<ConfigChange<TestConfig>>(maybeChange);
        Assert.Equal(older.ProposalSequence, change.ProposalSequence);
        Assert.Equal(1, change.Current.Value.Value);
    }

    [Fact]
    public void ProposalCanBeCompletedExactlyOnceOrDiscarded()
    {
        var slot = new ConfigSlot<TestConfig>(new TestConfig(0), Validate);
        ConfigProposal<TestConfig> staged = slot.BeginProposal();
        ConfigProposal<TestConfig> discarded = slot.BeginProposal();
        ConfigProposal<TestConfig> rejected = slot.BeginProposal();

        Assert.Equal(ConfigStageStatus.Staged, staged.Stage(new TestConfig(1)).Status);
        Assert.Throws<InvalidOperationException>(() => staged.Stage(new TestConfig(2)));

        discarded.Discard();
        Assert.Throws<InvalidOperationException>(() => discarded.Discard());
        Assert.Throws<InvalidOperationException>(() => discarded.Stage(new TestConfig(2)));

        Assert.Equal(ConfigStageStatus.Rejected, rejected.Stage(new TestConfig(-1)).Status);
        Assert.Throws<InvalidOperationException>(() => rejected.Stage(new TestConfig(2)));
    }

    [Fact]
    public void ConcurrentStagingAlwaysLeavesHighestValidSourceSequencePending()
    {
        const int proposalCount = 256;
        var slot = new ConfigSlot<TestConfig>(new TestConfig(0), Validate);
        ConfigProposal<TestConfig>[] proposals = Enumerable.Range(0, proposalCount)
            .Select(_ => slot.BeginProposal())
            .ToArray();
        var results = new ConfigStageResult[proposalCount];

        Parallel.For(
            0,
            proposalCount,
            index => results[index] = proposals[index].Stage(new TestConfig(index)));

        Assert.DoesNotContain(results, static result => result.Status == ConfigStageStatus.Rejected);
        Assert.Equal(ConfigStageStatus.Staged, results[^1].Status);
        Assert.True(slot.TryApplyLatest(out ConfigChange<TestConfig>? maybeChange));
        ConfigChange<TestConfig> change = Assert.IsType<ConfigChange<TestConfig>>(maybeChange);
        Assert.Equal(proposals[^1].ProposalSequence, change.ProposalSequence);
        Assert.Equal(proposalCount - 1, change.Current.Value.Value);
    }

    [Fact]
    public void StageFreezesValidatorReportBeforeReturning()
    {
        var mutableReport = new List<ConfigValidationIssue>();
        var slot = new ConfigSlot<TestConfig>(
            new TestConfig(0),
            config => config.Value < 0 ? mutableReport : Array.Empty<ConfigValidationIssue>());
        mutableReport.Add(new ConfigValidationIssue("value", "negative", "Must not be negative."));

        ConfigStageResult rejected = slot.Stage(new TestConfig(-1));
        mutableReport.Clear();

        Assert.Equal(ConfigStageStatus.Rejected, rejected.Status);
        Assert.Single(rejected.Issues);
        Assert.False(slot.TryApplyLatest(out _));
    }

    private static IReadOnlyList<ConfigValidationIssue> Validate(TestConfig config)
    {
        return config.IsValid && config.Value >= 0
            ? Array.Empty<ConfigValidationIssue>()
            : new[]
            {
                new ConfigValidationIssue(
                    "value",
                    "negative",
                    "Must not be negative."),
            };
    }

    private sealed record TestConfig(int Value, bool IsValid = true);
}
