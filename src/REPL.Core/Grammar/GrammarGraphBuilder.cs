namespace REPL.Core;

/// <summary>
/// Builds the canonical <see cref="TypeGraph"/> from a validated <see cref="GrammaticalFile"/>
/// (design §5.1). Nouns, records and enums become nodes of the matching kind; each verb becomes a
/// <see cref="TypeGraphVerb"/> whose edges the builder derives. Built-in targets get edges, not nodes.
/// </summary>
public static class GrammarGraphBuilder
{
    /// <exception cref="GrammarException">The grammar fails <see cref="GrammarValidator"/>.</exception>
    public static TypeGraph Build(GrammaticalFile grammar)
    {
        var errors = GrammarValidator.Validate(grammar);
        if (errors.Count > 0) throw new GrammarException(errors);
        grammar = grammar.Normalized();

        var nouns = grammar.Nouns.Aggregate(new TypeGraphBuilder(), (b, n) => b.AddNode(n, TypeGraphKind.Noun));
        var records = grammar.Records.Aggregate(nouns, (b, r) =>
            r.Fields.Aggregate(b.AddNode(r.Name, TypeGraphKind.Record),
                (acc, f) => acc.AddField(r.Name, new TypeGraphField(f.Name, f.Type, f.Regex, f.Validator, f.Mutable))));
        var enums = grammar.Enums.Aggregate(records, (b, e) =>
            e.Values.Aggregate(b.AddNode(e.Name, TypeGraphKind.Enum), (acc, v) => acc.AddValue(e.Name, v)));
        var annotated = grammar.Annotations.Aggregate(enums, (b, kv) =>
            kv.Value.Aggregate(b, (acc, a) => acc.AddAnnotation(kv.Key, a)));
        var withExternals = grammar.Externals.Aggregate(annotated, (b, e) => b.AddExternal(e));
        return grammar.Verbs.Aggregate(withExternals, (b, v) => b.AddVerb(v.On, ToVerb(v))).Build();
    }

    private static TypeGraphVerb ToVerb(GrammarVerb v) =>
        new(v.Name,
            v.OrderedParameters().Select(x => new TypeGraphParam(x.Param.Name, x.Param.Type, x.IsOut ? TypeGraphRole.Out : TypeGraphRole.Input)),
            v.Outputs.FirstOrDefault(o => o.Returns)?.Type,
            v.Aliases,
            v.Annotations);
}
