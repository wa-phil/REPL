namespace REPL.Core;

/// <summary>
/// The reverse path: rebuilds a <see cref="GrammaticalFile"/> from a <see cref="TypeGraph"/> (typically one
/// reflected from an implementation), so a spec can be extracted from code and diffed. Output is canonical:
/// declarations sorted by name, a returned value is always named <c>result</c>, outputs list returns then outs.
/// </summary>
public static class GrammarFromGraphBuilder
{
    public const string ReturnName = "result";

    public static GrammaticalFile Build(TypeGraph graph) => new()
    {
        Nouns = Of(graph, TypeGraphKind.Noun).Select(n => n.Name).ToArray(),
        Records = Of(graph, TypeGraphKind.Record).Select(n => new GrammarRecord
        {
            Name = n.Name,
            Fields = n.Fields.Select(f => new GrammarField { Name = f.Name, Type = f.Type, Regex = f.Regex, Validator = f.Validator, Mutable = f.Mutable }).ToArray(),
        }).ToArray(),
        Enums = Of(graph, TypeGraphKind.Enum).Select(n => new GrammarEnum { Name = n.Name, Values = n.Values.ToArray() }).ToArray(),
        Verbs = graph.Nodes.SelectMany(n => n.Verbs.Select(v => ToVerb(n.Name, v))).ToArray(),
        Externals = graph.Externals.ToArray(),
        Annotations = graph.Nodes.Where(n => n.Annotations.Count > 0)
            .ToDictionary(n => n.Name, n => n.Annotations.ToArray()),
    };

    private static IEnumerable<TypeGraphNode> Of(TypeGraph graph, TypeGraphKind kind) =>
        graph.Nodes.Where(n => n.Kind == kind).OrderBy(n => n.Name, StringComparer.Ordinal);

    // Positions are only written when an out parameter precedes an input (the default order would lose it).
    private static int? PositionIf(TypeGraphVerb v, int index) =>
        v.Params.SkipWhile(p => p.Role == TypeGraphRole.Input).Any(p => p.Role == TypeGraphRole.Input) ? index : null;

    private static GrammarVerb ToVerb(string on, TypeGraphVerb v) => new()
    {
        Name = v.Name,
        On = on,
        Aliases = v.Aliases.ToArray(),
        Annotations = v.Annotations.ToArray(),
        Inputs = v.Params.Select((p, i) => (p, i)).Where(x => x.p.Role == TypeGraphRole.Input)
            .Select(x => new GrammarParameter { Name = x.p.Name, Type = x.p.Type, Position = PositionIf(v, x.i) }).ToArray(),
        Outputs = (v.ReturnType is null ? [] : new[] { new GrammarParameter { Name = ReturnName, Type = v.ReturnType, Returns = true } })
            .Concat(v.Params.Select((p, i) => (p, i)).Where(x => x.p.Role == TypeGraphRole.Out)
                .Select(x => new GrammarParameter { Name = x.p.Name, Type = x.p.Type, Out = true, Position = PositionIf(v, x.i) })).ToArray(),
    };
}
