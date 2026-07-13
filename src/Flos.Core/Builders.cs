using System;
using System.Collections.Generic;

namespace Flos
{

/// <summary>Collects explicit Module and Schedule declarations for one Runtime.</summary>
/// <remarks>
/// The complete builder tree is intended for serialized Composition Root use; concurrent
/// mutation or Build calls are not supported.
/// </remarks>
public sealed class RuntimeBuilder
{
    private readonly BuilderRoot _root;

    /// <summary>Creates an empty mutable Runtime definition.</summary>
    public RuntimeBuilder()
    {
        _root = new BuilderRoot();
    }

    /// <summary>Registers a Module with an ordinal, Runtime-local stable ID.</summary>
    /// <param name="id">The non-empty Module ID, preserved without normalization.</param>
    /// <returns>The Module declaration token.</returns>
    public ModuleBuilder Module(string id)
    {
        _root.EnsureMutable();
        BuilderArgument.ValidateId(id, nameof(id));

        var module = new ModuleBuilder(_root, id, _root.Modules.Count);
        _root.Modules.Add(module);
        return module;
    }

    /// <summary>Registers a typed, host-invoked Schedule definition.</summary>
    /// <typeparam name="TInput">The per-invocation input type.</typeparam>
    /// <typeparam name="TOutput">The completed output type.</typeparam>
    /// <param name="id">The non-empty Schedule ID, preserved without normalization.</param>
    /// <returns>The Schedule declaration token.</returns>
    public ScheduleBuilder<TInput, TOutput> Schedule<TInput, TOutput>(string id)
    {
        _root.EnsureMutable();
        BuilderArgument.ValidateId(id, nameof(id));

        var definition = new ScheduleDefinition<TInput, TOutput>(
            _root,
            id,
            _root.Schedules.Count);
        var schedule = new ScheduleBuilder<TInput, TOutput>(definition);
        definition.BuilderToken = schedule;
        _root.Schedules.Add(definition);
        return schedule;
    }

    /// <summary>Configures the one Runtime-wide synchronous execution-thread policy.</summary>
    /// <param name="policy">The policy applied to every bound Schedule Handle.</param>
    /// <returns>This Runtime builder.</returns>
    /// <remarks>
    /// Repeating the same value is idempotent. A different second value is rejected so
    /// composition helpers cannot silently replace one another's thread contract.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="policy"/> is unknown.</exception>
    /// <exception cref="InvalidOperationException">
    /// A conflicting value was already selected, or the builder is frozen.
    /// </exception>
    public RuntimeBuilder UseExecutionThreadPolicy(ExecutionThreadPolicy policy)
    {
        _root.EnsureMutable();
        if (policy != ExecutionThreadPolicy.BindOnFirstRun &&
            policy != ExecutionThreadPolicy.SerializedAnyThread)
        {
            throw new ArgumentOutOfRangeException(nameof(policy));
        }

        if (_root.HasExplicitExecutionThreadPolicy)
        {
            if (_root.ExecutionThreadPolicy != policy)
            {
                throw new InvalidOperationException(
                    "The Runtime execution-thread policy is already configured.");
            }

            return this;
        }

        _root.ExecutionThreadPolicy = policy;
        _root.HasExplicitExecutionThreadPolicy = true;
        return this;
    }

    /// <summary>Enables allocation-free execution-location publication for this Runtime.</summary>
    /// <returns>This Runtime builder.</returns>
    /// <remarks>Enabling is monotonic and repeated calls are idempotent.</remarks>
    /// <exception cref="InvalidOperationException">The builder is frozen.</exception>
    public RuntimeBuilder EnableNodeTracking()
    {
        _root.EnsureMutable();
        _root.IsNodeTrackingEnabled = true;
        return this;
    }

