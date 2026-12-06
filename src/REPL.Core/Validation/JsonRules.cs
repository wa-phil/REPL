using System.Text.Json;
using System.Text.RegularExpressions;

namespace REPL.Core;

/// <summary>
/// Declarative rules, no code: <c>name-pattern</c>, <c>require-annotation</c>, <c>forbid-type</c> and <c>max-parameters</c> templates read from JSON
/// (<c>{ "rules": [ { "id": "...", "code": "ORG001", "kind": "...", ... } ] }</c>). Every problem in the file is reported at once.
/// </summary>
public static class JsonRules
{
    private sealed class TemplateRule(string id, string description, string code, string? message, Func<TypeGraph, IEnumerable<(string Where, string Detail)>> find) : IRule
    {
        public string Id { get; } = id;
        public string Description { get; } = description;
        public IReadOnlyList<string> Codes { get; } = [code];

        public IEnumerable<Violation> Check(RuleContext context) =>
            find(context.Actual).Select(f => new Violation(code, (message ?? "{where}: {detail}").Replace("{where}", f.Where).Replace("{detail}", f.Detail)));
    }

    private static readonly string[] Targets = ["node", "verb", "field", "param", "enum-value"];

    /// <exception cref="RuleConfigurationException">The document is not a valid rule file.</exception>
    public static IReadOnlyList<IRule> Parse(string json)
    {
        var parsed = ParseAll(json).ToArray();
        var errors = parsed.SelectMany(p => p.Errors).ToArray();
        return errors.Length > 0 ? throw new RuleConfigurationException(errors) : parsed.Select(p => p.Rule!).ToArray();
    }

    private static IEnumerable<(IRule? Rule, IReadOnlyList<string> Errors)> ParseAll(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.TryGetProperty("rules", out var rules) && rules.ValueKind == JsonValueKind.Array
            ? rules.EnumerateArray().Select((r, i) => Build(r.Clone(), i)).ToArray()
            : [(null, ["rule file must be an object with a \"rules\" array"])];
    }

    private static string? Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static (IRule? Rule, IReadOnlyList<string> Errors) Build(JsonElement e, int index)
    {
        var id = Str(e, "id");
        var code = Str(e, "code");
        var kind = Str(e, "kind");
        var where = $"rules[{index}]{(id is null ? "" : $" '{id}'")}";
        var common = new[] { id is null ? $"{where}: missing \"id\"" : null, code is null ? $"{where}: missing \"code\"" : null, kind is null ? $"{where}: missing \"kind\"" : null }.OfType<string>().ToArray();
        if (common.Length > 0) return (null, common);
        var (find, description, problems) = kind switch
        {
            "name-pattern" => NamePattern(e, where),
            "require-annotation" => RequireAnnotation(e, where),
            "forbid-type" => ForbidType(e, where),
            "max-parameters" => MaxParameters(e, where),
            "require-param" => RequireParam(e, where),
            _ => (null, "", new[] { $"{where}: unknown kind '{kind}'; use name-pattern, require-annotation, forbid-type, max-parameters or require-param" }),
        };
        return problems.Length > 0 ? (null, problems) : (new TemplateRule(id!, Str(e, "description") ?? description, code!, Str(e, "message"), find!), []);
    }

    private static (Func<TypeGraph, IEnumerable<(string, string)>>?, string, string[]) NamePattern(JsonElement e, string where)
    {
        var target = Str(e, "target");
        var pattern = Str(e, "pattern");
        var kind = Str(e, "nodeKind");
        var problems = new[]
        {
            target is null || !Targets.Contains(target) ? $"{where}: \"target\" must be one of {string.Join(", ", Targets)}" : null,
            pattern is null ? $"{where}: missing \"pattern\"" : !IsRegex(pattern) ? $"{where}: \"pattern\" is not a valid regular expression" : null,
            kind is not null && !Enum.TryParse<TypeGraphKind>(kind, true, out _) ? $"{where}: \"nodeKind\" must be noun, record or enum" : null,
        }.OfType<string>().ToArray();
        if (problems.Length > 0) return (null, "", problems);
        var regex = new Regex(pattern!);
        return (g => Elements(g, target!, kind).Where(x => !regex.IsMatch(x.Name)).Select(x => (x.Where, $"{target} name '{x.Name}' does not match {pattern}")),
            $"{target} names must match {pattern}", []);
    }

