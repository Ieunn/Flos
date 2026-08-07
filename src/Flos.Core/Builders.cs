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
        => ScheduleCore<TInput, TOutput>(id, defaultOutputFactory: null);

    /// <summary>Registers a typed, host-invoked Schedule definition.</summary>
    /// <typeparam name="TInput">The per-invocation input type.</typeparam>
    /// <typeparam name="TOutput">The completed output type.</typeparam>
    /// <param name="id">The non-default stable Schedule ID.</param>
    /// <returns>The Schedule declaration token.</returns>
    public ScheduleBuilder<TInput, TOutput> Schedule<TInput, TOutput>(ScheduleId id)
        => ScheduleCore<TInput, TOutput>(id.Value, defaultOutputFactory: null);

    /// <summary>Registers a typed Schedule whose completed output is <see cref="Unit"/>.</summary>
    /// <typeparam name="TInput">The per-invocation input type.</typeparam>
    /// <param name="id">The non-empty Schedule ID, preserved without normalization.</param>
    /// <returns>The Schedule declaration token.</returns>
    public ScheduleBuilder<TInput, Unit> Schedule<TInput>(string id) =>
        ScheduleCore<TInput, Unit>(id, ScheduleDefaults<TInput>.UnitOutput);

    /// <summary>Registers a typed Schedule whose completed output is <see cref="Unit"/>.</summary>
    /// <typeparam name="TInput">The per-invocation input type.</typeparam>
    /// <param name="id">The non-default stable Schedule ID.</param>
    /// <returns>The Schedule declaration token.</returns>
    public ScheduleBuilder<TInput, Unit> Schedule<TInput>(ScheduleId id) =>
        ScheduleCore<TInput, Unit>(id.Value, ScheduleDefaults<TInput>.UnitOutput);

    /// <summary>Registers a parameterless Schedule whose input and output are both Unit.</summary>
    /// <param name="id">The non-empty Schedule ID, preserved without normalization.</param>
    /// <returns>The Schedule declaration token.</returns>
    public ScheduleBuilder<Unit, Unit> Schedule(string id) =>
        ScheduleCore<Unit, Unit>(id, ScheduleDefaults<Unit>.UnitOutput);

    /// <summary>Registers a parameterless Schedule whose input and output are both Unit.</summary>
    /// <param name="id">The non-default stable Schedule ID.</param>
    /// <returns>The Schedule declaration token.</returns>
    public ScheduleBuilder<Unit, Unit> Schedule(ScheduleId id) =>
        ScheduleCore<Unit, Unit>(id.Value, ScheduleDefaults<Unit>.UnitOutput);

    private ScheduleBuilder<TInput, TOutput> ScheduleCore<TInput, TOutput>(
        string id,
        Delegate? defaultOutputFactory)
    {
        _root.EnsureMutable();
        BuilderArgument.ValidateId(id, nameof(id));

        var definition = new ScheduleDefinition<TInput, TOutput>(
            _root,
            id,
            _root.Schedules.Count,
            defaultOutputFactory);
        var schedule = new ScheduleBuilder<TInput, TOutput>(definition);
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
            policy != ExecutionThreadPolicy.CallerSerializedAnyThread)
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
    /// The borrowed probe attaches during accepted Start, before Module hooks execute.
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
    /// <remarks>
    /// A successful Build freezes its declaration tokens and releases their payload references;
    /// the returned Runtime owns the compiled delegates and resources, and retains the borrowed
    /// probe reference until shutdown without disposing it.
    /// </remarks>
    /// <exception cref="BuildException">One or more static declarations are invalid.</exception>
    /// <exception cref="InvalidOperationException">This builder has already built successfully.</exception>
    public GameRuntime Build()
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

    internal void ReleaseBuildReferences()
    {
        _dependencies.Clear();
        _ownedResources.Clear();
        _startHook = null;
        _stopHook = null;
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

/// <summary>Produces one completed Schedule output from the current invocation input.</summary>
/// <typeparam name="TInput">The per-invocation input type.</typeparam>
/// <typeparam name="TOutput">The completed output type.</typeparam>
/// <param name="input">The same input passed to every step in this invocation.</param>
public delegate TOutput ScheduleOutput<TInput, TOutput>(in TInput input);

/// <summary>Represents one declared node and composes its local ordering metadata.</summary>
public sealed class ScheduleNode
{
    internal ScheduleNode(ScheduleDefinition schedule, string id, int nodeOrdinal)
    {
        Schedule = schedule;
        Id = id;
        NodeOrdinal = nodeOrdinal;
    }

    /// <summary>Gets the node ID exactly as declared.</summary>
    public string Id { get; }

    /// <summary>Orders this node before <paramref name="other"/>.</summary>
    /// <returns>This node, for local fluent composition.</returns>
    public ScheduleNode Before(ScheduleNode other)
    {
        if (other is null)
        {
            throw new ArgumentNullException(nameof(other));
        }

        Schedule.Root.EnsureMutable();
        Schedule.AddEdge(this, other);
        return this;
    }

    /// <summary>Orders this node after <paramref name="other"/>.</summary>
    /// <returns>This node, for local fluent composition.</returns>
    public ScheduleNode After(ScheduleNode other)
    {
        if (other is null)
        {
            throw new ArgumentNullException(nameof(other));
        }

        Schedule.Root.EnsureMutable();
        Schedule.AddEdge(other, this);
        return this;
    }

    /// <summary>Associates this node with lifecycle Module metadata.</summary>
    /// <returns>This node, for local fluent composition.</returns>
    public ScheduleNode In(ModuleBuilder module)
    {
        if (module is null)
        {
            throw new ArgumentNullException(nameof(module));
        }

        Schedule.Root.EnsureMutable();
        Schedule.AddAssociation(this, module);
        return this;
    }

    internal ScheduleDefinition Schedule { get; }

    internal int NodeOrdinal { get; }

    internal bool SameToken(ScheduleNode other) =>
        ReferenceEquals(Schedule, other.Schedule) && NodeOrdinal == other.NodeOrdinal;
}

/// <summary>Declares a typed Schedule DAG and its unique completion factory.</summary>
/// <typeparam name="TInput">The per-invocation input type.</typeparam>
/// <typeparam name="TOutput">The completed output type.</typeparam>
public sealed class ScheduleBuilder<TInput, TOutput>
{
    private readonly ScheduleDefinition<TInput, TOutput> _definition;
    private ScheduleNode? _inputApplied;
    private ScheduleNode? _simulationCompleted;
    private ScheduleNode? _lastIngest;
    private ScheduleNode? _lastSimulation;
    private ScheduleNode? _lastObservation;

    internal ScheduleBuilder(ScheduleDefinition<TInput, TOutput> definition)
    {
        _definition = definition;
    }

    internal ScheduleDefinition<TInput, TOutput> Definition => _definition;

    /// <summary>Configures how a project-code exception affects later execution.</summary>
    /// <param name="policy">The failure boundary for this Schedule.</param>
    /// <returns>This Schedule builder.</returns>
    /// <remarks>
    /// The default is <see cref="ScheduleFailurePolicy.StopSchedule"/>. Retryable execution
    /// never rolls back project state; select it only when every attempt rebuilds or replaces
    /// its own mutable draft before doing work.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="policy"/> is unknown.</exception>
    /// <exception cref="InvalidOperationException">
    /// A conflicting policy was already selected, or the builder is frozen.
    /// </exception>
    public ScheduleBuilder<TInput, TOutput> UseFailurePolicy(
        ScheduleFailurePolicy policy)
    {
        _definition.Root.EnsureMutable();
        if (policy != ScheduleFailurePolicy.StopSchedule &&
            policy != ScheduleFailurePolicy.Retryable &&
            policy != ScheduleFailurePolicy.StopRuntime)
        {
            throw new ArgumentOutOfRangeException(nameof(policy));
        }

        if (_definition.HasExplicitFailurePolicy)
        {
            if (_definition.FailurePolicy != policy)
            {
                throw new InvalidOperationException(
                    "The Schedule failure policy is already configured.");
            }

            return this;
        }

        _definition.FailurePolicy = policy;
        _definition.HasExplicitFailurePolicy = true;
        return this;
    }

    /// <summary>Registers a synchronous Schedule node.</summary>
    /// <param name="id">The non-empty node ID, unique within this Schedule.</param>
    /// <param name="step">The synchronous node delegate. Build never invokes it.</param>
    /// <returns>An opaque token for edges and Module metadata.</returns>
    public ScheduleNode Step(string id, ScheduleStep<TInput> step)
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
    public ScheduleNode Anchor(string id)
    {
        _definition.Root.EnsureMutable();
        BuilderArgument.ValidateId(id, nameof(id));
        return _definition.AddNode(id, step: null);
    }

    /// <summary>Registers the factory that runs after every compiled node succeeds.</summary>
    /// <param name="outputFactory">The synchronous output factory. Build never invokes it.</param>
    /// <returns>This Schedule builder.</returns>
    /// <remarks>
    /// For a Unit-output Schedule, one explicit factory replaces the implicit Unit factory.
    /// Build reports multiple explicit factories as a composition error.
    /// </remarks>
    public ScheduleBuilder<TInput, TOutput> CompleteWith(
        ScheduleOutput<TInput, TOutput> outputFactory)
    {
        _definition.Root.EnsureMutable();
        if (outputFactory is null)
        {
            throw new ArgumentNullException(nameof(outputFactory));
        }

        _definition.CompletionFactories.Add(outputFactory);
        return this;
    }

    /// <summary>Registers an input-independent factory run after every compiled node succeeds.</summary>
    /// <param name="outputFactory">The synchronous output factory. Build never invokes it.</param>
    /// <returns>This Schedule builder.</returns>
    /// <remarks>
    /// The adapter is allocated once during composition. It does not allocate per invocation.
    /// For a Unit-output Schedule, one explicit factory replaces the implicit Unit factory.
    /// Build reports multiple explicit factories as a composition error.
    /// </remarks>
    public ScheduleBuilder<TInput, TOutput> CompleteWith(Func<TOutput> outputFactory)
    {
        _definition.Root.EnsureMutable();
        if (outputFactory is null)
        {
            throw new ArgumentNullException(nameof(outputFactory));
        }

        ScheduleOutput<TInput, TOutput> adapter =
            (in TInput _) => outputFactory();
        _definition.CompletionFactories.Add(adapter);
        return this;
    }

    /// <summary>Registers a step in the canonical input-ingest region.</summary>
    public ScheduleNode Ingest(string id, ScheduleStep<TInput> step) =>
        AddStandardNode(StandardLogicRegion.Ingest, id, step);

    /// <summary>Registers a step in the canonical simulation region.</summary>
    public ScheduleNode Simulate(string id, ScheduleStep<TInput> step) =>
        AddStandardNode(StandardLogicRegion.Simulate, id, step);

    /// <summary>Registers a step in the canonical observation region.</summary>
    public ScheduleNode Observe(string id, ScheduleStep<TInput> step) =>
        AddStandardNode(StandardLogicRegion.Observe, id, step);

    private ScheduleNode AddStandardNode(
        StandardLogicRegion region,
        string id,
        ScheduleStep<TInput> step)
    {
        _definition.Root.EnsureMutable();
        BuilderArgument.ValidateId(id, nameof(id));
        if (step is null)
        {
            throw new ArgumentNullException(nameof(step));
        }

        EnsureStandardLayout();
        ScheduleNode node = _definition.AddNode(id, step);
        switch (region)
        {
            case StandardLogicRegion.Ingest:
                if (_lastIngest is not null)
                {
                    node.After(_lastIngest);
                }

                node.Before(_inputApplied!);
                _lastIngest = node;
                break;
            case StandardLogicRegion.Simulate:
                if (_lastSimulation is not null)
                {
                    node.After(_lastSimulation);
                }

                node.After(_inputApplied!).Before(_simulationCompleted!);
                _lastSimulation = node;
                break;
            case StandardLogicRegion.Observe:
                if (_lastObservation is not null)
                {
                    node.After(_lastObservation);
                }

                node.After(_simulationCompleted!);
                _lastObservation = node;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(region));
        }

        return node;
    }

    private void EnsureStandardLayout()
    {
        _definition.Root.EnsureMutable();
        if (_inputApplied is not null)
        {
            return;
        }

        _inputApplied = _definition.AddNode(StandardLayoutIds.InputApplied, step: null);
        _simulationCompleted = _definition.AddNode(
            StandardLayoutIds.SimulationCompleted,
            step: null);
        _definition.AddEdge(_inputApplied, _simulationCompleted);
    }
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

    internal void Freeze(BuildToken buildToken)
    {
        IsFrozen = true;
        for (int index = 0; index < Schedules.Count; index++)
        {
            Schedules[index].BuildToken = buildToken;
        }
    }

    internal void ReleaseBuildReferences()
    {
        for (int index = 0; index < Modules.Count; index++)
        {
            Modules[index].ReleaseBuildReferences();
        }

        for (int index = 0; index < Schedules.Count; index++)
        {
            Schedules[index].ReleaseBuildReferences();
        }

        Modules.Clear();
        Schedules.Clear();
        ModuleTokenDeclarations.Clear();
        OwnershipDeclarations.Clear();
        NodeProbe = null;
    }
}

