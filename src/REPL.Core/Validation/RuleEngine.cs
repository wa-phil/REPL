using System.Reflection;

namespace REPL.Core;

/// <summary>Runs a rule set (the built-ins by default: commands, flows, state, forms) over a graph.</summary>
public static class RuleEngine
{
    /// <param name="actual">The graph reflected from the implementation.</param>
    /// <param name="spec">Optional expected graph (from a grammar); flows are checked against it. Defaults to <paramref name="actual"/>.</param>
    /// <param name="assembly">Optional assembly (inspection-only under validate), enabling semantic-validator method resolution.</param>
    /// <param name="rules">Defaults to <see cref="RuleSet.Default"/>.</param>
    public static IReadOnlyList<Violation> Run(TypeGraph actual, TypeGraph? spec = null, Assembly? assembly = null, RuleSet? rules = null, IReadOnlySet<string>? disabled = null) =>
        (rules ?? RuleSet.Default).Run(new RuleContext(actual, spec ?? actual, assembly), disabled);
}