    /// <summary>Configures the one borrowed, Runtime-wide node probe.</summary>
    /// <param name="probe">The Host-owned probe; Runtime never disposes it.</param>
    /// <returns>This Runtime builder.</returns>
    /// <remarks>
    /// Repeating the same reference is idempotent. A different second reference is rejected.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="probe"/> is null.</exception>
    /// <exception cref="InvalidOperationException">
    /// A different probe is already configured, or the builder is frozen.
    /// </exception>
    public RuntimeBuilder UseNodeProbe(INodeProbe probe)
    {
        _root.EnsureMutable();
        if (probe is null)
        {
            throw new ArgumentNullException(nameof(probe));
        }

        if (_root.NodeProbe is null)
        {
            _root.NodeProbe = probe;
            return this;
        }

        if (!ReferenceEquals(_root.NodeProbe, probe))
        {
            throw new InvalidOperationException(
                "The Runtime node probe is already configured.");
        }

        return this;
    }

    /// <summary>
    /// Validates and compiles both static graphs, then freezes the complete builder tree.
    /// </summary>
    /// <returns>A Runtime backed by the immutable Plan and compiled static state.</returns>
    /// <exception cref="BuildException">One or more static declarations are invalid.</exception>
    /// <exception cref="InvalidOperationException">This builder has already built successfully.</exception>
    public RuntimeBuild Build()
    {
        _root.EnsureMutable();
        return BuilderCompiler.Build(_root);
    }
}

/// <summary>Declares one Runtime lifecycle Module and its direct dependencies.</summary>
public sealed class ModuleBuilder
{
    private readonly List<ModuleBuilder> _dependencies;
    private readonly List<OwnedResourceDeclaration> _ownedResources;
    private ModuleStartHook? _startHook;
    private ModuleStopHook? _stopHook;

    internal ModuleBuilder(BuilderRoot root, string id, int registrationOrdinal)
    {
        Root = root;
        Id = id;
        RegistrationOrdinal = registrationOrdinal;
        _dependencies = new List<ModuleBuilder>();
        _ownedResources = new List<OwnedResourceDeclaration>();
    }

    internal BuilderRoot Root { get; }

    internal string Id { get; }

    internal int RegistrationOrdinal { get; }

    internal IReadOnlyList<ModuleBuilder> Dependencies => _dependencies;

    internal IReadOnlyList<OwnedResourceDeclaration> OwnedResources => _ownedResources;

    internal ModuleStartHook? StartHook => _startHook;

    internal ModuleStopHook? StopHook => _stopHook;

    /// <summary>Declares that this Module starts after the supplied Module.</summary>
    /// <param name="dependency">A Module token. Build validates its Runtime affinity.</param>
    /// <returns>This Module builder.</returns>
    public ModuleBuilder DependsOn(ModuleBuilder dependency)
    {
        Root.EnsureMutable();
        if (dependency is null)
        {
            throw new ArgumentNullException(nameof(dependency));
        }

        for (int index = 0; index < _dependencies.Count; index++)
        {
            if (ReferenceEquals(_dependencies[index], dependency))
            {
                return this;
            }
        }

        _dependencies.Add(dependency);
        Root.ModuleTokenDeclarations.Add(
            ModuleTokenDeclaration.ForDependency(this, dependency));
        return this;
    }

    /// <summary>Registers this Module's single asynchronous startup hook.</summary>
    /// <param name="hook">The hook invoked in compiled Module topology order.</param>
    /// <returns>This Module builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="hook"/> is null.</exception>
    /// <exception cref="InvalidOperationException">A Start hook is already registered, or the builder is frozen.</exception>
    public ModuleBuilder OnStart(ModuleStartHook hook)
    {
        Root.EnsureMutable();
        if (hook is null)
        {
            throw new ArgumentNullException(nameof(hook));
        }

        if (_startHook is not null)
        {
            throw new InvalidOperationException("A Module can register only one Start hook.");
        }

        _startHook = hook;
        return this;
    }

