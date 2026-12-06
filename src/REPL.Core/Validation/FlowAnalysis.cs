namespace REPL.Core;

/// <summary>One required element of a flow path, in head-to-tail order: a type or a method on it.</summary>
public sealed record FlowItem(string Node, TypeGraphVerb? Verb)
{
    public override string ToString() => Verb is null ? $"type {Node}" : $"method {Node}.{Verb.Signature}";
}

/// <summary>A shortest head-to-tail walk. <see cref="Nodes"/> are the types visited; <see cref="Items"/> everything it needs.</summary>
public sealed record FlowPath(string Head, string Tail, IReadOnlyList<string> Nodes, IReadOnlyList<FlowItem> Items);

/// <summary>A named flow: its declared heads and tails, the paths found between them, and unreachable pairs.</summary>
public sealed record Flow(string Name, IReadOnlyList<string> Heads, IReadOnlyList<string> Tails,
    IReadOnlyList<FlowPath> Paths, IReadOnlyList<(string Head, string Tail)> Unreachable);

/// <summary>
/// Computes flows over a graph. A head is a node (any of its verbs may start) or a verb; a tail is a node or a
/// verb invoked last. The walk follows verb returns/outs from node to node; breadth-first with sorted
/// neighbours, so the minimal path is deterministic.
/// </summary>
public static class FlowAnalysis
{
    private sealed record Endpoint(string Node, TypeGraphVerb? Verb)
    {
        public override string ToString() => Verb is null ? Node : $"{Node}.{Verb.Signature}";
    }

    public static IReadOnlyList<Flow> Analyze(TypeGraph graph)
    {
        var names = graph.Nodes.SelectMany(n => n.Annotations.Concat(n.Verbs.SelectMany(v => v.Annotations)))
            .Where(a => a.StartsWith("flow-start:") || a.StartsWith("flow-tail:"))
            .Select(a => a[(a.IndexOf(':') + 1)..])
            .Distinct().OrderBy(n => n, StringComparer.Ordinal);
        return names.Select(name => AnalyzeFlow(graph, name)).ToArray();
    }

    private static IEnumerable<Endpoint> Endpoints(TypeGraph graph, string prefix, string flow) =>
        graph.Nodes.SelectMany(n =>
            (n.Annotations.Contains($"{prefix}:{flow}") ? [new Endpoint(n.Name, null)] : Array.Empty<Endpoint>())
            .Concat(n.Verbs.Where(v => v.Annotations.Contains($"{prefix}:{flow}")).Select(v => new Endpoint(n.Name, v))));

    private static Flow AnalyzeFlow(TypeGraph graph, string name)
    {
        var heads = Endpoints(graph, "flow-start", name).ToArray();
        var tails = Endpoints(graph, "flow-tail", name).ToArray();
        var pairs = heads.SelectMany(h => tails.Select(t => (Head: h, Tail: t))).ToArray();
        var found = pairs.Select(p => (p.Head, p.Tail, Path: Shortest(graph, p.Head, p.Tail))).ToArray();
        return new Flow(name,
            heads.Select(h => h.ToString()).ToArray(),
            tails.Select(t => t.ToString()).ToArray(),
            found.Where(f => f.Path is not null).Select(f => f.Path!).ToArray(),
            found.Where(f => f.Path is null).Select(f => (f.Head.ToString(), f.Tail.ToString())).ToArray());
    }

    private static IEnumerable<(TypeGraphVerb Verb, string To)> Neighbours(TypeGraph graph, string node) =>
        (graph.NodeByName(node)?.Verbs ?? [])
            .SelectMany(v => Targets(graph, v).Select(t => (Verb: v, To: t)))
            .OrderBy(x => x.Verb.Signature, StringComparer.Ordinal).ThenBy(x => x.To, StringComparer.Ordinal);

    private static IEnumerable<string> Targets(TypeGraph graph, TypeGraphVerb verb) =>
        (verb.ReturnType is null ? [] : new[] { verb.ReturnType })
            .Concat(verb.Params.Where(p => p.Role == TypeGraphRole.Out).Select(p => p.Type))
            .SelectMany(TypeNames.Identifiers)
            .Where(id => graph.NodeByName(id) is not null)
            .Distinct();

    private sealed record Hop(string Node, TypeGraphVerb Verb);

    private sealed record Hit(string Node, IReadOnlyList<Hop> Hops);

    private static FlowPath? Shortest(TypeGraph graph, Endpoint head, Endpoint tail)
    {
        if (graph.NodeByName(head.Node) is null) return null;
        var starts = head.Verb is null
            ? [new Hit(head.Node, [])]
            : Targets(graph, head.Verb).Select(t => new Hit(t, [new Hop(head.Node, head.Verb)])).ToList();
        var hit = Search(graph, starts, starts.Select(s => s.Node).ToHashSet(), tail.Node);
        return hit is null ? null : ToPath(head, tail, hit);
    }

    // Breadth-first by level; the frontier keeps insertion order so the first minimal path found is deterministic.
    private static Hit? Search(TypeGraph graph, IReadOnlyList<Hit> frontier, HashSet<string> seen, string goal) =>
        frontier.Count == 0 ? null
        : frontier.FirstOrDefault(h => h.Node == goal) ?? Search(graph, Expand(graph, frontier, seen), seen, goal);

    private static IReadOnlyList<Hit> Expand(TypeGraph graph, IReadOnlyList<Hit> frontier, HashSet<string> seen) =>
        frontier.SelectMany(h => Neighbours(graph, h.Node)
                .Where(n => seen.Add(n.To))
                .Select(n => new Hit(n.To, [.. h.Hops, new Hop(h.Node, n.Verb)])))
            .ToList();

    private static FlowPath ToPath(Endpoint head, Endpoint tail, Hit hit)
    {
        var items = hit.Hops.SelectMany(h => new[] { new FlowItem(h.Node, null), new FlowItem(h.Node, h.Verb) })
            .Append(new FlowItem(hit.Node, null))
            .Concat(tail.Verb is null ? [] : [new FlowItem(hit.Node, tail.Verb)])
            .Aggregate(new List<FlowItem>(), (acc, item) => acc.Contains(item) ? acc : [.. acc, item]);
        return new FlowPath(head.ToString(), tail.ToString(), hit.Hops.Select(h => h.Node).Append(hit.Node).ToList(), items);
    }
}
