namespace REPL.Core;

/// <summary>
/// Commands rule (REPL0001): every verb parameter, return type and record field type must be a
/// built-in, a library type, or a node of the type graph.
/// </summary>
public static class CommandTypeValidator
{
    public const string Code = "REPL0001";

    public static IReadOnlyList<Violation> Validate(TypeGraph graph)
    {
        var nodes = graph.Nodes.Select(n => n.Name).ToHashSet();
        IEnumerable<Violation> Check(string where, string type) =>
            TypeNames.Identifiers(type)
                .Where(id => !nodes.Contains(id) && !TypeNames.BuiltIns.Contains(id) && !TypeNames.LibraryTypes.Contains(id))
                .Select(id => new Violation(Code, $"{where}: type '{id}' is not a [Node], built-in or library type"));

        return graph.Nodes.SelectMany(n =>
                n.Verbs.SelectMany(v => v.Params.Select(p => (Where: $"{n.Name}.{v.Name}({p.Name})", p.Type))
                        .Concat(v.ReturnType is null ? [] : [(Where: $"{n.Name}.{v.Name} return", Type: v.ReturnType)]))
                    .Concat(n.Fields.Select(f => (Where: $"{n.Name}.{f.Name}", f.Type)))
                    .SelectMany(x => Check(x.Where, x.Type)))
            .ToArray();
    }
}
