using REPL.Attributes;

namespace REPL.Core;

/// <summary>
/// How to validate: an optional grammar file whose flows are the expected spec, optional rule files (`;`-separated: .json templates or plugin
/// assemblies), and rule codes to switch off (`;`-separated). A record, so the interactive session can collect it with a form.
/// </summary>
[Node, Tag("input")]
public sealed record CheckOptions(
    [property: Suggest("files:*.json")] string? Spec = null,
    [property: Suggest("files:*.json")] string? Rules = null,
    [property: RegexConstraint(CheckOptions.CodeList)] string? Disable = null)
{
    /// <summary>`;`-separated rule codes: letters and digits, starting with a letter.</summary>
    public const string CodeList = "^([A-Za-z][A-Za-z0-9]*)?(;[A-Za-z][A-Za-z0-9]*)*$";

    private static string[] Split(string? list) => (list ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>The built-in rules plus every rule file.</summary>
    public RuleSet BuildRuleSet() => Split(Rules).Aggregate(RuleSet.Default, (set, file) => set.With(PluginLoader.Load(file).ToArray()));

    public IReadOnlySet<string> DisabledCodes() => Split(Disable).ToHashSet();
}
