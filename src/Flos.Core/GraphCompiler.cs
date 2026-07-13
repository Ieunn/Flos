using System;
using System.Collections.Generic;

namespace Flos
{

internal readonly struct GraphEdge
{
    internal GraphEdge(int before, int after)
    {
        Before = before;
        After = after;
    }

    internal int Before { get; }

    internal int After { get; }
}

internal sealed class GraphCompilation
{
    internal GraphCompilation(
        GraphEdge[] edges,
        int[] topologicalOrder,
        IReadOnlyList<int[]> cyclePaths)
    {
        Edges = edges;
        TopologicalOrder = topologicalOrder;
        CyclePaths = cyclePaths;
    }

    internal GraphEdge[] Edges { get; }

    internal int[] TopologicalOrder { get; }

    internal IReadOnlyList<int[]> CyclePaths { get; }

    internal bool IsAcyclic => CyclePaths.Count == 0;
}

internal static class GraphCompiler
{
    internal static GraphCompilation Compile(int nodeCount, IReadOnlyList<GraphEdge> declaredEdges)
    {
        GraphEdge[] edges = CanonicalizeEdges(nodeCount, declaredEdges);
        var outgoing = new List<int>[nodeCount];
        var incoming = new List<int>[nodeCount];
        var indegree = new int[nodeCount];

        for (int index = 0; index < nodeCount; index++)
        {
            outgoing[index] = new List<int>();
            incoming[index] = new List<int>();
        }

        for (int index = 0; index < edges.Length; index++)
        {
            GraphEdge edge = edges[index];
            outgoing[edge.Before].Add(edge.After);
            incoming[edge.After].Add(edge.Before);
            indegree[edge.After]++;
        }

        int[] order = StableTopologicalOrder(outgoing, indegree);
        if (order.Length == nodeCount)
        {
            return new GraphCompilation(edges, order, Array.Empty<int[]>());
        }

        var declaredOutgoing = new List<int>[nodeCount];
        for (int index = 0; index < nodeCount; index++)
        {
            declaredOutgoing[index] = new List<int>();
        }

        for (int index = 0; index < declaredEdges.Count; index++)
        {
            GraphEdge edge = declaredEdges[index];
            declaredOutgoing[edge.Before].Add(edge.After);
        }

        IReadOnlyList<int[]> cycles = FindCyclePaths(
            outgoing,
            incoming,
            declaredOutgoing,
            edges);
        return new GraphCompilation(edges, order, cycles);
    }

    internal static GraphEdge[] CanonicalizeEdges(
        int nodeCount,
        IReadOnlyList<GraphEdge> declaredEdges)
    {
        if (declaredEdges.Count == 0)
        {
            return Array.Empty<GraphEdge>();
        }

        // The endpoints are dense registration indices. Two counting passes keep
        // canonicalization linear instead of adding a comparison sort to Build.
        var byAfter = new GraphEdge[declaredEdges.Count];
        var sorted = new GraphEdge[declaredEdges.Count];
        var counts = new int[nodeCount];

        for (int index = 0; index < declaredEdges.Count; index++)
        {
            counts[declaredEdges[index].After]++;
        }

        ConvertCountsToOffsets(counts);
        for (int index = 0; index < declaredEdges.Count; index++)
        {
            GraphEdge edge = declaredEdges[index];
            byAfter[counts[edge.After]++] = edge;
        }

        Array.Clear(counts, 0, counts.Length);
        for (int index = 0; index < byAfter.Length; index++)
        {
            counts[byAfter[index].Before]++;
        }

        ConvertCountsToOffsets(counts);
        for (int index = 0; index < byAfter.Length; index++)
        {
            GraphEdge edge = byAfter[index];
            sorted[counts[edge.Before]++] = edge;
        }

        int uniqueCount = 0;
        for (int index = 0; index < sorted.Length; index++)
        {
            GraphEdge edge = sorted[index];
            if (uniqueCount != 0)
            {
                GraphEdge previous = sorted[uniqueCount - 1];
                if (previous.Before == edge.Before && previous.After == edge.After)
                {
                    continue;
                }
            }

            sorted[uniqueCount++] = edge;
        }

        if (uniqueCount == sorted.Length)
        {
            return sorted;
        }

        var unique = new GraphEdge[uniqueCount];
        Array.Copy(sorted, unique, uniqueCount);
        return unique;
    }

