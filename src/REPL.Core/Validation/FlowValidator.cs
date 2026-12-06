namespace REPL.Core;

/// <summary>
/// Flow rules. The expected graph (the grammar when supplied, else the implementation itself) defines each flow's
/// minimal head-to-tail path; every type and method on it must exist in the implementation.
/// REPL0100 incomplete implementation (missing items listed head to tail), REPL0101 tail unreachable from head,
/// REPL0102 flow declares a head or tail but not both.
/// </summary>
public static class FlowValidator
{
    public const string IncompleteCode = "REPL0100";
    public const string UnreachableCode = "REPL0101";
    public const string OrphanCode = "REPL0102";

    public static IReadOnlyList<Violation> Validate(TypeGraph actual, TypeGraph expected) =>
        FlowAnalysis.Analyze(expected).SelectMany(flow => ValidateFlow(actual, flow)).ToArray();

    private static IEnumerable<Violation> ValidateFlow(TypeGraph actual, Flow flow)
    {
        var orphan = flow.Heads.Count == 0 ? [new Violation(OrphanCode, $"flow '{flow.Name}': has a tail but no head")]
            : flow.Tails.Count == 0 ? [new Violation(OrphanCode, $"flow '{flow.Name}': has a head but no tail")]
            : Array.Empty<Violation>();
        var unreachable = flow.Unreachable.Select(u =>
            new Violation(UnreachableCode, $"flow '{flow.Name}': tail {u.Tail} is not reachable from head {u.Head}"));
        var missing = flow.Paths.SelectMany(p => p.Items).Distinct().Where(i => !IsImplemented(actual, i)).ToArray();
        var incomplete = missing.Length == 0
            ? []
            : new[] { new Violation(IncompleteCode,
                $"flow '{flow.Name}': incomplete implementation; missing, head to tail: {string.Join(", ", missing.Select(m => m.ToString()))}") };
        return orphan.Concat(unreachable).Concat(incomplete);
    }

    private static bool IsImplemented(TypeGraph actual, FlowItem item) =>
        actual.NodeByName(item.Node) is { } node &&
        (item.Verb is null || node.Verbs.Any(v => v.Signature == item.Verb.Signature));
}
