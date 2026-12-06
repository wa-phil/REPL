using REPL.Attributes;

namespace REPL.Core;

/// <summary>
/// How to validate: an optional grammar file whose flows are the expected spec, optional rule files (JSON templates or plugin assemblies) and rule
/// codes to switch off. A record, so the interactive session can collect it with a form; its lists are encoded strings (see docs/encodings.md).
/// </summary>
[Node, Tag("input")]
public sealed record CheckOptions(
    [property: Encoding("path(file,*.json)")] string? Spec = null,
    [property: Encoding("list(path(file,*.json))")] string? Rules = null,
    [property: Encoding("list(code)")] string? Disable = null)
{
    private const string RuleFiles = "list(path(file,*.json))";
    private const string Codes = "list(code)";

    /// <summary>Builds options from separate values, encoding the lists with the codec (never by joining strings).</summary>
    public static CheckOptions Of(string? spec, IEnumerable<string> rules, IEnumerable<string> disable) =>
        new(string.IsNullOrEmpty(spec) ? null : spec, Join(RuleFiles, rules), Join(Codes, disable));

    private static string? Join(string spec, IEnumerable<string> items) => items.ToArray() is { Length: > 0 } list ? Encodings.EncodeList(spec, list) : null;

    /// <summary>The built-in rules plus every rule file.</summary>
    public RuleSet BuildRuleSet() => Encodings.DecodeList(RuleFiles, Rules).Aggregate(RuleSet.Default, (set, file) => set.With(PluginLoader.Load(file).ToArray()));

    public IReadOnlySet<string> DisabledCodes() => Encodings.DecodeList(Codes, Disable).ToHashSet();
}