internal sealed class BuildToken
{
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

    protected ScheduleDefinition(
        BuilderRoot root,
        string id,
        int registrationOrdinal,
        Delegate? defaultOutputFactory)
    {
        Root = root;
        Id = id;
        RegistrationOrdinal = registrationOrdinal;
        DefaultOutputFactory = defaultOutputFactory;
        _nodes = new List<NodeDeclaration>();
        _edges = new List<NodeEdgeDeclaration>();
        _associations = new List<NodeModuleAssociation>();
        CompletionFactories = new List<Delegate>();
        FailurePolicy = ScheduleFailurePolicy.StopSchedule;
    }

    internal BuilderRoot Root { get; }

    internal string Id { get; }

    internal int RegistrationOrdinal { get; }

    internal IReadOnlyList<NodeDeclaration> Nodes => _nodes;

    internal IReadOnlyList<NodeEdgeDeclaration> Edges => _edges;

    internal IReadOnlyList<NodeModuleAssociation> Associations => _associations;

    internal List<Delegate> CompletionFactories { get; }

    internal Delegate? DefaultOutputFactory { get; private set; }

    internal Delegate OutputFactory =>
        CompletionFactories.Count == 0
            ? DefaultOutputFactory!
            : CompletionFactories[0];

    internal ScheduleFailurePolicy FailurePolicy { get; set; }

