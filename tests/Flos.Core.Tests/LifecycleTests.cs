using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Flos.Core.Tests;

public sealed class LifecycleTests
{
    [Fact]
    public async Task StartStopAndResourcesFollowTopologyAndLifoOwnership()
    {
        var events = new List<string>();
        var builder = new RuntimeBuilder();
        ModuleBuilder storage = builder.Module("storage");
        storage.OnStart(
            (context, _) =>
            {
                events.Add("start-storage");
                context.Own(new RecordingDisposable(events, "dispose-storage-1"));
                context.Own(new RecordingDisposable(events, "dispose-storage-2"));
                return Task.CompletedTask;
            });
        storage.OnStop(
            () =>
            {
                events.Add("stop-storage");
                return Task.CompletedTask;
            });

        ModuleBuilder game = builder.Module("game").DependsOn(storage);
        game.OnStart(
            (context, _) =>
            {
                events.Add("start-game");
                context.Own(new RecordingDisposable(events, "dispose-game-1"));
                context.Own(new RecordingDisposable(events, "dispose-game-2"));
                return Task.CompletedTask;
            });
        game.OnStop(
            () =>
            {
                events.Add("stop-game");
                return Task.CompletedTask;
            });

        await using GameRuntime runtime = builder.Build();
        await runtime.StartAsync();
        await runtime.StopAsync();

        Assert.Equal(
            new[]
            {
                "start-storage",
                "start-game",
                "stop-game",
                "dispose-game-2",
                "dispose-game-1",
                "stop-storage",
                "dispose-storage-2",
                "dispose-storage-1",
            },
            events);
        Assert.Equal(RuntimeState.Stopped, runtime.State);
    }

    [Fact]
    public async Task StartupFailureRollsBackStartedModulesAndFailedModuleResources()
    {
        var events = new List<string>();
        var marker = new InvalidOperationException("startup failed");
        var builder = new RuntimeBuilder();
        ModuleBuilder first = builder.Module("first");
        first.OnStart(
            (context, _) =>
            {
                events.Add("start-first");
                context.Own(new RecordingDisposable(events, "dispose-first"));
                return Task.CompletedTask;
            });
        first.OnStop(
            () =>
            {
                events.Add("stop-first");
                return Task.CompletedTask;
            });

        ModuleBuilder second = builder.Module("second").DependsOn(first);
        second.OnStart(
            (context, _) =>
            {
                events.Add("start-second");
                context.Own(new RecordingDisposable(events, "dispose-second"));
                return Task.CompletedTask;
            });
        second.OnStop(
            () =>
            {
                events.Add("stop-second");
                return Task.CompletedTask;
            });

        ModuleBuilder failed = builder.Module("failed").DependsOn(second);
        failed.OnStart(
            (context, _) =>
            {
                events.Add("start-failed");
                context.Own(new RecordingDisposable(events, "dispose-failed"));
                throw marker;
            });
        failed.OnStop(
            () =>
            {
                events.Add("stop-failed");
                return Task.CompletedTask;
            });

        await using GameRuntime runtime = builder.Build();
        LifecycleStartException error =
            await Assert.ThrowsAsync<LifecycleStartException>(() => runtime.StartAsync());

        Assert.Same(marker, error.PrimaryException);
        Assert.Empty(error.RollbackExceptions);
        Assert.Equal(
            new[]
            {
                "start-first",
                "start-second",
                "start-failed",
                "dispose-failed",
                "stop-second",
                "dispose-second",
                "stop-first",
                "dispose-first",
            },
            events);
        Assert.Equal(RuntimeState.Stopped, runtime.State);
    }

    [Fact]
    public async Task StopCancelsAndJoinsAcceptedModuleOperation()
    {
        using var entered = new ManualResetEventSlim();
        using var completed = new ManualResetEventSlim();
        bool observedCancellation = false;
        var builder = new RuntimeBuilder();
        ModuleBuilder module = builder.Module("worker");
        module.OnStart(
            (context, _) =>
            {
                Assert.True(
                    context.Operations.TryStart(
                        "loop",
                        async stopping =>
                        {
                            entered.Set();
                            try
                            {
                                await Task.Delay(Timeout.InfiniteTimeSpan, stopping);
                            }
                            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
                            {
                                observedCancellation = true;
                            }
                            finally
                            {
                                completed.Set();
                            }
                        }));
                return Task.CompletedTask;
            });

        await using GameRuntime runtime = builder.Build();
        await runtime.StartAsync();
        Assert.True(entered.Wait(TimeSpan.FromSeconds(5)));

        await runtime.StopAsync();

        Assert.True(completed.IsSet);
        Assert.True(observedCancellation);
        Assert.Equal(RuntimeState.Stopped, runtime.State);
    }

    private sealed class RecordingDisposable : IDisposable
    {
        private readonly List<string> _events;
        private readonly string _name;

        internal RecordingDisposable(List<string> events, string name)
        {
            _events = events;
            _name = name;
        }

        public void Dispose()
        {
            _events.Add(_name);
        }
    }
}
