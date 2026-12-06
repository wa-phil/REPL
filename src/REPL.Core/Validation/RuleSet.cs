using System.Text.RegularExpressions;

namespace REPL.Core;

/// <summary>
/// An ordered, validated collection of rules. Built-ins own <c>REPL0000</c>–<c>REPL0999</c>; every other rule brings its own codes.
/// Each rule runs isolated: one that throws becomes REPL0900, one that reports an undeclared code becomes REPL0901.
/// </summary>
public sealed class RuleSet
{
    private static readonly Regex CodeShape = new(@"^[A-Za-z][A-Za-z0-9]*$", RegexOptions.Compiled);
    private static readonly Regex Reserved = new(@"^REPL0\d{3}$", RegexOptions.Compiled);

    public IReadOnlyList<IRule> Rules { get; }

    public static RuleSet Default { get; } = new(BuiltInRules.All);

    private RuleSet(IEnumerable<IRule> rules) => Rules = rules.ToArray();

    public IReadOnlyList<string> Codes => Rules.SelectMany(r => r.Codes).Distinct().OrderBy(c => c, StringComparer.Ordinal).ToArray();

    /// <exception cref="RuleConfigurationException">An id or code is empty, malformed, reserved or already taken.</exception>
    public RuleSet With(params IRule[] extra)
    {
        var errors = extra.SelectMany((rule, i) => Problems(rule, Rules.Concat(extra.Take(i)))).ToArray();
        return errors.Length > 0 ? throw new RuleConfigurationException(errors) : new RuleSet(Rules.Concat(extra));
    }

    private static IEnumerable<string> Problems(IRule rule, IEnumerable<IRule> existing)
    {
        var taken = existing.ToArray();
        var id = string.IsNullOrWhiteSpace(rule.Id) ? [$"{rule.GetType().Name}: a rule needs an id"] : Array.Empty<string>();
        var duplicateId = taken.Any(r => r.Id == rule.Id) ? [$"rule '{rule.Id}': id is already used"] : Array.Empty<string>();
        var none = rule.Codes.Count == 0 ? [$"rule '{rule.Id}': declares no codes"] : Array.Empty<string>();
        var codes = rule.Codes.SelectMany(c =>
            !CodeShape.IsMatch(c) ? [$"rule '{rule.Id}': code '{c}' must be letters and digits, starting with a letter"]
            : Reserved.IsMatch(c) ? [$"rule '{rule.Id}': code '{c}' is reserved for built-in rules (REPL0000-REPL0999)"]
            : taken.Any(r => r.Codes.Contains(c)) ? [$"rule '{rule.Id}': code '{c}' is already used by rule '{taken.First(r => r.Codes.Contains(c)).Id}'"]
            : Array.Empty<string>());
        return id.Concat(duplicateId).Concat(none).Concat(codes);
    }

    /// <summary>Runs every rule; violations whose code is in <paramref name="disabled"/> are dropped.</summary>
    /// <exception cref="RuleConfigurationException">A disabled code belongs to no rule.</exception>
    public IReadOnlyList<Violation> Run(RuleContext context, IReadOnlySet<string>? disabled = null)
    {
        var off = disabled ?? new HashSet<string>();
        var unknown = off.Where(c => !Codes.Contains(c)).Select(c => $"unknown code '{c}' cannot be disabled; known: {string.Join(", ", Codes)}").ToArray();
        if (unknown.Length > 0) throw new RuleConfigurationException(unknown);
        return Rules.SelectMany(r => RunOne(r, context)).Where(v => !off.Contains(v.Code)).ToArray();
    }

    private static IEnumerable<Violation> RunOne(IRule rule, RuleContext context)
    {
        try
        {
            var found = rule.Check(context).ToArray();
            return found.Select(v => rule.Codes.Contains(v.Code) ? v : new Violation("REPL0901", $"rule '{rule.Id}' reported undeclared code '{v.Code}': {v.Message}"));
        }
        catch (Exception ex)
        {
            return [new Violation("REPL0900", $"rule '{rule.Id}' failed: {ex.GetType().Name}: {ex.Message}")];
        }
    }
}