    /// <summary>Registers this Module's single asynchronous shutdown hook.</summary>
    /// <param name="hook">The hook invoked before this Module's owned resources are released.</param>
    /// <returns>This Module builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="hook"/> is null.</exception>
    /// <exception cref="InvalidOperationException">A Stop hook is already registered, or the builder is frozen.</exception>
    public ModuleBuilder OnStop(ModuleStopHook hook)
    {
        Root.EnsureMutable();
        if (hook is null)
        {
            throw new ArgumentNullException(nameof(hook));
        }

        if (_stopHook is not null)
        {
            throw new InvalidOperationException("A Module can register only one Stop hook.");
        }

        _stopHook = hook;
        return this;
    }

    /// <summary>
    /// Registers a prebuilt reference for synchronous release by the built Runtime.
    /// </summary>
    /// <typeparam name="T">A reference type with an explicit synchronous disposal path.</typeparam>
    /// <param name="prebuilt">The reference whose ownership transfers only after Build succeeds.</param>
    /// <returns>The same reference.</returns>
    /// <remarks>
    /// A repeated reference is reported by Build with the structured
    /// <c>duplicate-ownership</c> code. The selected synchronous path is never changed by
    /// probing other interfaces.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="prebuilt"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The builder tree is frozen.</exception>
    public T Own<T>(T prebuilt) where T : class, IDisposable
    {
        Root.EnsureMutable();
        if (prebuilt is null)
        {
            throw new ArgumentNullException(nameof(prebuilt));
        }

        AddOwned(prebuilt, isAsync: false);
        return prebuilt;
    }

    /// <summary>
    /// Registers a prebuilt reference for asynchronous release by the built Runtime.
    /// </summary>
    /// <typeparam name="T">A reference type with an explicit asynchronous disposal path.</typeparam>
    /// <param name="prebuilt">The reference whose ownership transfers only after Build succeeds.</param>
    /// <returns>The same reference.</returns>
    /// <remarks>
    /// A repeated reference is reported by Build with the structured
    /// <c>duplicate-ownership</c> code. The selected asynchronous path is never changed by
    /// probing other interfaces.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="prebuilt"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The builder tree is frozen.</exception>
    public T OwnAsync<T>(T prebuilt) where T : class, IAsyncDisposable
    {
        Root.EnsureMutable();
        if (prebuilt is null)
        {
            throw new ArgumentNullException(nameof(prebuilt));
        }

        AddOwned(prebuilt, isAsync: true);
        return prebuilt;
    }

    private void AddOwned(object resource, bool isAsync)
    {
        var declaration = new OwnedResourceDeclaration(this, resource, isAsync);
        _ownedResources.Add(declaration);
        Root.OwnershipDeclarations.Add(declaration);
    }
}

/// <summary>Executes one Schedule node synchronously with a read-only input reference.</summary>
/// <typeparam name="TInput">The per-Invocation input type.</typeparam>
/// <param name="input">The input shared by every node in the Invocation.</param>
/// <remarks>
/// The by-reference parameter makes asynchronous implementations invalid C# while avoiding a
/// copy for value-type inputs. Lambda parameters must declare the <see langword="in"/> modifier.
/// </remarks>
public delegate void ScheduleStep<TInput>(in TInput input);

/// <summary>Declares a typed Schedule DAG and its unique completion factory.</summary>
/// <typeparam name="TInput">The per-invocation input type.</typeparam>
/// <typeparam name="TOutput">The completed output type.</typeparam>
public sealed class ScheduleBuilder<TInput, TOutput>
{
    private readonly ScheduleDefinition<TInput, TOutput> _definition;
    private StandardLogicLayout<TInput>? _standardLayout;
    private NodeRef _inputApplied;
    private NodeRef _simulationCompleted;

    internal ScheduleBuilder(ScheduleDefinition<TInput, TOutput> definition)
    {
        _definition = definition;
    }

    internal ScheduleDefinition<TInput, TOutput> Definition => _definition;

