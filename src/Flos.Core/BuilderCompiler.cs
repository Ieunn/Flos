using System;
using System.Collections.Generic;

namespace Flos
{

internal static class BuilderCompiler
{
    internal static GameRuntime Build(BuilderRoot root)
    {
        var errors = new BuildErrorCollector();
        ValidateRootIds(root, errors);
        ValidateModuleTokens(root, errors);
        ValidatePrebuiltOwnership(root, errors);

        ModuleCompilation modules = CompileModules(root, errors);
        var schedules = new ScheduleCompilation[root.Schedules.Count];
        for (int index = 0; index < schedules.Length; index++)
        {
            schedules[index] = CompileSchedule(root, root.Schedules[index], errors);
        }

        if (errors.Count != 0)
        {
            throw new BuildException(errors.ToArray());
        }

        ModulePlan[] modulePlans = CreateModulePlans(root, modules);
        CompiledModule[] compiledModules = CreateCompiledModules(root, modules);
        var schedulePlans = new SchedulePlan[schedules.Length];
        var compiledSchedules = new CompiledSchedule[schedules.Length];
        for (int index = 0; index < schedules.Length; index++)
        {
            CreateScheduleResults(
                root.Schedules[index],
                schedules[index],
                modules.PlanIndexByRegistration,
                out schedulePlans[index],
                out compiledSchedules[index]);
        }

        var plan = new RuntimePlan(modulePlans, schedulePlans);
        var buildToken = new BuildToken();
        var runtime = new GameRuntime(
            plan,
            new CompiledRuntime(
                compiledModules,
                compiledSchedules,
                root.ExecutionThreadPolicy,
                root.IsNodeTrackingEnabled,
                root.NodeProbe,
                buildToken));

        // Freeze before invoking borrowed probe code so a callback closed over this builder
        // cannot mutate the already compiled Plan. Callback failure is isolated by Runtime.
        root.Freeze(buildToken);
        try
        {
            runtime.AttachNodeProbe();
            return runtime;
        }
        finally
        {
            // Builders remain valid identity tokens but no longer retain compiled delegates,
            // resources, probes, or the rest of the composition tree.
            root.ReleaseBuildReferences();
        }
    }

    private static void ValidateRootIds(BuilderRoot root, BuildErrorCollector errors)
    {
        var moduleIds = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int index = 0; index < root.Modules.Count; index++)
        {
            string id = root.Modules[index].Id;
            if (!moduleIds.TryAdd(id, index))
            {
                errors.Add(
                    BuildErrorCategory.DuplicateModuleId,
                    BuildErrorCodes.DuplicateModuleId,
                    new[] { id });
            }
        }

