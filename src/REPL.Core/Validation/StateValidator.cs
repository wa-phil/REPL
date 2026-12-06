namespace REPL.Core;

/// <summary>
/// State rules over the implementation's nodes. REPL0200 singleton and flow-context are exclusive;
/// REPL0201 a flow-context node must name every flow it participates in (on a flow path or a parameter of
/// a path method); REPL0202 names a flow that does not exist; REPL0203 flow-context state must be a record;
/// REPL0204 flow-context state must be immutable (no mutable field).
/// </summary>
public static class StateValidator
{
    private const string Singleton = "state:singleton";
    private const string FlowPrefix = "state:flow:";

    public static IReadOnlyList<Violation> Validate(TypeGraph actual, TypeGraph expected)
    {
        var flows = FlowAnalysis.Analyze(expected);
        var participation = flows.ToDictionary(f => f.Name, f => Participants(expected, f));
        return actual.Nodes.SelectMany(n => ValidateNode(n, flows, participation)).ToArray();
    }

    private static HashSet<string> Participants(TypeGraph graph, Flow flow) =>
        flow.Paths.SelectMany(p => p.Nodes)
            .Concat(flow.Paths.SelectMany(p => p.Items).Where(i => i.Verb is not null)
                .SelectMany(i => i.Verb!.Params.SelectMany(p => TypeNames.Identifiers(p.Type))))
            .Where(id => graph.NodeByName(id) is not null)
            .ToHashSet();

    private static IEnumerable<Violation> ValidateNode(
        TypeGraphNode node, IReadOnlyList<Flow> flows, Dictionary<string, HashSet<string>> participation)
    {
        var named = node.Annotations.Where(a => a.StartsWith(FlowPrefix)).Select(a => a[FlowPrefix.Length..]).ToArray();
        var singleton = node.Annotations.Contains(Singleton);
        var both = singleton && named.Length > 0
            ? [new Violation("REPL0200", $"{node.Name}: incorrect state specification; a node cannot be both singleton and flow-context")]
            : Array.Empty<Violation>();
        var unnamed = named.Length == 0
            ? []
            : flows.Where(f => participation[f.Name].Contains(node.Name) && !named.Contains(f.Name))
                .Select(f => new Violation("REPL0201",
                    $"{node.Name}: incorrect state specification; participates in flow '{f.Name}' but does not name it (names: {string.Join(", ", named)})"));
        var unknown = named.Where(n => flows.All(f => f.Name != n))
            .Select(n => new Violation("REPL0202", $"{node.Name}: incorrect state specification; names unknown flow '{n}'"));
        var notRecord = named.Length > 0 && node.Kind != TypeGraphKind.Record
            ? [new Violation("REPL0203", $"{node.Name}: flow-context state must be an immutable record")]
            : Array.Empty<Violation>();
        var mutable = named.Length == 0
            ? []
            : node.Fields.Where(f => f.Mutable)
                .Select(f => new Violation("REPL0204", $"{node.Name}.{f.Name}: flow-context state must be immutable; field has a public setter (use init)"));
        return both.Concat(unnamed).Concat(unknown).Concat(notRecord).Concat(mutable);
    }
}
