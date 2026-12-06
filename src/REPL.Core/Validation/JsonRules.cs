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
            _ => (null, "", new[] { $"{where}: unknown kind '{kind}'; use name-pattern, require-annotation, forbid-type or max-parameters" }),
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

    private static (Func<TypeGraph, IEnumerable<(string, string)>>?, string, string[]) RequireAnnotation(JsonElement e, string where)
    {
        var select = Str(e, "select");
        var require = Str(e, "require");
        var when = Str(e, "when");
        var kind = Str(e, "nodeKind");
        var problems = new[]
        {
            select is not ("nodes" or "verbs") ? $"{where}: \"select\" must be nodes or verbs" : null,
            require is null ? $"{where}: missing \"require\"" : null,
        }.OfType<string>().ToArray();
        if (problems.Length > 0) return (null, "", problems);
        bool Applies(IEnumerable<string> a) => when is null || Has(a, when);
        return (g => g.Nodes.Where(n => kind is null || n.Kind.ToString().Equals(kind, StringComparison.OrdinalIgnoreCase)).SelectMany(n => select == "nodes"
                ? (Applies(n.Annotations) && !Has(n.Annotations, require!) ? [(n.Name, $"requires annotation '{require}'")] : [])
                : n.Verbs.Where(v => Applies(v.Annotations) && !Has(v.Annotations, require!)).Select(v => ($"{n.Name}.{v.Signature}", $"requires annotation '{require}'"))),
            $"{select} {(when is null ? "" : $"with '{when}' ")}require annotation '{require}'", []);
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

    private static (Func<TypeGraph, IEnumerable<(string, string)>>?, string, string[]) MaxParameters(JsonElement e, string where)
    {
        if (!e.TryGetProperty("max", out var m) || m.ValueKind != JsonValueKind.Number || !m.TryGetInt32(out var max) || max < 0)
            return (null, "", [$"{where}: \"max\" must be a non-negative integer"]);
        return (g => g.Nodes.SelectMany(n => n.Verbs.Where(v => v.Params.Count > max).Select(v => ($"{n.Name}.{v.Signature}", $"has {v.Params.Count} parameters; at most {max} allowed"))),
            $"verbs take at most {max} parameters", []);
    }
}