    private static bool IsRegex(string pattern)
    {
        try { _ = new Regex(pattern); return true; }
        catch (ArgumentException) { return false; }
    }

    private static IEnumerable<(string Where, string Name)> Elements(TypeGraph g, string target, string? kind) =>
        g.Nodes.Where(n => kind is null || n.Kind.ToString().Equals(kind, StringComparison.OrdinalIgnoreCase)).SelectMany(n => target switch
        {
            "node" => [(n.Name, n.Name)],
            "verb" => n.Verbs.Select(v => ($"{n.Name}.{v.Signature}", v.Name)),
            "field" => n.Fields.Select(f => ($"{n.Name}.{f.Name}", f.Name)),
            "param" => n.Verbs.SelectMany(v => v.Params.Select(p => ($"{n.Name}.{v.Signature} '{p.Name}'", p.Name))),
            _ => n.Values.Select(v => ($"{n.Name}.{v}", v)),
        });

    private static bool Has(IEnumerable<string> annotations, string wanted) =>
        wanted.EndsWith('*') ? annotations.Any(a => a.StartsWith(wanted[..^1])) : annotations.Contains(wanted);

    private static readonly string[] Selections = ["nodes", "verbs", "params", "fields"];

    private sealed record Item(string Where, IReadOnlyList<string> Annotations, string Name, string? Type);

    private static IEnumerable<Item> Select(TypeGraph g, string select, string? kind) =>
        g.Nodes.Where(n => kind is null || n.Kind.ToString().Equals(kind, StringComparison.OrdinalIgnoreCase)).SelectMany(n => select switch
        {
            "nodes" => [new Item(n.Name, n.Annotations, n.Name, null)],
            "verbs" => n.Verbs.Select(v => new Item($"{n.Name}.{v.Signature}", v.Annotations, v.Name, null)),
            "params" => n.Verbs.SelectMany(v => v.Params.Where(p => p.Role == TypeGraphRole.Input).Select(p => new Item($"{n.Name}.{v.Signature} '{p.Name}'", v.Annotations, p.Name, p.Type))),
            _ => n.Fields.Select(f => new Item($"{n.Name}.{f.Name}", n.Annotations, f.Name, f.Type)),
        });

    private static (Func<TypeGraph, IEnumerable<(string, string)>>?, string, string[]) RequireAnnotation(JsonElement e, string where)
    {
        var select = Str(e, "select");
        var requireAny = e.TryGetProperty("requireAny", out var any) && any.ValueKind == JsonValueKind.Array ? any.EnumerateArray().Select(x => x.GetString()!).ToArray() : null;
        var require = Str(e, "require") ?? (requireAny is { Length: > 0 } ? string.Join(" | ", requireAny) : null);
        var when = Str(e, "when");
        var kind = Str(e, "nodeKind");
        var nameMatches = Str(e, "nameMatches");
        var type = Str(e, "type");
        var inputs = select is "params" or "fields";
        var problems = new[]
        {
            select is null || !Selections.Contains(select) ? $"{where}: \"select\" must be one of {string.Join(", ", Selections)}" : null,
            require is null ? $"{where}: missing \"require\" (or \"requireAny\", a non-empty array)" : null,
            Str(e, "require") is not null && requireAny is not null ? $"{where}: give \"require\" or \"requireAny\", not both" : null,
            nameMatches is not null && !IsRegex(nameMatches) ? $"{where}: \"nameMatches\" is not a valid regular expression" : null,
            (nameMatches is not null || type is not null) && !inputs ? $"{where}: \"nameMatches\" and \"type\" apply only to params and fields" : null,
        }.OfType<string>().ToArray();
        if (problems.Length > 0) return (null, "", problems);
        var names = nameMatches is null ? null : new Regex(nameMatches);
        static string Fill(string text, string name) => text.Replace("{name}", name);
        return (g => Select(g, select!, kind)
                .Where(i => (names is null || names.IsMatch(i.Name)) && (type is null || (i.Type is not null && TypeNames.Identity(i.Type) == type)))
                .Where(i => (when is null || Has(i.Annotations, Fill(when, i.Name))) && !(requireAny ?? [require!]).Any(r => Has(i.Annotations, Fill(r, i.Name))))
                .Select(i => (i.Where, $"requires annotation '{string.Join("' or '", (requireAny ?? [require!]).Select(r => Fill(r, i.Name)))}'")),
            $"{select} {(nameMatches is null ? "" : $"named {nameMatches} ")}{(when is null ? "" : $"with '{when}' ")}require annotation '{require}'", []);
    }