    /// <summary>Registers a synchronous Schedule node.</summary>
    /// <param name="id">The non-empty node ID, unique within this Schedule.</param>
    /// <param name="step">The synchronous node delegate. Build never invokes it.</param>
    /// <returns>An opaque token for edges and Module metadata.</returns>
    public NodeRef Add(string id, ScheduleStep<TInput> step)
    {
        _definition.Root.EnsureMutable();
        BuilderArgument.ValidateId(id, nameof(id));
        if (step is null)
        {
            throw new ArgumentNullException(nameof(step));
        }

        return _definition.AddNode(id, step);
    }

    /// <summary>Registers an ordinary, delegate-free ordering anchor.</summary>
    /// <param name="id">The non-empty anchor ID, unique within this Schedule.</param>
    /// <returns>An opaque token for edges and Module metadata.</returns>
    public NodeRef Anchor(string id)
    {
        _definition.Root.EnsureMutable();
        BuilderArgument.ValidateId(id, nameof(id));
        return _definition.AddNode(id, step: null);
    }

    /// <summary>Registers the factory that runs after every compiled node succeeds.</summary>
    /// <param name="outputFactory">The synchronous output factory. Build never invokes it.</param>
    public void CompleteWith(Func<TOutput> outputFactory)
    {
        _definition.Root.EnsureMutable();
        if (outputFactory is null)
        {
            throw new ArgumentNullException(nameof(outputFactory));
        }

        _definition.CompletionFactories.Add(outputFactory);
    }

    /// <summary>Declares one directed before-to-after node edge.</summary>
    /// <param name="before">The predecessor token.</param>
    /// <param name="after">The successor token.</param>
    public void AddEdge(NodeRef before, NodeRef after)
    {
        _definition.Root.EnsureMutable();
        _definition.AddEdge(before, after);
    }

    /// <summary>Associates a Schedule node with lifecycle Module metadata.</summary>
    /// <param name="node">The node token.</param>
    /// <param name="module">The Module token whose affinity Build validates.</param>
    public void AssociateWithModule(NodeRef node, ModuleBuilder module)
    {
        _definition.Root.EnsureMutable();
        if (module is null)
        {
            throw new ArgumentNullException(nameof(module));
        }

        _definition.AddAssociation(node, module);
    }

    /// <summary>
    /// Installs and returns the canonical Ingest/Simulate/Observe ordering layout.
    /// </summary>
    /// <returns>The single layout associated with this Schedule builder.</returns>
    public StandardLogicLayout<TInput> UseStandardLogicLayout()
    {
        _definition.Root.EnsureMutable();
        if (_standardLayout is not null)
        {
            return _standardLayout;
        }

        _inputApplied = _definition.AddNode(
            StandardLayoutIds.InputApplied,
            step: null);
        _simulationCompleted = _definition.AddNode(
            StandardLayoutIds.SimulationCompleted,
            step: null);
        _definition.AddEdge(_inputApplied, _simulationCompleted);
        _standardLayout = new StandardLogicLayout<TInput>(AddStandardNode);
        return _standardLayout;
    }

    private NodeRef AddStandardNode(
        StandardLogicRegion region,
        string id,
        ScheduleStep<TInput> step)
    {
        NodeRef node = Add(id, step);
        switch (region)
        {
            case StandardLogicRegion.Ingest:
                AddEdge(node, _inputApplied);
                break;
            case StandardLogicRegion.Simulate:
                AddEdge(_inputApplied, node);
                AddEdge(node, _simulationCompleted);
                break;
            case StandardLogicRegion.Observe:
                AddEdge(_simulationCompleted, node);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(region));
        }

        return node;
    }
}

/// <summary>
/// Registers ordinary nodes and edges in the canonical logic-pipeline regions.
/// </summary>
/// <typeparam name="TInput">The owning Schedule's input type.</typeparam>
public sealed class StandardLogicLayout<TInput>
{
    private readonly Func<StandardLogicRegion, string, ScheduleStep<TInput>, NodeRef> _add;

    internal StandardLogicLayout(
        Func<StandardLogicRegion, string, ScheduleStep<TInput>, NodeRef> add)
    {
        _add = add;
    }

