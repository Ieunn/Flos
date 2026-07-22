using System;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Flos.Core.Tests;

public sealed class ScheduleExecutionTests
{
    [Fact]
    public async Task NodeExceptionBecomesFirstCachedRuntimeFault()
    {
        var marker = new InvalidOperationException("node failed");
        var builder = new RuntimeBuilder();
        ScheduleBuilder<Unit, Unit> schedule = builder.Schedule("tick");
        schedule.Step("explode", (in Unit _) => throw marker);
        await using GameRuntime runtime = builder.Build();
        ScheduleHandle<Unit, Unit> handle = runtime.Bind(schedule);
        await runtime.StartAsync();

        RunResult<Unit> first = handle.Run();

        Assert.True(first.TryGetFault(out RuntimeFault? maybeFault));
        RuntimeFault fault = Assert.IsType<RuntimeFault>(maybeFault);
        Assert.Equal(RuntimeFaultKind.ScheduleNode, fault.Kind);
        Assert.Same(marker, fault.Exception);
        Assert.Equal(new ScheduleId("tick"), fault.ScheduleId);
        Assert.Equal(-1, fault.LastCompletedSequence);
        Assert.Equal(0, fault.AttemptedSequence);
        Assert.Equal("explode", fault.NodeId);
        Assert.Equal(RuntimeState.Faulted, runtime.State);
        Assert.Same(fault, await runtime.WhenFaulted);

        RunResult<Unit> cached = handle.Run();
        Assert.True(cached.TryGetFault(out RuntimeFault? maybeCachedFault));
        RuntimeFault cachedFault = Assert.IsType<RuntimeFault>(maybeCachedFault);
        Assert.Same(fault, cachedFault);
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
    public async Task SerializedAnyThreadAllowsSequentialRunsOnDifferentThreads()
    {
        var builder = new RuntimeBuilder();
        builder.UseExecutionThreadPolicy(ExecutionThreadPolicy.SerializedAnyThread);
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
        builder.UseExecutionThreadPolicy(ExecutionThreadPolicy.SerializedAnyThread);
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
