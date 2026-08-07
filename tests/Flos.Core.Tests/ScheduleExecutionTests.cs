using System;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Flos.Core.Tests;

public sealed class ScheduleExecutionTests
{
    [Fact]
    public async Task DefaultNodeExceptionStopsOnlyItsSchedule()
    {
        var marker = new InvalidOperationException("node failed");
        var builder = new RuntimeBuilder();
        ScheduleBuilder<Unit, Unit> failing = builder.Schedule("failing");
        failing.Step("explode", (in Unit _) => throw marker);
        ScheduleBuilder<Unit, Unit> healthy = builder.Schedule("healthy");
        await using GameRuntime runtime = builder.Build();
        ScheduleHandle<Unit, Unit> failingHandle = runtime.Bind(failing);
        ScheduleHandle<Unit, Unit> healthyHandle = runtime.Bind(healthy);
        await runtime.StartAsync();

        RunResult<Unit> first = failingHandle.Run();

        Assert.True(first.TryGetFault(out RuntimeFault? maybeFault));
        RuntimeFault fault = Assert.IsType<RuntimeFault>(maybeFault);
        Assert.Equal(RuntimeFaultKind.ScheduleNode, fault.Kind);
        Assert.Same(marker, fault.Exception);
        Assert.Equal(new ScheduleId("failing"), fault.ScheduleId);
        Assert.Equal(-1, fault.LastCompletedSequence);
        Assert.Equal(0, fault.AttemptedSequence);
        Assert.Equal("explode", fault.NodeId);
        Assert.Equal(RuntimeState.Running, runtime.State);
        Assert.Same(fault, failingHandle.Fault);
        Assert.False(runtime.WhenFaulted.IsCompleted);
        Assert.Equal(RunStatus.Completed, healthyHandle.Run().Status);

        RunResult<Unit> cached = failingHandle.Run();
        Assert.True(cached.TryGetFault(out RuntimeFault? maybeCachedFault));
        RuntimeFault cachedFault = Assert.IsType<RuntimeFault>(maybeCachedFault);
        Assert.Same(fault, cachedFault);

        ScheduleStatus failingStatus = runtime.GetDiagnostics().Schedules[0];
        Assert.Equal(ScheduleFailurePolicy.StopSchedule, failingStatus.FailurePolicy);
        Assert.Same(fault, failingStatus.Fault);
        Assert.Same(fault, failingStatus.LastFault);
    }

    [Fact]
    public async Task RetryableScheduleCanSucceedAtTheSameSequenceAfterFailure()
    {
        int attempts = 0;
        var marker = new InvalidOperationException("retry");
        var builder = new RuntimeBuilder();
        ScheduleBuilder<Unit, Unit> schedule = builder.Schedule("tick");
        schedule.UseFailurePolicy(ScheduleFailurePolicy.Retryable);
        schedule.Step(
            "maybe",
            (in Unit _) =>
            {
                if (attempts++ == 0)
                {
                    throw marker;
                }
            });
        await using GameRuntime runtime = builder.Build();
        ScheduleHandle<Unit, Unit> handle = runtime.Bind(schedule);
        await runtime.StartAsync();

        RunResult<Unit> failed = handle.Run();
        RunResult<Unit> retried = handle.Run();

        Assert.True(failed.TryGetFault(out RuntimeFault? fault));
        Assert.Same(marker, fault.Exception);
        Assert.Null(handle.Fault);
        Assert.True(retried.TryGetCompleted(out CompletedRun<Unit> completed));
        Assert.Equal(0, completed.Sequence);
        Assert.Equal(RuntimeState.Running, runtime.State);
        Assert.Same(fault, runtime.GetDiagnostics().Schedules[0].LastFault);
    }

    [Fact]
    public async Task StopRuntimePolicyPublishesRuntimeFault()
    {
        var marker = new InvalidOperationException("fatal");
        var builder = new RuntimeBuilder();
        ScheduleBuilder<Unit, Unit> schedule = builder.Schedule("tick");
        schedule.UseFailurePolicy(ScheduleFailurePolicy.StopRuntime);
        schedule.Step("explode", (in Unit _) => throw marker);
        await using GameRuntime runtime = builder.Build();
        ScheduleHandle<Unit, Unit> handle = runtime.Bind(schedule);
        await runtime.StartAsync();

        RunResult<Unit> result = handle.Run();

        Assert.True(result.TryGetFault(out RuntimeFault? fault));
        Assert.Same(marker, fault.Exception);
        Assert.Equal(RuntimeState.Faulted, runtime.State);
        Assert.Same(fault, await runtime.WhenFaulted);
    }

