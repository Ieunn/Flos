using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;

namespace Flos
{

/// <summary>Describes the immutable static structure produced by a successful Build.</summary>
public sealed class RuntimePlan
{
    internal RuntimePlan(ModulePlan[] modules, SchedulePlan[] schedules)
    {
        Modules = FrozenList.Wrap(modules);
        Schedules = FrozenList.Wrap(schedules);
    }

    /// <summary>Gets Modules in their compiled stable startup topology.</summary>
    public IReadOnlyList<ModulePlan> Modules { get; }

    /// <summary>Gets Schedules in registration order.</summary>
    public IReadOnlyList<SchedulePlan> Schedules { get; }
}

/// <summary>Describes one Module in the immutable Runtime Plan.</summary>
public sealed class ModulePlan
{
    internal ModulePlan(string id, int[] dependencyIndices)
    {
        Id = id;
        DependencyIndices = FrozenList.Wrap(dependencyIndices);
    }

    /// <summary>Gets the original stable Module ID.</summary>
    public string Id { get; }

    /// <summary>
    /// Gets the sorted Plan indices of this Module's direct dependencies.
    /// </summary>
    public IReadOnlyList<int> DependencyIndices { get; }
}

/// <summary>Describes one Schedule in the immutable Runtime Plan.</summary>
public sealed class SchedulePlan
{
    internal SchedulePlan(
        ScheduleId id,
        Type inputType,
        Type outputType,
        NodePlan[] nodes,
        ScheduleEdge[] edges)
    {
        Id = id;
        InputType = inputType;
        OutputType = outputType;
        Nodes = FrozenList.Wrap(nodes);
        Edges = FrozenList.Wrap(edges);
    }

    /// <summary>Gets the Schedule's stable ID.</summary>
    public ScheduleId Id { get; }

    /// <summary>Gets the declared input type.</summary>
    public Type InputType { get; }

    /// <summary>Gets the declared output type.</summary>
    public Type OutputType { get; }

    /// <summary>Gets nodes in the exact compiled topology consumed by execution.</summary>
    public IReadOnlyList<NodePlan> Nodes { get; }

    /// <summary>Gets canonical directed edges expressed as node Plan indices.</summary>
    public IReadOnlyList<ScheduleEdge> Edges { get; }
}

/// <summary>Describes one compiled Schedule node.</summary>
public sealed class NodePlan
{
    internal NodePlan(string id, int? moduleIndex)
    {
        Id = id;
        ModuleIndex = moduleIndex;
    }

    /// <summary>Gets the original stable node ID.</summary>
    public string Id { get; }

    /// <summary>Gets the owning Module Plan index, or null when unassociated.</summary>
    public int? ModuleIndex { get; }
}

/// <summary>Describes one canonical directed edge in a Schedule Plan.</summary>
public readonly struct ScheduleEdge
{
    internal ScheduleEdge(int beforeNodeIndex, int afterNodeIndex)
    {
        BeforeNodeIndex = beforeNodeIndex;
        AfterNodeIndex = afterNodeIndex;
    }

    /// <summary>Gets the Plan index of the predecessor node.</summary>
    public int BeforeNodeIndex { get; }

    /// <summary>Gets the Plan index of the successor node.</summary>
    public int AfterNodeIndex { get; }
}

/// <summary>Represents the successful result of static Runtime composition.</summary>
public sealed class RuntimeBuild
{
    internal RuntimeBuild(GameRuntime runtime, BuilderRoot source)
    {
        Runtime = runtime;
        Source = source;
    }

    /// <summary>Gets the Runtime that owns this Build's frozen Plan and compiled state.</summary>
    public GameRuntime Runtime { get; }

    /// <summary>Returns the one typed execution Handle for a Schedule compiled by this Build.</summary>
    /// <typeparam name="TInput">The Schedule input type.</typeparam>
    /// <typeparam name="TOutput">The Schedule completed-output type.</typeparam>
    /// <param name="schedule">The exact frozen Schedule builder token from this Build.</param>
    /// <returns>The stable Handle cached for that compiled Schedule.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="schedule"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="schedule"/> belongs to another builder or Build.
    /// </exception>
    public ScheduleHandle<TInput, TOutput> Bind<TInput, TOutput>(
        ScheduleBuilder<TInput, TOutput> schedule)
    {
        if (schedule is null)
        {
            throw new ArgumentNullException(nameof(schedule));
        }

        ScheduleDefinition<TInput, TOutput> definition = schedule.Definition;
        int scheduleIndex = definition.RegistrationOrdinal;
        if (!ReferenceEquals(definition.Root, Source) ||
            scheduleIndex < 0 ||
            scheduleIndex >= Runtime.Compiled.Schedules.Length ||
            !ReferenceEquals(Source.Schedules[scheduleIndex], definition))
        {
            throw new ArgumentException(
                "The Schedule token was not compiled by this RuntimeBuild.",
                nameof(schedule));
        }

        CompiledSchedule compiled = Runtime.Compiled.Schedules[scheduleIndex];
        if (compiled.ScheduleIndex != scheduleIndex)
        {
            throw new ArgumentException(
                "The Schedule token was not compiled by this RuntimeBuild.",
                nameof(schedule));
        }

        lock (compiled)
        {
            if (compiled.Handle is null)
            {
                compiled.Handle = new ScheduleHandle<TInput, TOutput>(
                    Runtime,
                    compiled,
                    Runtime.Plan.Schedules[scheduleIndex]);
            }

            return (ScheduleHandle<TInput, TOutput>)compiled.Handle;
        }
    }