        var scheduleIds = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int index = 0; index < root.Schedules.Count; index++)
        {
            ScheduleDefinition schedule = root.Schedules[index];
            if (!scheduleIds.TryAdd(schedule.Id, index))
            {
                errors.Add(
                    BuildErrorCategory.DuplicateScheduleId,
                    BuildErrorCodes.DuplicateScheduleId,
                    new[] { schedule.Id });
            }

            var nodeIds = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int nodeIndex = 0; nodeIndex < schedule.Nodes.Count; nodeIndex++)
            {
                string nodeId = schedule.Nodes[nodeIndex].Id;
                if (!nodeIds.TryAdd(nodeId, nodeIndex))
                {
                    errors.Add(
                        BuildErrorCategory.DuplicateNodeId,
                        BuildErrorCodes.DuplicateNodeId,
                        new[] { schedule.Id, nodeId });
                }
            }
        }
    }

    private static void ValidatePrebuiltOwnership(
        BuilderRoot root,
        BuildErrorCollector errors)
    {
        var firstOwnerByReference = new Dictionary<object, ModuleBuilder>(
            ReferenceIdentityComparer.Instance);
        for (int index = 0; index < root.OwnershipDeclarations.Count; index++)
        {
            OwnedResourceDeclaration declaration = root.OwnershipDeclarations[index];
            if (firstOwnerByReference.TryGetValue(
                    declaration.Resource,
                    out ModuleBuilder? firstOwner))
            {
                errors.Add(
                    BuildErrorCategory.DuplicateOwnership,
                    BuildErrorCodes.DuplicateOwnership,
                    new[] { firstOwner.Id, declaration.Owner.Id });
            }
            else
            {
                firstOwnerByReference.Add(declaration.Resource, declaration.Owner);
            }
        }
    }

    private static ModuleCompilation CompileModules(
        BuilderRoot root,
        BuildErrorCollector errors)
    {
        var declaredEdges = new List<GraphEdge>();
        var declaredDependencies = new List<GraphEdge>();
        for (int moduleIndex = 0; moduleIndex < root.Modules.Count; moduleIndex++)
        {
            ModuleBuilder module = root.Modules[moduleIndex];
            for (int dependencyIndex = 0;
                 dependencyIndex < module.Dependencies.Count;
                 dependencyIndex++)
            {
                ModuleBuilder dependency = module.Dependencies[dependencyIndex];
                if (!ReferenceEquals(dependency.Root, root))
                {
                    continue;
                }

                declaredEdges.Add(
                    new GraphEdge(dependency.RegistrationOrdinal, module.RegistrationOrdinal));
                declaredDependencies.Add(
                    new GraphEdge(module.RegistrationOrdinal, dependency.RegistrationOrdinal));
            }
        }

        GraphCompilation graph = GraphCompiler.Compile(root.Modules.Count, declaredEdges);
        // Startup topology points dependency -> dependent. Cycle witnesses follow the
        // public DependsOn declarations instead, so an error path reads owner -> dependency.
        GraphCompilation dependencyGraph = GraphCompiler.Compile(
            root.Modules.Count,
            declaredDependencies);
        for (int cycleIndex = 0; cycleIndex < dependencyGraph.CyclePaths.Count; cycleIndex++)
        {
            int[] ordinalPath = dependencyGraph.CyclePaths[cycleIndex];
            string[] path = MapModulePath(root, ordinalPath);
            var related = new string[path.Length - 1];
            Array.Copy(path, related, related.Length);
            errors.Add(
                BuildErrorCategory.ModuleCycle,
                BuildErrorCodes.ModuleCycle,
                related,
                path);
        }

        var planIndexByRegistration = new int[root.Modules.Count];
        Array.Fill(planIndexByRegistration, -1);
        if (graph.IsAcyclic)
        {
            for (int planIndex = 0; planIndex < graph.TopologicalOrder.Length; planIndex++)
            {
                planIndexByRegistration[graph.TopologicalOrder[planIndex]] = planIndex;
            }
        }

        return new ModuleCompilation(graph, planIndexByRegistration);
    }

    private static ScheduleCompilation CompileSchedule(
        BuilderRoot root,
        ScheduleDefinition schedule,
        BuildErrorCollector errors)
    {
        var graphEdges = new List<GraphEdge>();
        var moduleByNode = new ModuleBuilder?[schedule.Nodes.Count];
        int edgeIndex = 0;
        int associationIndex = 0;
        while (edgeIndex < schedule.Edges.Count ||
               associationIndex < schedule.Associations.Count)
        {
            bool takeEdge = associationIndex == schedule.Associations.Count ||
                (edgeIndex < schedule.Edges.Count &&
                 schedule.Edges[edgeIndex].Ordinal <
                 schedule.Associations[associationIndex].Ordinal);
            if (takeEdge)
            {
                NodeEdgeDeclaration edge = schedule.Edges[edgeIndex++];
                int before = ValidateNodeToken(root, schedule, edge.Before, errors);
                int after = ValidateNodeToken(root, schedule, edge.After, errors);
                if (before >= 0 && after >= 0)
                {
                    graphEdges.Add(new GraphEdge(before, after));
                }

                continue;
            }

            NodeModuleAssociation association = schedule.Associations[associationIndex];
            associationIndex++;
            int nodeIndex = ValidateNodeToken(root, schedule, association.Node, errors);
            if (nodeIndex < 0)
            {
                continue;
            }

            NodeDeclaration node = schedule.Nodes[nodeIndex];
            if (!ReferenceEquals(association.Module.Root, root))
            {
                continue;
            }

            ModuleBuilder? existing = moduleByNode[nodeIndex];
            if (existing is null)
            {
                moduleByNode[nodeIndex] = association.Module;
            }
            else if (!ReferenceEquals(existing, association.Module))
            {
                errors.Add(
                    BuildErrorCategory.ConflictingNodeModuleAssociation,
                    BuildErrorCodes.ConflictingNodeModuleAssociation,
                    new[] { schedule.Id, node.Id, existing.Id, association.Module.Id });
            }
        }

        GraphCompilation graph = GraphCompiler.Compile(schedule.Nodes.Count, graphEdges);
        for (int cycleIndex = 0; cycleIndex < graph.CyclePaths.Count; cycleIndex++)
        {
            int[] ordinalPath = graph.CyclePaths[cycleIndex];
            string[] path = MapNodePath(schedule, ordinalPath);
            var related = new string[path.Length];
            related[0] = schedule.Id;
            Array.Copy(path, 0, related, 1, path.Length - 1);
            errors.Add(
                BuildErrorCategory.ScheduleCycle,
                BuildErrorCodes.ScheduleCycle,
                related,
                path);
        }

        if (schedule.CompletionFactories.Count == 0 &&
            schedule.DefaultOutputFactory is null)
        {
            errors.Add(
                BuildErrorCategory.MissingCompletion,
                BuildErrorCodes.MissingCompletion,
                new[] { schedule.Id });
        }
        else if (schedule.CompletionFactories.Count > 1)
        {
            errors.Add(
                BuildErrorCategory.DuplicateCompletion,
                BuildErrorCodes.DuplicateCompletion,
                new[] { schedule.Id });
        }

        return new ScheduleCompilation(graph, moduleByNode);
    }

    private static int ValidateNodeToken(
        BuilderRoot root,
        ScheduleDefinition target,
        ScheduleNode token,
        BuildErrorCollector errors)
    {
        ScheduleDefinition referenced = token.Schedule;
        if (token.NodeOrdinal < 0 ||
            token.NodeOrdinal >= referenced.Nodes.Count)
        {
            errors.Add(
                BuildErrorCategory.InvalidNodeToken,
                BuildErrorCodes.InvalidNodeToken,
                new[] { target.Id });
            return -1;
        }

        NodeDeclaration referencedNode = referenced.Nodes[token.NodeOrdinal];
        if (!ReferenceEquals(referenced.Root, root))
        {
            errors.Add(
                BuildErrorCategory.InvalidNodeToken,
                BuildErrorCodes.InvalidNodeToken,
                new[] { target.Id, referenced.Id, referencedNode.Id });
            return -1;
        }

        if (!ReferenceEquals(referenced, target))
        {
            errors.Add(
                BuildErrorCategory.CrossScheduleNodeToken,
                BuildErrorCodes.CrossScheduleNodeToken,
                new[] { target.Id, referenced.Id, referencedNode.Id });
            return -1;
        }

        return token.NodeOrdinal;
    }

    private static void ValidateModuleTokens(
        BuilderRoot root,
        BuildErrorCollector errors)
    {
        for (int index = 0; index < root.ModuleTokenDeclarations.Count; index++)
        {
            ModuleTokenDeclaration declaration = root.ModuleTokenDeclarations[index];
            if (ReferenceEquals(declaration.Module.Root, root))
            {
                continue;
            }

            if (declaration.IsDependency)
            {
                errors.Add(
                    BuildErrorCategory.InvalidModuleToken,
                    BuildErrorCodes.InvalidModuleToken,
                    new[] { declaration.Owner!.Id, declaration.Module.Id });
                continue;
            }

            ScheduleDefinition schedule = declaration.Schedule!;
            ScheduleNode? nodeToken = declaration.Node;
            if (nodeToken is null ||
                !ReferenceEquals(nodeToken.Schedule, schedule) ||
                nodeToken.NodeOrdinal < 0 ||
                nodeToken.NodeOrdinal >= schedule.Nodes.Count)
            {
                // The node-token category owns an unresolvable association. Without
                // a stable node ID, the approved module-token schema cannot be emitted.
                continue;
            }

            NodeDeclaration node = schedule.Nodes[nodeToken.NodeOrdinal];
            errors.Add(
                BuildErrorCategory.InvalidModuleToken,
                BuildErrorCodes.InvalidModuleToken,
                new[] { schedule.Id, node.Id, declaration.Module.Id });
        }
    }

    private static ModulePlan[] CreateModulePlans(
        BuilderRoot root,
        ModuleCompilation compilation)
    {
        int count = root.Modules.Count;
        var dependencyPairs = new List<GraphEdge>(compilation.Graph.Edges.Length);
        for (int edgeIndex = 0; edgeIndex < compilation.Graph.Edges.Length; edgeIndex++)
        {
            GraphEdge edge = compilation.Graph.Edges[edgeIndex];
            int dependencyPlanIndex = compilation.PlanIndexByRegistration[edge.Before];
            int ownerPlanIndex = compilation.PlanIndexByRegistration[edge.After];
            dependencyPairs.Add(new GraphEdge(ownerPlanIndex, dependencyPlanIndex));
        }

        GraphEdge[] canonicalDependencies = GraphCompiler.CanonicalizeEdges(count, dependencyPairs);
        var dependencyCounts = new int[count];
        for (int index = 0; index < canonicalDependencies.Length; index++)
        {
            dependencyCounts[canonicalDependencies[index].Before]++;
        }

        var dependencies = new int[count][];
        for (int index = 0; index < count; index++)
        {
            dependencies[index] = new int[dependencyCounts[index]];
        }

        Array.Clear(dependencyCounts, 0, dependencyCounts.Length);
        for (int index = 0; index < canonicalDependencies.Length; index++)
        {
            GraphEdge edge = canonicalDependencies[index];
            dependencies[edge.Before][dependencyCounts[edge.Before]++] = edge.After;
        }

        var plans = new ModulePlan[count];
        for (int planIndex = 0; planIndex < count; planIndex++)
        {
            int registrationIndex = compilation.Graph.TopologicalOrder[planIndex];
            plans[planIndex] = new ModulePlan(
                root.Modules[registrationIndex].Id,
                dependencies[planIndex]);
        }

        return plans;
    }

    private static CompiledModule[] CreateCompiledModules(
        BuilderRoot root,
        ModuleCompilation compilation)
    {
        var modules = new CompiledModule[root.Modules.Count];
        for (int planIndex = 0; planIndex < modules.Length; planIndex++)
        {
            int registrationIndex = compilation.Graph.TopologicalOrder[planIndex];
            ModuleBuilder declaration = root.Modules[registrationIndex];
            var resources = new OwnedResource[declaration.OwnedResources.Count];
            for (int resourceIndex = 0; resourceIndex < resources.Length; resourceIndex++)
            {
                OwnedResourceDeclaration resource = declaration.OwnedResources[resourceIndex];
                resources[resourceIndex] = new OwnedResource(
                    resource.Resource,
                    resource.IsAsync);
            }

            modules[planIndex] = new CompiledModule(
                declaration.StartHook,
                declaration.StopHook,
                resources);
        }

        return modules;
    }

    private static void CreateScheduleResults(
        ScheduleDefinition definition,
        ScheduleCompilation compilation,
        int[] modulePlanIndexByRegistration,
        out SchedulePlan plan,
        out CompiledSchedule compiled)
    {
        int nodeCount = definition.Nodes.Count;
        var planIndexByRegistration = new int[nodeCount];
        for (int planIndex = 0; planIndex < nodeCount; planIndex++)
        {
            planIndexByRegistration[compilation.Graph.TopologicalOrder[planIndex]] = planIndex;
        }

        var nodes = new NodePlan[nodeCount];
        var steps = new Delegate?[nodeCount];
        for (int planIndex = 0; planIndex < nodeCount; planIndex++)
        {
            int registrationIndex = compilation.Graph.TopologicalOrder[planIndex];
            NodeDeclaration node = definition.Nodes[registrationIndex];
            ModuleBuilder? module = compilation.ModuleByNode[registrationIndex];
            int? moduleIndex = module is null
                ? (int?)null
                : modulePlanIndexByRegistration[module.RegistrationOrdinal];
            nodes[planIndex] = new NodePlan(node.Id, moduleIndex);
            steps[planIndex] = node.Step;
        }

        var mappedEdges = new GraphEdge[compilation.Graph.Edges.Length];
        for (int edgeIndex = 0; edgeIndex < mappedEdges.Length; edgeIndex++)
        {
            GraphEdge edge = compilation.Graph.Edges[edgeIndex];
            mappedEdges[edgeIndex] = new GraphEdge(
                planIndexByRegistration[edge.Before],
                planIndexByRegistration[edge.After]);
        }

        GraphEdge[] canonicalMappedEdges = GraphCompiler.CanonicalizeEdges(nodeCount, mappedEdges);
        var planEdges = new ScheduleEdge[canonicalMappedEdges.Length];
        for (int edgeIndex = 0; edgeIndex < planEdges.Length; edgeIndex++)
        {
            GraphEdge edge = canonicalMappedEdges[edgeIndex];
            planEdges[edgeIndex] = new ScheduleEdge(edge.Before, edge.After);
        }

        plan = new SchedulePlan(
            new ScheduleId(definition.Id),
            definition.InputType,
            definition.OutputType,
            nodes,
            planEdges);
        compiled = new CompiledSchedule(
            definition.RegistrationOrdinal,
            steps,
            definition.OutputFactory);
    }

    private static string[] MapModulePath(BuilderRoot root, int[] ordinalPath)
    {
        var path = new string[ordinalPath.Length];
        for (int index = 0; index < path.Length; index++)
        {
            path[index] = root.Modules[ordinalPath[index]].Id;
        }

        return path;
    }

    private static string[] MapNodePath(ScheduleDefinition schedule, int[] ordinalPath)
    {
        var path = new string[ordinalPath.Length];
        for (int index = 0; index < path.Length; index++)
        {
            path[index] = schedule.Nodes[ordinalPath[index]].Id;
        }

        return path;
    }
}