    private static (Func<TypeGraph, IEnumerable<(string, string)>>?, string, string[]) ForbidType(JsonElement e, string where)
    {
        var types = e.TryGetProperty("types", out var t) && t.ValueKind == JsonValueKind.Array ? t.EnumerateArray().Select(x => x.GetString()!).ToArray() : [];
        if (types.Length == 0) return (null, "", [$"{where}: \"types\" must be a non-empty array of type names"]);
        IEnumerable<(string Where, string Type)> Uses(TypeGraph g) => g.Nodes.SelectMany(n =>
            n.Fields.Select(f => ($"{n.Name}.{f.Name}", f.Type))
                .Concat(n.Verbs.SelectMany(v => v.Params.Select(p => ($"{n.Name}.{v.Signature} '{p.Name}'", p.Type)).Concat(v.ReturnType is null ? [] : [($"{n.Name}.{v.Signature} return", v.ReturnType)]))));
        return (g => Uses(g).SelectMany(u => TypeNames.Identifiers(u.Type).Where(types.Contains).Select(id => (u.Where, $"uses forbidden type '{id}'"))),
            $"types {string.Join(", ", types)} may not appear in signatures", []);
    }

    // A verb whose return type matches must take a parameter of a type: "async verbs take a CancellationToken".
    private static (Func<TypeGraph, IEnumerable<(string, string)>>?, string, string[]) RequireParam(JsonElement e, string where)
    {
        var returns = Str(e, "returnsMatch");
        var paramType = Str(e, "paramType");
        var problems = new[]
        {
            returns is null ? $"{where}: missing \"returnsMatch\"" : !IsRegex(returns) ? $"{where}: \"returnsMatch\" is not a valid regular expression" : null,
            paramType is null ? $"{where}: missing \"paramType\"" : null,
        }.OfType<string>().ToArray();
        if (problems.Length > 0) return (null, "", problems);
        var regex = new Regex(returns!);
        return (g => g.Nodes.SelectMany(n => n.Verbs
                .Where(v => v.ReturnType is not null && regex.IsMatch(v.ReturnType) && !v.Params.Any(p => TypeNames.Identity(p.Type) == paramType))
                .Select(v => ($"{n.Name}.{v.Signature}", $"returns {v.ReturnType} but takes no {paramType}"))),
            $"verbs returning {returns} must take a {paramType}", []);
    }

    private static (Func<TypeGraph, IEnumerable<(string, string)>>?, string, string[]) MaxParameters(JsonElement e, string where)
    {
        if (!e.TryGetProperty("max", out var m) || m.ValueKind != JsonValueKind.Number || !m.TryGetInt32(out var max) || max < 0)
            return (null, "", [$"{where}: \"max\" must be a non-negative integer"]);
        return (g => g.Nodes.SelectMany(n => n.Verbs.Where(v => v.Params.Count > max).Select(v => ($"{n.Name}.{v.Signature}", $"has {v.Params.Count} parameters; at most {max} allowed"))),
            $"verbs take at most {max} parameters", []);
    }
}
