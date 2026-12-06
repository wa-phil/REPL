using REPL.Core;

namespace RulePlugin;

/// <summary>An organisation rule: no node may expose more than two verbs.</summary>
public sealed class SmallNodes : IRule
{
    public string Id => "org.small-nodes";
    public string Description => "A node may expose at most two verbs.";
    public IReadOnlyList<string> Codes => ["ORG200"];

    public IEnumerable<Violation> Check(RuleContext context) =>
        context.Actual.Nodes.Where(n => n.Verbs.Count > 2)
            .Select(n => new Violation("ORG200", $"{n.Name} has {n.Verbs.Count} verbs; at most 2 allowed"));
}
