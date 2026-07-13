# Host integration

[Guidebook](README.md) · [简体中文](host-integration.zh-CN.md)

A host is the application environment that owns control flow around Flos. The same integration
contract applies whether the application is headless, server-side, web-facing, tool-based, or
embedded in a game engine.

## Responsibilities

The host owns the loop or callback that triggers work, the source and normalization of time, input
collection, thread placement, presentation, transport, and platform lifecycle. It also decides how
to stop accepting input after a Runtime fault and where final native cleanup must occur.

Flos owns the lifecycle and resources explicitly transferred to the Runtime, the compiled order of
each Schedule, execution admission, and the first Runtime fault. Keeping this division explicit
prevents hidden control-flow conflicts.

## Construct one application composition

An application can expose a small project type containing the Runtime and the handles needed by its
host:

```csharp
public sealed class GameComposition
{
    public GameComposition(
        GameRuntime runtime,
        ScheduleHandle<FrameInput, FrameOutput> frame)
    {
        Runtime = runtime;
        Frame = frame;
    }

    public GameRuntime Runtime { get; }
    public ScheduleHandle<FrameInput, FrameOutput> Frame { get; }
}
```

This type belongs to the application. It provides direct typed capabilities and avoids a global
Runtime or string-based service lookup.

## Start before opening input

A robust host builds the composition, awaits `StartAsync`, establishes observation of
`WhenFaulted`, and only then opens its external input route. If startup fails, no external input is
admitted and the Runtime completes rollback before `StartAsync` returns.

Keep any asynchronous supervision task in a field or another explicit owner. Platform lifecycle
methods that return `void` should initiate an observed task whose completion is joined later. This
avoids losing startup, fault-observation, or cleanup exceptions.

## Drive from the host's natural boundary

An engine can call a handle from a frame callback. A server can call one from a validated command
loop. A headless simulation can call one from a fixed-step loop. A web application can call one
after request decoding and authorization. The essential code is the same:

```csharp
RunOutcome<FrameOutput> outcome = composition.Frame.TryRun(input);

if (outcome.TryGetCompleted(out CompletedRun<FrameOutput> completed))
{
    Consume(completed.ScheduleId, completed.Sequence, completed.Output);
}
else if (outcome.TryGetFault(out RuntimeFault fault))
{
    CloseInput();
    PublishFault(fault);
}
```

Only a completed output should reach presentation, replication, or a response. The first successful
invocation also establishes thread affinity under the default execution policy, so the host should
make that call from the thread intended to own execution.

## Time and fixed steps

The host samples and normalizes elapsed time. When using `FixedStepAccumulator`, it controls how
many due steps to execute, whether to cap or discard backlog, and how to handle suspension. It calls
`ConsumeOne` after a completed logical step so that a fault does not silently consume simulation
time.

If several fixed steps run before presentation, each completed output may contain one-time facts.
The host can present only the newest observation, but it must preserve any facts that matter from
intermediate completed outputs.

## Shutdown

First close the host's external input route. Then close or drain project handoff structures as
required, await `GameRuntime.DisposeAsync`, join host-owned supervision tasks, and release the final
platform owner. A platform object with a short lifetime should not be the sole owner of an
incomplete asynchronous teardown.

Calling dispose during startup requests internal startup cancellation and waits for rollback.
Calling it after a Runtime fault still performs full cleanup.

## Host-specific code

Platform input types, scene objects, physics bodies, user-interface objects, transports, and
resource importers should remain in host-facing project code. Rules that genuinely depend on an
engine can be registered as explicit engine-bound nodes. Other rules can remain ordinary C#.

Changing hosts is an available project choice, not a required lifecycle. An application that keeps
one host can use the same boundaries to improve ownership and execution clarity.

Flos 0.1 does not publish an official Unity, Godot, or other engine bridge. Projects may integrate
Core directly; future official bridges require their own public API and compatibility policy.
