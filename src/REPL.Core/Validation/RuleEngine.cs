using System.Reflection;

namespace REPL.Core;

/// <summary>Runs every validator in design order: commands, flows, state, forms.</summary>
public static class RuleEngine
{
    /// <param name="actual">The graph reflected from the implementation.</param>
    /// <param name="spec">Optional expected graph (from a grammar); flows are checked against it. Defaults to <paramref name="actual"/>.</param>
    /// <param name="assembly">Optional assembly, enabling semantic-validator method resolution.</param>
    public static IReadOnlyList<Violation> Run(TypeGraph actual, TypeGraph? spec = null, Assembly? assembly = null)
    {
        var expected = spec ?? actual;
        return CommandValidator.Validate(actual)
            .Concat(FlowValidator.Validate(actual, expected))
            .Concat(StateValidator.Validate(actual, expected))
            .Concat(FormValidator.Validate(actual, assembly))
            .ToArray();
    }
}
