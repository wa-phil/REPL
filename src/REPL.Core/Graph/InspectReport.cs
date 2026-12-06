namespace REPL.Core;

/// <summary>Human-readable, deterministic report of a graph: every node with its verbs, fields and values, then flows.</summary>
public static class InspectReport
{
    public static string Render(TypeGraph graph)
    {
        var nodes = graph.Nodes.SelectMany(RenderNode);
        var flows = FlowAnalysis.Analyze(graph).SelectMany(RenderFlow);
        var externals = graph.Externals.Count == 0 ? [] : new[] { $"Externals: {string.Join(", ", graph.Externals)}" };
        return string.Join("\n", new[] { $"Nodes ({graph.Nodes.Count})" }.Concat(nodes).Concat(externals)
            .Append($"Flows ({FlowAnalysis.Analyze(graph).Count})").Concat(flows)) + "\n";
    }

    private static string Tags(IEnumerable<string> annotations) =>
        annotations.Any() ? $"  [{string.Join(", ", annotations)}]" : "";

    private static IEnumerable<string> RenderNode(TypeGraphNode n) =>
        new[] { $"  {n.Kind.ToString().ToLowerInvariant()} {n.Name}{Tags(n.Annotations)}" }
            .Concat(n.Values.Count == 0 ? [] : [$"    values: {string.Join(", ", n.Values)}"])
            .Concat(n.Fields.Select(f => $"    {f.Name}: {f.Type}{(f.Mutable ? " (mutable)" : "")}{(f.Regex is null ? "" : $" /{f.Regex}/")}{(f.Validator is null ? "" : $" validated by {f.Validator}")}"))
            .Concat(n.Verbs.Select(v =>
                $"    {v.Signature} -> {v.ReturnType ?? "void"}{(v.Aliases.Count == 0 ? "" : $"  aliases: {string.Join(", ", v.Aliases)}")}{Tags(v.Annotations)}"));

    private static IEnumerable<string> RenderFlow(Flow f) =>
        new[] { $"  {f.Name}: heads {string.Join(", ", f.Heads)}; tails {string.Join(", ", f.Tails)}" }
            .Concat(f.Paths.Select(p => $"    {string.Join(" -> ", p.Nodes)}"))
            .Concat(f.Unreachable.Select(u => $"    UNREACHABLE: {u.Head} -> {u.Tail}"));
}
