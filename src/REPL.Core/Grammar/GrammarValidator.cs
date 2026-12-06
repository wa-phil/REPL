namespace REPL.Core;

/// <summary>
/// Semantic checks on a parsed grammar, run before graph construction: unique declarations,
/// resolvable type references, well-formed outputs, and no ambiguous verbs.
/// </summary>
public static class GrammarValidator
{
    public static IReadOnlyList<string> Validate(GrammaticalFile g)
    {
        var declared = g.Nouns.Concat(g.Records.Select(r => r.Name)).Concat(g.Enums.Select(e => e.Name)).ToArray();
        var known = declared.ToHashSet();
        var enums = g.Enums.Select(e => e.Name).ToHashSet();
        bool Resolves(string id) =>
            known.Contains(id) || TypeNames.BuiltIns.Contains(id) || TypeNames.LibraryTypes.Contains(id) || g.Externals.Contains(id);

        IEnumerable<string> BadRefs(string where, string type) =>
            TypeNames.Identifiers(type).Where(id => !Resolves(id))
                .Select(id => $"{where}: unknown type '{id}'");

        var duplicates = declared.GroupBy(n => n).Where(x => x.Count() > 1)
            .Select(x => $"type '{x.Key}' is declared more than once (noun/record/enum names must be unique)");
        var annotationTargets = g.Annotations.Keys.Where(k => !known.Contains(k))
            .Select(k => $"annotations: unknown type '{k}'");
        var fieldErrors = g.Records.SelectMany(r =>
            r.Fields.SelectMany(f => BadRefs($"{r.Name}.{f.Name}", f.Type))
                .Concat(Dupes($"record {r.Name}", r.Fields.Select(f => f.Name), "field")));
        var enumErrors = g.Enums.SelectMany(e => Dupes($"enum {e.Name}", e.Values, "value"));
        var verbErrors = g.Verbs.SelectMany(v => ValidateVerb(v, known, enums, BadRefs));
        var enumNames = enums;
        var overloads = g.Verbs.GroupBy(v => (v.On, v.Signature(enumNames))).Where(x => x.Count() > 1)
            .Select(x => $"verb {x.Key.On}.{x.Key.Item2} is declared more than once");
        var aliasClashes = g.Verbs.GroupBy(v => v.On).SelectMany(on =>
        {
            var names = on.Select(v => v.Name).ToHashSet();
            return on.SelectMany(v => v.Aliases.Where(names.Contains)
                .Select(a => $"verb {on.Key}.{v.Name}: alias '{a}' collides with a verb name"));
        });

        var suggestions = g.Annotations.SelectMany(kv => kv.Value.Where(IsInputAnnotation).Select(a => SuggestionProblem($"{kv.Key}", a,
                g.Records.FirstOrDefault(r => r.Name == kv.Key)?.Fields.Where(f => IsText(f.Type)).Select(f => f.Name))))
            .Concat(g.Verbs.SelectMany(v => v.Annotations.Where(IsInputAnnotation).Select(a => SuggestionProblem($"verb {v.On}.{v.Name}", a,
                v.Inputs.Where(i => IsText(i.Type)).Select(i => i.Name))))).OfType<string>();

        return duplicates.Concat(suggestions).Concat(annotationTargets).Concat(fieldErrors).Concat(enumErrors)
            .Concat(verbErrors).Concat(overloads).Concat(aliasClashes).ToArray();
    }

    private static bool IsText(string type) => TypeNames.Identity(TypeNames.Normalize(type)) == "string";

    private static bool IsInputAnnotation(string a) => a.StartsWith("suggest:") || a.StartsWith("encoding:");

    // `suggest:Name=source` and `encoding:Name=spec` must name a string input; an encoding must also parse.
    private static string? SuggestionProblem(string where, string annotation, IEnumerable<string>? textInputs)
    {
        var kind = annotation[..annotation.IndexOf(':')];
        var body = annotation[(kind.Length + 1)..];
        var eq = body.IndexOf('=');
        var name = eq < 0 ? body : body[..eq];
        return eq <= 0 || eq == body.Length - 1 ? $"{where}: '{annotation}' must look like {kind}:Name={(kind == "suggest" ? "source" : "spec")}"
            : textInputs is null || !textInputs.Contains(name) ? $"{where}: '{annotation}' names '{name}', which is not a string input"
            : kind == "encoding" && !EncodingSpec.TryParse(body[(eq + 1)..], out _, out var error) ? $"{where}: encoding for '{name}' is not valid: {error}"
            : null;
    }

    private static IEnumerable<string> Dupes(string where, IEnumerable<string> names, string what) =>
        names.GroupBy(n => n).Where(x => x.Count() > 1)
            .Select(x => $"{where}: {what} '{x.Key}' is declared more than once");

    private static IEnumerable<string> ValidateVerb(
        GrammarVerb v, HashSet<string> known, HashSet<string> enums, Func<string, string, IEnumerable<string>> badRefs)
    {
        var where = $"verb {v.On}.{v.Name}";
        var onErrors = !known.Contains(v.On) ? new[] { $"{where}: receiver '{v.On}' is not a declared type" }
            : enums.Contains(v.On) ? [$"{where}: an enum cannot be a verb receiver"]
            : Array.Empty<string>();
        var nameErrors = string.IsNullOrWhiteSpace(v.Name) ? new[] { $"verb on '{v.On}' has no name" } : [];
        var shape = v.Outputs.SelectMany(o =>
            (o.Returns, o.Out) switch
            {
                (true, true) => new[] { $"{where}: output '{o.Name}' is both returns and out" },
                (false, false) => new[] { $"{where}: output '{o.Name}' must set returns or out" },
                _ => [],
            });
        var returns = v.Outputs.Count(o => o.Returns) > 1
            ? new[] { $"{where}: more than one returned value" } : [];
        var refs = v.Inputs.Concat(v.Outputs).SelectMany(p => badRefs($"{where} '{p.Name}'", p.Type));
        var positions = v.Inputs.Concat(v.Outputs.Where(o => o.Out)).Select(p => p.Position).ToArray();
        var positionErrors = positions.All(p => p is null) ? []
            : positions.OrderBy(p => p).SequenceEqual(Enumerable.Range(0, positions.Length).Select(i => (int?)i))
                ? Array.Empty<string>()
                : [$"{where}: parameter positions must be set on every input and out parameter and cover 0..{positions.Length - 1} exactly once"];
        var names = Dupes(where, v.Inputs.Concat(v.Outputs.Where(o => o.Out)).Select(p => p.Name), "parameter");
        return onErrors.Concat(nameErrors).Concat(shape).Concat(returns).Concat(refs).Concat(names).Concat(positionErrors);
    }
}
