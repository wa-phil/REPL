using System.Reflection;

namespace REPL.Core;

/// <summary>
/// What a rule can see. <see cref="Assembly"/> is for inspection only under <c>validate</c> (it may be a MetadataLoadContext assembly:
/// read types and attributes, never invoke code).
/// </summary>
public sealed record RuleContext(TypeGraph Actual, TypeGraph Expected, Assembly? Assembly);

/// <summary>A validation rule. Implement this in any assembly that references the tool and pass it with <c>--rules</c>.</summary>
public interface IRule
{
    /// <summary>A unique, stable name (`flows`, `naming.nouns`).</summary>
    string Id { get; }

    string Description { get; }

    /// <summary>Every code this rule may report; reporting any other code is itself a violation.</summary>
    IReadOnlyList<string> Codes { get; }

    IEnumerable<Violation> Check(RuleContext context);
}

/// <summary>A rule set, rule file or plugin is malformed; <see cref="Errors"/> lists every problem.</summary>
public sealed class RuleConfigurationException(IReadOnlyList<string> errors)
    : Exception("Invalid rule configuration:" + Environment.NewLine + string.Join(Environment.NewLine, errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}