    [Fact]
    public async Task ReentrantRunIsRejectedAndProjectedThroughNodeFault()
    {
        var builder = new RuntimeBuilder();
        ScheduleBuilder<Unit, Unit> schedule = builder.Schedule("tick");
        ScheduleHandle<Unit, Unit>? handle = null;
        schedule.Step("reenter", (in Unit _) => handle!.Run());
        await using GameRuntime runtime = builder.Build();
        handle = runtime.Bind(schedule);
        await runtime.StartAsync();

        RunResult<Unit> result = handle.Run();

        Assert.True(result.TryGetFault(out RuntimeFault? maybeFault));
        RuntimeFault fault = Assert.IsType<RuntimeFault>(maybeFault);
        Assert.Equal(RuntimeFaultKind.ScheduleNode, fault.Kind);
        InvalidOperationException error = Assert.IsType<InvalidOperationException>(fault.Exception);
        Assert.Contains("concurrently or reentrantly", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BindOnFirstRunRejectsAnotherManagedThread()
    {
        var builder = new RuntimeBuilder();
        ScheduleBuilder<Unit, Unit> schedule = builder.Schedule("tick");
        await using GameRuntime runtime = builder.Build();
        ScheduleHandle<Unit, Unit> handle = runtime.Bind(schedule);
        await runtime.StartAsync();

        Assert.Equal(RunStatus.Completed, handle.Run().Status);
        Exception? error = await OnDedicatedThread(
            () => Record.Exception(() => handle.Run()));

        Assert.IsType<InvalidOperationException>(error);
    }

    [Fact]
    public async Task CallerSerializedAnyThreadAllowsSequentialRunsOnDifferentThreads()
    {
        var builder = new RuntimeBuilder();
        builder.UseExecutionThreadPolicy(ExecutionThreadPolicy.CallerSerializedAnyThread);
        ScheduleBuilder<Unit, Unit> schedule = builder.Schedule("tick");
        await using GameRuntime runtime = builder.Build();
        ScheduleHandle<Unit, Unit> handle = runtime.Bind(schedule);
        await runtime.StartAsync();

        ThreadRun first = await OnDedicatedThread(
            () => new ThreadRun(Environment.CurrentManagedThreadId, handle.Run()));
        ThreadRun second = await OnDedicatedThread(
            () => new ThreadRun(Environment.CurrentManagedThreadId, handle.Run()));

        Assert.NotEqual(first.ThreadId, second.ThreadId);
        Assert.True(first.Result.TryGetCompleted(out CompletedRun<Unit> firstCompleted));
        Assert.True(second.Result.TryGetCompleted(out CompletedRun<Unit> secondCompleted));
        Assert.Equal(0, firstCompleted.Sequence);
        Assert.Equal(1, secondCompleted.Sequence);
    }

    [Fact]
    public async Task ConcurrentRunIsRejectedWithoutInterruptingAdmittedRun()
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var builder = new RuntimeBuilder();
        builder.UseExecutionThreadPolicy(ExecutionThreadPolicy.CallerSerializedAnyThread);
        ScheduleBuilder<int, Unit> schedule = builder.Schedule<int>("tick");
        schedule.Step(
            "block",
            (in int input) =>
            {
                if (input == 1)
                {
                    entered.Set();
                    release.Wait(TimeSpan.FromSeconds(10));
                }
            });
        await using GameRuntime runtime = builder.Build();
        ScheduleHandle<int, Unit> handle = runtime.Bind(schedule);
        await runtime.StartAsync();

        Task<RunResult<Unit>> admitted = OnDedicatedThread(() => handle.Run(1));
        Assert.True(entered.Wait(TimeSpan.FromSeconds(5)));
        try
        {
            Assert.Throws<InvalidOperationException>(() => handle.Run(2));
            Assert.Equal(RunStatus.Busy, handle.TryRun(2).Status);
        }
        finally
        {
            release.Set();
        }

        Assert.Equal(RunStatus.Completed, (await admitted).Status);
    }

    private static Task<T> OnDedicatedThread<T>(Func<T> action)
    {
        return Task.Factory.StartNew(
            action,
            CancellationToken.None,
            TaskCreationOptions.LongRunning | TaskCreationOptions.DenyChildAttach,
            TaskScheduler.Default);
    }

    private readonly record struct ThreadRun(
        int ThreadId,
        RunResult<Unit> Result);
}