    /// <summary>Registers a node before the input-applied anchor.</summary>
    public NodeRef Ingest(string id, ScheduleStep<TInput> step) =>
        _add(StandardLogicRegion.Ingest, id, step);

    /// <summary>Registers a node between the two standard anchors.</summary>
    public NodeRef Simulate(string id, ScheduleStep<TInput> step) =>
        _add(StandardLogicRegion.Simulate, id, step);

    /// <summary>Registers a node after the simulation-completed anchor.</summary>
    public NodeRef Observe(string id, ScheduleStep<TInput> step) =>
        _add(StandardLogicRegion.Observe, id, step);
}

internal sealed class BuilderRoot
{
    internal BuilderRoot()
    {
        Modules = new List<ModuleBuilder>();
        Schedules = new List<ScheduleDefinition>();
        ModuleTokenDeclarations = new List<ModuleTokenDeclaration>();
        OwnershipDeclarations = new List<OwnedResourceDeclaration>();
    }

    internal List<ModuleBuilder> Modules { get; }

    internal List<ScheduleDefinition> Schedules { get; }

    internal List<ModuleTokenDeclaration> ModuleTokenDeclarations { get; }

    internal List<OwnedResourceDeclaration> OwnershipDeclarations { get; }

    internal ExecutionThreadPolicy ExecutionThreadPolicy { get; set; } =
        ExecutionThreadPolicy.BindOnFirstRun;

    internal bool HasExplicitExecutionThreadPolicy { get; set; }

    internal bool IsNodeTrackingEnabled { get; set; }

    internal INodeProbe? NodeProbe { get; set; }

    internal bool IsFrozen { get; private set; }

    internal void EnsureMutable()
    {
        if (IsFrozen)
        {
            throw new InvalidOperationException(
                "The Runtime builder tree is frozen after a successful Build.");
        }
    }

    internal void Freeze()
    {
        IsFrozen = true;
    }
}

internal sealed class OwnedResourceDeclaration
{
    internal OwnedResourceDeclaration(ModuleBuilder owner, object resource, bool isAsync)
    {
        Owner = owner;
        Resource = resource;
        IsAsync = isAsync;
    }

    internal ModuleBuilder Owner { get; }

    internal object Resource { get; }

    internal bool IsAsync { get; }
}

internal abstract class ScheduleDefinition
{
    private readonly List<NodeDeclaration> _nodes;
    private readonly List<NodeEdgeDeclaration> _edges;
    private readonly List<NodeModuleAssociation> _associations;
    private int _nextGraphDeclarationOrdinal;

    protected ScheduleDefinition(BuilderRoot root, string id, int registrationOrdinal)
    {
        Root = root;
        Id = id;
        RegistrationOrdinal = registrationOrdinal;
        _nodes = new List<NodeDeclaration>();
        _edges = new List<NodeEdgeDeclaration>();
        _associations = new List<NodeModuleAssociation>();
        CompletionFactories = new List<Delegate>();
    }

    internal BuilderRoot Root { get; }

    internal string Id { get; }

    internal int RegistrationOrdinal { get; }

    internal object BuilderToken { get; set; } = null!;

    internal IReadOnlyList<NodeDeclaration> Nodes => _nodes;

    internal IReadOnlyList<NodeEdgeDeclaration> Edges => _edges;

    internal IReadOnlyList<NodeModuleAssociation> Associations => _associations;

    internal List<Delegate> CompletionFactories { get; }

    internal abstract Type InputType { get; }

    internal abstract Type OutputType { get; }

    internal NodeRef AddNode(string id, Delegate? step)
    {
        var node = new NodeDeclaration(this, id, _nodes.Count, step);
        _nodes.Add(node);
        return new NodeRef(this, node.RegistrationOrdinal);
    }

