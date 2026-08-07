using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Flos.Core.Tests;

public sealed class CompositionTests
{
    [Fact]
    public async Task ScheduleGraphUsesStableTopologicalOrderForPlanAndExecution()
    {
        string[] executionOrder = new string[3];
        int next = 0;
        var builder = new RuntimeBuilder();
        ScheduleBuilder<Unit, Unit> schedule = builder.Schedule("tick");
        ScheduleNode second = schedule.Step(
            "second",
            (in Unit _) => executionOrder[next++] = "second");
        ScheduleNode first = schedule.Step(
            "first",
            (in Unit _) => executionOrder[next++] = "first");
        ScheduleNode last = schedule.Step(
            "last",
            (in Unit _) => executionOrder[next++] = "last");
        second.Before(last);
        first.Before(last);

        await using GameRuntime runtime = builder.Build();
        ScheduleHandle<Unit, Unit> handle = runtime.Bind(schedule);

        Assert.Equal(
            new[] { "second", "first", "last" },
            runtime.Plan.Schedules[0].Nodes.Select(static node => node.Id).ToArray());

        await runtime.StartAsync();
        RunResult<Unit> result = handle.Run();

        Assert.Equal(RunStatus.Completed, result.Status);
        Assert.Equal(new[] { "second", "first", "last" }, executionOrder);
    }

    [Fact]
    public void ScheduleCycleProducesStructuredStableError()
    {
        var builder = new RuntimeBuilder();
        ScheduleBuilder<Unit, Unit> schedule = builder.Schedule("tick");
        ScheduleNode a = schedule.Anchor("a");
        ScheduleNode b = schedule.Anchor("b");
        a.Before(b);
        b.Before(a);

        BuildException error = Assert.Throws<BuildException>(() => builder.Build());

        BuildError buildError = Assert.Single(error.Errors);
        Assert.Equal(BuildErrorCodes.ScheduleCycle, buildError.Code);
        Assert.Equal(new[] { "tick", "a", "b" }, buildError.RelatedIds);
        Assert.Equal(new[] { "a", "b", "a" }, buildError.CyclePath);
    }

    [Fact]
    public async Task StandardRegionsEncodeDeclarationOrderAsPipelineEdges()
    {
        var execution = new System.Collections.Generic.List<string>();
        var builder = new RuntimeBuilder();
        ScheduleBuilder<Unit, Unit> schedule = builder.Schedule("tick");
        schedule.Observe("observe-1", (in Unit _) => execution.Add("observe-1"));
        schedule.Ingest("ingest-1", (in Unit _) => execution.Add("ingest-1"));
        schedule.Simulate("simulate-1", (in Unit _) => execution.Add("simulate-1"));
        schedule.Ingest("ingest-2", (in Unit _) => execution.Add("ingest-2"));
        schedule.Observe("observe-2", (in Unit _) => execution.Add("observe-2"));
        schedule.Simulate("simulate-2", (in Unit _) => execution.Add("simulate-2"));

        await using GameRuntime runtime = builder.Build();
        ScheduleHandle<Unit, Unit> handle = runtime.Bind(schedule);
        SchedulePlan plan = Assert.Single(runtime.Plan.Schedules);
        await runtime.StartAsync();

        Assert.Equal(RunStatus.Completed, handle.Run().Status);
        Assert.Equal(
            new[]
            {
                "ingest-1",
                "ingest-2",
                "simulate-1",
                "simulate-2",
                "observe-1",
                "observe-2",
            },
            execution);
        AssertEdge(plan, "ingest-1", "ingest-2");
        AssertEdge(plan, "simulate-1", "simulate-2");
        AssertEdge(plan, "observe-1", "observe-2");
    }

    [Fact]
    public void ModuleCycleProducesStructuredStableError()
    {
        var builder = new RuntimeBuilder();
        ModuleBuilder a = builder.Module("a");
        ModuleBuilder b = builder.Module("b");
        a.DependsOn(b);
        b.DependsOn(a);

        BuildException error = Assert.Throws<BuildException>(() => builder.Build());

        BuildError buildError = Assert.Single(error.Errors);
        Assert.Equal(BuildErrorCodes.ModuleCycle, buildError.Code);
        Assert.Equal(new[] { "a", "b" }, buildError.RelatedIds);
        Assert.Equal(new[] { "a", "b", "a" }, buildError.CyclePath);
    }

    [Fact]
    public async Task FailedBuildRemainsMutableAndSuccessfulBuildFreezesWholeTree()
    {
        var builder = new RuntimeBuilder();
        ScheduleBuilder<int, string> schedule = builder.Schedule<int, string>("format");

        BuildException firstError = Assert.Throws<BuildException>(() => builder.Build());
        Assert.Equal(BuildErrorCodes.MissingCompletion, Assert.Single(firstError.Errors).Code);

        schedule.CompleteWith(
            static (in int value) => value.ToString(CultureInfo.InvariantCulture));
        await using GameRuntime runtime = builder.Build();
        ScheduleHandle<int, string> handle = runtime.Bind(schedule);

        Assert.Throws<InvalidOperationException>(() => builder.Module("late"));
        Assert.Throws<InvalidOperationException>(
            () => schedule.Step("late", static (in int _) => { }));
        Assert.Throws<InvalidOperationException>(() => builder.Build());

        await runtime.StartAsync();
        RunResult<string> result = handle.Run(42);
        Assert.True(result.TryGetCompleted(out CompletedRun<string> completed));
        Assert.Equal(0, completed.Sequence);
        Assert.Equal("42", completed.Output);
    }

    private static void AssertEdge(SchedulePlan plan, string beforeId, string afterId)
    {
        int before = plan.Nodes
            .Select((node, index) => (node, index))
            .Single(pair => pair.node.Id == beforeId)
            .index;
        int after = plan.Nodes
            .Select((node, index) => (node, index))
            .Single(pair => pair.node.Id == afterId)
            .index;
        Assert.Contains(
            plan.Edges,
            edge => edge.BeforeNodeIndex == before && edge.AfterNodeIndex == after);
    }
}
