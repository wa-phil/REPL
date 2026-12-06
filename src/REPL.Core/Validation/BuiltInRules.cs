namespace REPL.Core;

/// <summary>The four built-in validators as rules, so they are listed, disabled and extended exactly like any other.</summary>
public static class BuiltInRules
{
    private sealed class Rule(string id, string description, string[] codes, Func<RuleContext, IEnumerable<Violation>> check) : IRule
    {
        public string Id { get; } = id;
        public string Description { get; } = description;
        public IReadOnlyList<string> Codes { get; } = codes;
        public IEnumerable<Violation> Check(RuleContext context) => check(context);
    }

    public static IReadOnlyList<IRule> All { get; } =
    [
        new Rule("commands", "Verb and field types must be nodes, built-ins or library types; aliases must be unambiguous.",
            ["REPL0001", "REPL0002"], c => CommandValidator.Validate(c.Actual)),
        new Rule("flows", "Every type and method on a flow's head-to-tail path must exist in the implementation.",
            ["REPL0100", "REPL0101", "REPL0102"], c => FlowValidator.Validate(c.Actual, c.Expected)),
        new Rule("state", "State is singleton or flow context (never both), names every flow it joins, and flow context is an immutable record.",
            ["REPL0200", "REPL0201", "REPL0202", "REPL0203", "REPL0204"], c => StateValidator.Validate(c.Actual, c.Expected)),
        new Rule("forms", "Record field regexes compile, semantic validators exist with the right signature, and encodings parse and name string inputs.",
            ["REPL0300", "REPL0301", "REPL0302", "REPL0303", "REPL0304", "REPL0305"], c => FormValidator.Validate(c.Actual, c.Assembly)),
    ];
}