internal sealed class ModuleCompilation
{
    internal ModuleCompilation(GraphCompilation graph, int[] planIndexByRegistration)
    {
        Graph = graph;
        PlanIndexByRegistration = planIndexByRegistration;
    }

    internal GraphCompilation Graph { get; }

    internal int[] PlanIndexByRegistration { get; }
}

internal sealed class ScheduleCompilation
{
    internal ScheduleCompilation(GraphCompilation graph, ModuleBuilder?[] moduleByNode)
    {
        Graph = graph;
        ModuleByNode = moduleByNode;
    }

    internal GraphCompilation Graph { get; }

    internal ModuleBuilder?[] ModuleByNode { get; }
}

internal enum BuildErrorCategory : byte
{
    DuplicateModuleId,
    DuplicateScheduleId,
    DuplicateNodeId,
    InvalidModuleToken,
    ModuleCycle,
    InvalidNodeToken,
    CrossScheduleNodeToken,
    ScheduleCycle,
    MissingCompletion,
    DuplicateCompletion,
    ConflictingNodeModuleAssociation,
    DuplicateOwnership,
    Count
}

internal sealed class BuildErrorCollector
{
    private readonly List<BuildError>[] _categories;

    internal BuildErrorCollector()
    {
        _categories = new List<BuildError>[(int)BuildErrorCategory.Count];
        for (int index = 0; index < _categories.Length; index++)
        {
            _categories[index] = new List<BuildError>();
        }
    }

    internal int Count { get; private set; }

    internal void Add(
        BuildErrorCategory category,
        string code,
        string[] relatedIds,
        string[]? cyclePath = null)
    {
        _categories[(int)category].Add(
            new BuildError(code, relatedIds, cyclePath ?? Array.Empty<string>()));
        Count++;
    }

    internal BuildError[] ToArray()
    {
        var errors = new BuildError[Count];
        int destination = 0;
        for (int category = 0; category < _categories.Length; category++)
        {
            List<BuildError> categoryErrors = _categories[category];
            categoryErrors.CopyTo(errors, destination);
            destination += categoryErrors.Count;
        }

        return errors;
    }
}
}