    internal BuilderRoot Source { get; }
}

/// <summary>Owns the frozen Plan and compiled static state for one game-logic instance.</summary>
public sealed partial class GameRuntime
{
    internal GameRuntime(RuntimePlan plan, CompiledRuntime compiled)
    {
        Plan = plan;
        Compiled = compiled;
        _executionThreadPolicy = compiled.ExecutionThreadPolicy;
        _isNodeTrackingEnabled = compiled.IsNodeTrackingEnabled;
        _nodeTracking = compiled.IsNodeTrackingEnabled
            ? new NodeTrackingState()
            : null;
        _nodeProbe = compiled.NodeProbe;
        _executionObservationMode = (ExecutionObservationMode)(
            (compiled.IsNodeTrackingEnabled
                ? (byte)ExecutionObservationMode.Tracking
                : (byte)ExecutionObservationMode.None) |
            (compiled.NodeProbe is not null
                ? (byte)ExecutionObservationMode.Probe
                : (byte)ExecutionObservationMode.None));
        InitializeLifecycle();
    }

    /// <summary>Gets the immutable static Runtime Plan.</summary>
    public RuntimePlan Plan { get; }

    internal CompiledRuntime Compiled { get; }
}

internal sealed class CompiledRuntime
{
    internal CompiledRuntime(
        CompiledModule[] modules,
        CompiledSchedule[] schedules,
        ExecutionThreadPolicy executionThreadPolicy,
        bool isNodeTrackingEnabled,
        INodeProbe? nodeProbe)
    {
        Modules = modules;
        Schedules = schedules;
        ExecutionThreadPolicy = executionThreadPolicy;
        IsNodeTrackingEnabled = isNodeTrackingEnabled;
        NodeProbe = nodeProbe;
    }

    internal CompiledModule[] Modules { get; }

    internal CompiledSchedule[] Schedules { get; }

    internal ExecutionThreadPolicy ExecutionThreadPolicy { get; }

    internal bool IsNodeTrackingEnabled { get; }

    internal INodeProbe? NodeProbe { get; set; }

    internal void ReleaseTerminalReferencesUnderLock()
    {
        NodeProbe = null;

        for (int moduleIndex = 0; moduleIndex < Modules.Length; moduleIndex++)
        {
            Modules[moduleIndex].ReleaseTerminalReferencesUnderLock();
        }

        for (int scheduleIndex = 0; scheduleIndex < Schedules.Length; scheduleIndex++)
        {
            Schedules[scheduleIndex].ReleaseTerminalReferencesUnderLock();
        }
    }
}

internal sealed class CompiledSchedule
{
    private long _lastCompletedSequence = -1;
    private readonly int _scheduleIndex;

    internal CompiledSchedule(
        int scheduleIndex,
        Delegate?[] steps,
        Delegate outputFactory)
    {
        _scheduleIndex = scheduleIndex;
        Steps = steps;
        OutputFactory = outputFactory;
    }

    internal Delegate?[] Steps { get; }

    internal Delegate? OutputFactory { get; private set; }

    internal object? Handle { get; set; }

    internal int ScheduleIndex => _scheduleIndex;

    internal long LastCompletedSequence
    {
        get => Interlocked.Read(ref _lastCompletedSequence);
        set => Interlocked.Exchange(ref _lastCompletedSequence, value);
    }

    internal void ReleaseTerminalReferencesUnderLock()
    {
        Array.Clear(Steps, 0, Steps.Length);
        OutputFactory = null;
    }
}

internal static class FrozenList
{
    internal static ReadOnlyCollection<T> Wrap<T>(T[] items)
    {
        // The array is freshly produced for this immutable DTO and is never retained
        // by a mutable builder. The wrapper prevents an IReadOnlyList downcast to T[].
        return Array.AsReadOnly(items);
    }

    internal static ReadOnlyCollection<T> Copy<T>(IReadOnlyList<T> items)
    {
        var copy = new T[items.Count];
        for (int index = 0; index < copy.Length; index++)
        {
            copy[index] = items[index];
        }

        return Array.AsReadOnly(copy);
    }
}
}