    private static void ConvertCountsToOffsets(int[] counts)
    {
        int offset = 0;
        for (int index = 0; index < counts.Length; index++)
        {
            int count = counts[index];
            counts[index] = offset;
            offset += count;
        }
    }

    private static int[] StableTopologicalOrder(List<int>[] outgoing, int[] indegree)
    {
        var ready = new DenseOrdinalSet(indegree.Length);

        // A dense hierarchical bit set returns the smallest registration ordinal
        // at every Kahn step. Its depth is bounded by the fixed-width Int32 index
        // space, so insert/remove-min are constant-time word operations.
        for (int node = 0; node < indegree.Length; node++)
        {
            if (indegree[node] == 0)
            {
                ready.Add(node);
            }
        }

        var order = new int[indegree.Length];
        int count = 0;
        while (ready.Count != 0)
        {
            int node = ready.RemoveMinimum();
            order[count++] = node;

            List<int> targets = outgoing[node];
            for (int index = 0; index < targets.Count; index++)
            {
                int target = targets[index];
                indegree[target]--;
                if (indegree[target] == 0)
                {
                    ready.Add(target);
                }
            }
        }

        if (count == order.Length)
        {
            return order;
        }

        var partial = new int[count];
        Array.Copy(order, partial, count);
        return partial;
    }

    private sealed class DenseOrdinalSet
    {
        private readonly ulong[][] _levels;

        internal DenseOrdinalSet(int capacity)
        {
            var levels = new List<ulong[]>();
            int wordCount = WordCount(capacity);
            while (wordCount != 0)
            {
                levels.Add(new ulong[wordCount]);
                if (wordCount == 1)
                {
                    break;
                }

                wordCount = WordCount(wordCount);
            }

            _levels = levels.ToArray();
        }

        private static int WordCount(int bitCount) =>
            (bitCount >> 6) + ((bitCount & 63) == 0 ? 0 : 1);

        internal int Count { get; private set; }

        internal void Add(int value)
        {
            int bitIndex = value;
            for (int level = 0; level < _levels.Length; level++)
            {
                int wordIndex = bitIndex >> 6;
                ulong mask = 1UL << (bitIndex & 63);
                ulong word = _levels[level][wordIndex];
                _levels[level][wordIndex] = word | mask;
                if (word != 0)
                {
                    break;
                }

                bitIndex = wordIndex;
            }

            Count++;
        }

        internal int RemoveMinimum()
        {
            int bitIndex = 0;
            for (int level = _levels.Length - 1; level >= 0; level--)
            {
                ulong word = _levels[level][bitIndex];
                bitIndex = (bitIndex << 6) + TrailingZeroCount(word);
            }

            Remove(bitIndex);
            return bitIndex;
        }

        private void Remove(int value)
        {
            int bitIndex = value;
            for (int level = 0; level < _levels.Length; level++)
            {
                int wordIndex = bitIndex >> 6;
                ulong mask = 1UL << (bitIndex & 63);
                ulong remaining = _levels[level][wordIndex] & ~mask;
                _levels[level][wordIndex] = remaining;
                if (remaining != 0)
                {
                    break;
                }

                bitIndex = wordIndex;
            }

            Count--;
        }

        private static int TrailingZeroCount(ulong value)
        {
            int count = 0;
            while ((value & 1UL) == 0)
            {
                value >>= 1;
                count++;
            }

            return count;
        }
    }