    internal bool HasExplicitFailurePolicy { get; set; }

    internal BuildToken? BuildToken { get; set; }

    internal abstract Type InputType { get; }

    internal abstract Type OutputType { get; }

    internal ScheduleNode AddNode(string id, Delegate? step)
    {
        var node = new NodeDeclaration(this, id, _nodes.Count, step);
        _nodes.Add(node);
        return new ScheduleNode(this, id, node.RegistrationOrdinal);
    }

    internal void AddEdge(ScheduleNode before, ScheduleNode after)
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

    internal void AddAssociation(ScheduleNode node, ModuleBuilder module)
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

    internal void ReleaseBuildReferences()
    {
        _nodes.Clear();
        _edges.Clear();
        _associations.Clear();
        CompletionFactories.Clear();
        DefaultOutputFactory = null;
    }
}

internal sealed class ScheduleDefinition<TInput, TOutput> : ScheduleDefinition
{
    internal ScheduleDefinition(
        BuilderRoot root,
        string id,
        int registrationOrdinal,
        Delegate? defaultOutputFactory)
        : base(root, id, registrationOrdinal, defaultOutputFactory)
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
    internal NodeEdgeDeclaration(ScheduleNode before, ScheduleNode after, int ordinal)
    {
        Before = before;
        After = after;
        Ordinal = ordinal;
    }

