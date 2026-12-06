namespace REPL.Core;

/// <summary>
/// Commands rules. REPL0001: every verb parameter, return type and record field type must be a
/// built-in, a library type, or a node of the type graph. REPL0002: aliases must be unique per node
/// and must not shadow another verb's name.
/// </summary>
public static class CommandValidator
{
    public const string Code = "REPL0001";
    public const string AliasCode = "REPL0002";

    public static IReadOnlyList<Violation> Validate(TypeGraph graph) =>
        UnknownTypes(graph).Concat(AliasClashes(graph)).ToArray();

    private static IEnumerable<Violation> AliasClashes(TypeGraph graph) =>
        graph.Nodes.SelectMany(n =>
        {
            var names = n.Verbs.Select(v => v.Name).ToHashSet();
            return n.Verbs.SelectMany(v => v.Aliases.Select(a => (Verb: v, Alias: a)))
                .GroupBy(x => x.Alias)
                .Where(g => g.Count() > 1 || names.Contains(g.Key))
                .Select(g => new Violation(AliasCode, $"{n.Name}: alias '{g.Key}' is ambiguous (used by {string.Join(", ", g.Select(x => x.Verb.Signature).Concat(names.Contains(g.Key) ? [g.Key + " (verb name)"] : []))})"));
        });

    private static IEnumerable<Violation> UnknownTypes(TypeGraph graph)
    {
        var nodes = graph.Nodes.Select(n => n.Name).Concat(graph.Externals).ToHashSet();
        IEnumerable<Violation> Check(string where, string type) =>
            TypeNames.Identifiers(type)
                .Where(id => !nodes.Contains(id) && !TypeNames.BuiltIns.Contains(id) && !TypeNames.LibraryTypes.Contains(id))
                .Select(id => new Violation(Code, $"{where}: type '{id}' is not a [Node], built-in or library type"));

        return graph.Nodes.SelectMany(n =>
                n.Verbs.SelectMany(v => v.Params.Select(p => (Where: $"{n.Name}.{v.Name}({p.Name})", p.Type))
                        .Concat(v.ReturnType is null ? [] : [(Where: $"{n.Name}.{v.Name} return", Type: v.ReturnType)]))
                    .Concat(n.Fields.Select(f => (Where: $"{n.Name}.{f.Name}", f.Type)))
                    .SelectMany(x => Check(x.Where, x.Type)));
    }
}