    private static IReadOnlyList<int[]> FindCyclePaths(
        List<int>[] outgoing,
        List<int>[] incoming,
        List<int>[] declaredOutgoing,
        GraphEdge[] edges)
    {
        int nodeCount = outgoing.Length;
        int[] finishOrder = CreateFinishOrder(outgoing);
        var componentByNode = new int[nodeCount];
        Array.Fill(componentByNode, -1);
        var componentMembers = new List<int[]>();
        var componentMinimums = new List<int>();
        var stack = new int[nodeCount];

        for (int finishIndex = finishOrder.Length - 1; finishIndex >= 0; finishIndex--)
        {
            int start = finishOrder[finishIndex];
            if (componentByNode[start] >= 0)
            {
                continue;
            }

            int component = componentMembers.Count;
            var members = new List<int>();
            int stackCount = 0;
            stack[stackCount++] = start;
            componentByNode[start] = component;
            int minimum = start;

            while (stackCount != 0)
            {
                int node = stack[--stackCount];
                members.Add(node);
                if (node < minimum)
                {
                    minimum = node;
                }

                List<int> sources = incoming[node];
                for (int index = sources.Count - 1; index >= 0; index--)
                {
                    int source = sources[index];
                    if (componentByNode[source] < 0)
                    {
                        componentByNode[source] = component;
                        stack[stackCount++] = source;
                    }
                }
            }

            componentMembers.Add(members.ToArray());
            componentMinimums.Add(minimum);
        }

        var cyclic = new bool[componentMembers.Count];
        for (int component = 0; component < componentMembers.Count; component++)
        {
            if (componentMembers[component].Length > 1)
            {
                cyclic[component] = true;
            }
        }

        for (int index = 0; index < edges.Length; index++)
        {
            GraphEdge edge = edges[index];
            if (edge.Before == edge.After)
            {
                cyclic[componentByNode[edge.Before]] = true;
            }
        }

        var paths = new List<int[]>();
        var parent = new int[nodeCount];
        Array.Fill(parent, -2);
        var pathQueue = new int[nodeCount];
        // Scanning registration indices orders disjoint cyclic components by
        // their smallest registered member without sorting the components.
        for (int node = 0; node < nodeCount; node++)
        {
            int component = componentByNode[node];
            if (!cyclic[component] || componentMinimums[component] != node)
            {
                continue;
            }

            paths.Add(CreateCyclePath(
                node,
                component,
                componentByNode,
                declaredOutgoing,
                parent,
                pathQueue));
        }

        return paths;
    }

    private static int[] CreateFinishOrder(List<int>[] outgoing)
    {
        int nodeCount = outgoing.Length;
        var visited = new bool[nodeCount];
        var stackNodes = new int[nodeCount];
        var stackNextEdge = new int[nodeCount];
        var finishOrder = new int[nodeCount];
        int finishCount = 0;

        for (int start = 0; start < nodeCount; start++)
        {
            if (visited[start])
            {
                continue;
            }

            int top = 0;
            stackNodes[0] = start;
            stackNextEdge[0] = 0;
            visited[start] = true;

            while (top >= 0)
            {
                int node = stackNodes[top];
                int nextEdge = stackNextEdge[top];
                if (nextEdge < outgoing[node].Count)
                {
                    int target = outgoing[node][nextEdge];
                    stackNextEdge[top] = nextEdge + 1;
                    if (!visited[target])
                    {
                        top++;
                        stackNodes[top] = target;
                        stackNextEdge[top] = 0;
                        visited[target] = true;
                    }

                    continue;
                }

                finishOrder[finishCount++] = node;
                top--;
            }
        }

        return finishOrder;
    }

    private static int[] CreateCyclePath(
        int start,
        int component,
        int[] componentByNode,
        List<int>[] outgoing,
        int[] parent,
        int[] queue)
    {
        List<int> startTargets = outgoing[start];
        int first = -1;
        for (int index = 0; index < startTargets.Count; index++)
        {
            int target = startTargets[index];
            if (componentByNode[target] == component)
            {
                if (target == start)
                {
                    return new[] { start, start };
                }

                first = target;
                break;
            }
        }

        int head = 0;
        int tail = 0;
        parent[first] = -1;
        queue[tail++] = first;
        int predecessor = -1;

        while (head < tail && predecessor < 0)
        {
            int node = queue[head++];
            List<int> targets = outgoing[node];
            for (int index = 0; index < targets.Count; index++)
            {
                int target = targets[index];
                if (componentByNode[target] != component)
                {
                    continue;
                }

                if (target == start)
                {
                    predecessor = node;
                    break;
                }

                if (parent[target] == -2)
                {
                    parent[target] = node;
                    queue[tail++] = target;
                }
            }
        }

        var reversed = new List<int>();
        for (int node = predecessor; node >= 0; node = parent[node])
        {
            reversed.Add(node);
        }

        var path = new int[reversed.Count + 2];
        path[0] = start;
        for (int index = 0; index < reversed.Count; index++)
        {
            path[index + 1] = reversed[reversed.Count - index - 1];
        }

        path[path.Length - 1] = start;

        // Each SCC is visited at most once. Resetting only the nodes placed in
        // this component's queue keeps all cycle-witness scratch work O(V+E).
        for (int index = 0; index < tail; index++)
        {
            parent[queue[index]] = -2;
        }

        return path;
    }
}
}
