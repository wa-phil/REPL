using REPL.Core;

namespace REPL.Tests;

public sealed class RuleSetTests
{
    private sealed class TestRule(string id, string[] codes, Func<RuleContext, IEnumerable<Violation>> check) : IRule
    {
        public string Id { get; } = id;
        public string Description => "test rule";
        public IReadOnlyList<string> Codes { get; } = codes;
        public IEnumerable<Violation> Check(RuleContext context) => check(context);
    }

    private static readonly TypeGraph Graph = GrammarGraphBuilder.Build(GrammaticalFile.Deserialize("""{ "nouns": ["A"] }"""));

    private static RuleContext Context => new(Graph, Graph, null);

    [Fact]
    public void Default_ListsTheBuiltIns_WithEveryDocumentedCode()
    {
        Assert.Equal(new[] { "commands", "flows", "state", "forms", "string-params", "string-fields", "path-params", "path-fields", "async-cancellation" }, RuleSet.Default.Rules.Select(r => r.Id));
        Assert.Equal(new[] { "REPL0001", "REPL0002", "REPL0100", "REPL0101", "REPL0102", "REPL0200", "REPL0201", "REPL0202", "REPL0203", "REPL0204", "REPL0300", "REPL0301", "REPL0302", "REPL0303", "REPL0304", "REPL0305", "REPL0306", "REPL0307", "REPL0308", "REPL0309", "REPL0600" }, RuleSet.Default.Codes);
    }

    [Fact]
    public void CustomRules_RunAlongsideBuiltIns()
    {
        var set = RuleSet.Default.With(new TestRule("t", ["X001"], c => [new Violation("X001", $"{c.Actual.Nodes.Count} node(s)")]));

        Assert.Equal(new[] { "REPL : error X001: 1 node(s)" }, set.Run(Context).Where(v => v.Code == "X001").Select(v => v.ToString()));
        Assert.Equal(10, set.Rules.Count);
    }

    [Theory]
    [InlineData("", "X001", "needs an id")]
    [InlineData("commands", "X001", "id is already used")]
    [InlineData("t", "REPL0123", "reserved for built-in rules")]
    [InlineData("t", "REPL0001", "reserved for built-in rules")]
    [InlineData("t", "9bad", "must be letters and digits")]
    [InlineData("t", "bad code", "must be letters and digits")]
    public void RuleHygiene_RejectsBadIdsAndCodes(string id, string code, string expected) =>
        Assert.Contains(Assert.Throws<RuleConfigurationException>(() => RuleSet.Default.With(new TestRule(id, [code], _ => []))).Errors, e => e.Contains(expected));

    [Fact]
    public void RuleHygiene_RejectsDuplicateCodes_AndRulesWithoutCodes()
    {
        var one = new TestRule("a", ["X001"], _ => []);

        Assert.Contains("code 'X001' is already used by rule 'a'", Assert.Throws<RuleConfigurationException>(() => RuleSet.Default.With(one, new TestRule("b", ["X001"], _ => []))).Errors.Single());
        Assert.Contains("declares no codes", Assert.Throws<RuleConfigurationException>(() => RuleSet.Default.With(new TestRule("c", [], _ => []))).Errors.Single());
        Assert.Contains("already used", Assert.Throws<RuleConfigurationException>(() => RuleSet.Default.With(one).With(new TestRule("b", ["X001"], _ => []))).Errors.Single());
    }

    [Fact]
    public void AThrowingRule_BecomesAViolation_AndOthersStillRun()
    {
        var set = RuleSet.Default.With(new TestRule("bad", ["X001"], _ => throw new InvalidOperationException("kaput")), new TestRule("good", ["X002"], _ => [new Violation("X002", "ok")]));

        var messages = set.Run(Context).Select(v => v.ToString()).ToArray();

        Assert.Contains("REPL : error REPL0900: rule 'bad' failed: InvalidOperationException: kaput", messages);
        Assert.Contains("REPL : error X002: ok", messages);
    }

    [Fact]
    public void ALazyThrowingRule_IsAlsoIsolated() =>
        Assert.Contains("REPL0900", RuleSet.Default.With(new TestRule("lazy", ["X001"], _ => Throwing())).Run(Context).Single().ToString());

    private static IEnumerable<Violation> Throwing()
    {
        yield return new Violation("X001", "first");
        throw new InvalidOperationException("late");
    }

    [Fact]
    public void ReportingAnUndeclaredCode_IsAViolation() =>
        Assert.Equal("REPL : error REPL0901: rule 't' reported undeclared code 'X999': hi",
            RuleSet.Default.With(new TestRule("t", ["X001"], _ => [new Violation("X999", "hi")])).Run(Context).Single().ToString());

    [Fact]
    public void Disabling_DropsThoseCodes_AndUnknownCodesAreAnError()
    {
        var set = RuleSet.Default.With(new TestRule("t", ["X001", "X002"], _ => [new Violation("X001", "a"), new Violation("X002", "b")]));

        Assert.Equal(new[] { "X002" }, set.Run(Context, new HashSet<string> { "X001" }).Select(v => v.Code));
        Assert.Contains("unknown code 'NOPE'", Assert.Throws<RuleConfigurationException>(() => set.Run(Context, new HashSet<string> { "NOPE" })).Errors.Single());
        Assert.Empty(RuleSet.Default.Run(Context, new HashSet<string> { "REPL0002" }));
    }

    [Fact]
    public void RuleEngine_UsesTheGivenRuleSet()
    {
        var set = RuleSet.Default.With(new TestRule("t", ["X001"], _ => [new Violation("X001", "custom")]));

        Assert.Equal("X001", RuleEngine.Run(Graph, rules: set).Single().Code);
        Assert.Empty(RuleEngine.Run(Graph));
    }
}