    internal ScheduleNode Before { get; }

    internal ScheduleNode After { get; }

    internal int Ordinal { get; }
}

internal readonly struct NodeModuleAssociation
{
    internal NodeModuleAssociation(ScheduleNode node, ModuleBuilder module, int ordinal)
    {
        Node = node;
        Module = module;
        Ordinal = ordinal;
    }

    internal ScheduleNode Node { get; }

    internal ModuleBuilder Module { get; }

    internal int Ordinal { get; }
}

internal readonly struct ModuleTokenDeclaration
{
    private ModuleTokenDeclaration(
        ModuleBuilder? owner,
        ModuleBuilder module,
        ScheduleDefinition? schedule,
        ScheduleNode? node)
    {
        Owner = owner;
        Module = module;
        Schedule = schedule;
        Node = node;
    }

    internal ModuleBuilder? Owner { get; }

    internal ModuleBuilder Module { get; }

    internal ScheduleDefinition? Schedule { get; }

    internal ScheduleNode? Node { get; }

    internal bool IsDependency => Owner is not null;

    internal static ModuleTokenDeclaration ForDependency(
        ModuleBuilder owner,
        ModuleBuilder dependency) =>
        new ModuleTokenDeclaration(owner, dependency, schedule: null, node: null);

    internal static ModuleTokenDeclaration ForAssociation(
        ScheduleDefinition schedule,
        ScheduleNode node,
        ModuleBuilder module) =>
        new ModuleTokenDeclaration(owner: null, module, schedule, node);
}

internal static class ScheduleDefaults<TInput>
{
    internal static readonly ScheduleOutput<TInput, Unit> UnitOutput = CreateUnit;

    private static Unit CreateUnit(in TInput input) => Unit.Value;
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