    internal void AddEdge(NodeRef before, NodeRef after)
    {
        for (int index = 0; index < _edges.Count; index++)
        {
            NodeEdgeDeclaration existing = _edges[index];
            if (existing.Before.SameToken(before) && existing.After.SameToken(after))
            {
                return;
            }
        }

        _edges.Add(new NodeEdgeDeclaration(
            before,
            after,
            _nextGraphDeclarationOrdinal++));
    }

    internal void AddAssociation(NodeRef node, ModuleBuilder module)
    {
        for (int index = 0; index < _associations.Count; index++)
        {
            NodeModuleAssociation existing = _associations[index];
            if (existing.Node.SameToken(node) && ReferenceEquals(existing.Module, module))
            {
                return;
            }
        }

        _associations.Add(new NodeModuleAssociation(
            node,
            module,
            _nextGraphDeclarationOrdinal++));
        Root.ModuleTokenDeclarations.Add(
            ModuleTokenDeclaration.ForAssociation(this, node, module));
    }
}

internal sealed class ScheduleDefinition<TInput, TOutput> : ScheduleDefinition
{
    internal ScheduleDefinition(BuilderRoot root, string id, int registrationOrdinal)
        : base(root, id, registrationOrdinal)
    {
    }

    internal override Type InputType => typeof(TInput);

    internal override Type OutputType => typeof(TOutput);
}

internal sealed class NodeDeclaration
{
    internal NodeDeclaration(
        ScheduleDefinition schedule,
        string id,
        int registrationOrdinal,
        Delegate? step)
    {
        Schedule = schedule;
        Id = id;
        RegistrationOrdinal = registrationOrdinal;
        Step = step;
    }

    internal ScheduleDefinition Schedule { get; }

    internal string Id { get; }

    internal int RegistrationOrdinal { get; }

    internal Delegate? Step { get; }
}

internal readonly struct NodeEdgeDeclaration
{
    internal NodeEdgeDeclaration(NodeRef before, NodeRef after, int ordinal)
    {
        Before = before;
        After = after;
        Ordinal = ordinal;
    }

    internal NodeRef Before { get; }

    internal NodeRef After { get; }

    internal int Ordinal { get; }
}

internal readonly struct NodeModuleAssociation
{
    internal NodeModuleAssociation(NodeRef node, ModuleBuilder module, int ordinal)
    {
        Node = node;
        Module = module;
        Ordinal = ordinal;
    }

    internal NodeRef Node { get; }

    internal ModuleBuilder Module { get; }

    internal int Ordinal { get; }
}

internal readonly struct ModuleTokenDeclaration
{
    private ModuleTokenDeclaration(
        ModuleBuilder? owner,
        ModuleBuilder module,
        ScheduleDefinition? schedule,
        NodeRef node)
    {
        Owner = owner;
        Module = module;
        Schedule = schedule;
        Node = node;
    }

    internal ModuleBuilder? Owner { get; }

    internal ModuleBuilder Module { get; }

    internal ScheduleDefinition? Schedule { get; }

    internal NodeRef Node { get; }

    internal bool IsDependency => Owner is not null;

    internal static ModuleTokenDeclaration ForDependency(
        ModuleBuilder owner,
        ModuleBuilder dependency) =>
        new ModuleTokenDeclaration(owner, dependency, schedule: null, default);

    internal static ModuleTokenDeclaration ForAssociation(
        ScheduleDefinition schedule,
        NodeRef node,
        ModuleBuilder module) =>
        new ModuleTokenDeclaration(owner: null, module, schedule, node);
}

internal enum StandardLogicRegion : byte
{
    Ingest,
    Simulate,
    Observe
}

internal static class StandardLayoutIds
{
    internal const string InputApplied = "$flos.standard.input-applied";
    internal const string SimulationCompleted = "$flos.standard.simulation-completed";
}

internal static class BuilderArgument
{
    internal static void ValidateId(string id, string parameterName)
    {
        if (id is null)
        {
            throw new ArgumentNullException(parameterName);
        }

        if (id.Length == 0)
        {
            throw new ArgumentException("An ID cannot be empty.", parameterName);
        }
    }
}
}
