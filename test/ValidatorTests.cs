using REPL.Core;
using REPL.Tests.Attributed;

namespace REPL.Tests;

/// <summary>Step 4: each validator has a passing fixture, failing fixtures, and golden error text.</summary>
public sealed class ValidatorTests
{
    private static TypeGraph G(string json) => GrammarGraphBuilder.Build(GrammaticalFile.Deserialize(json));

    private static string[] Errors(TypeGraph actual, TypeGraph? spec = null) =>
        RuleEngine.Run(actual, spec, typeof(Rules).Assembly).Select(v => v.ToString()).ToArray();

    // Start --Begin--> Mid --Next--> End, as flow "signup" from node Start to node End.
    private const string Chain = """
    { "nouns": ["Start", "Mid", "End"],
      "annotations": { "Start": ["flow-start:signup"], "End": ["flow-tail:signup"] },
      "verbs": [
        { "name": "Begin", "on": "Start", "outputs": [ { "name": "r", "type": "Mid", "returns": true } ] },
        { "name": "Next", "on": "Mid", "outputs": [ { "name": "r", "type": "End", "returns": true } ] } ] }
    """;

    [Fact]
    public void Flow_Complete_Passes() => Assert.Empty(Errors(G(Chain)));

    [Fact]
    public void Flow_MissingMethod_NamesIt() =>
        Assert.Equal(
            ["REPL : error REPL0100: flow 'signup': incomplete implementation; missing, head to tail: method Mid.Next()"],
            Errors(G(Chain.Replace("""{ "name": "Next", "on": "Mid", "outputs": [ { "name": "r", "type": "End", "returns": true } ] }""", """{ "name": "Other", "on": "Mid" }""")), G(Chain)));

    [Fact]
    public void Flow_MissingTypeAndMethods_AreListedHeadToTail() =>
        Assert.Equal(
            ["REPL : error REPL0100: flow 'signup': incomplete implementation; missing, head to tail: method Start.Begin(), type Mid, method Mid.Next()"],
            Errors(G("""{ "nouns": ["Start", "End"], "annotations": { "Start": ["flow-start:signup"], "End": ["flow-tail:signup"] } }"""), G(Chain)));

    [Fact]
    public void Flow_Unreachable_IsReported() =>
        Assert.Equal(
            ["REPL : error REPL0101: flow 'f': tail End is not reachable from head Start"],
            Errors(G("""{ "nouns": ["Start", "End"], "annotations": { "Start": ["flow-start:f"], "End": ["flow-tail:f"] } }""")));

    [Fact]
    public void Flow_TailWithoutHead_IsReported() =>
        Assert.Equal(
            ["REPL : error REPL0102: flow 'f': has a tail but no head"],
            Errors(G("""{ "nouns": ["End"], "annotations": { "End": ["flow-tail:f"] } }""")));

    [Fact]
    public void Flow_TakesTheShortestRoute_AndTerminatesOnCycles()
    {
        // Start -> A -> End (short) and Start -> B -> C -> End (long); A -> Start closes a cycle.
        var spec = G("""
        { "nouns": ["Start", "A", "B", "C", "End"],
          "annotations": { "Start": ["flow-start:f"], "End": ["flow-tail:f"] },
          "verbs": [
            { "name": "ToA", "on": "Start", "outputs": [ { "name": "r", "type": "A", "returns": true } ] },
            { "name": "ToB", "on": "Start", "outputs": [ { "name": "r", "type": "B", "returns": true } ] },
            { "name": "BToC", "on": "B", "outputs": [ { "name": "r", "type": "C", "returns": true } ] },
            { "name": "CToEnd", "on": "C", "outputs": [ { "name": "r", "type": "End", "returns": true } ] },
            { "name": "Back", "on": "A", "outputs": [ { "name": "r", "type": "Start", "returns": true } ] },
            { "name": "AToEnd", "on": "A", "outputs": [ { "name": "r", "type": "End", "returns": true } ] } ] }
        """);
        var path = Assert.Single(Assert.Single(FlowAnalysis.Analyze(spec)).Paths);

        Assert.Equal(new[] { "Start", "A", "End" }, path.Nodes);
        Assert.Empty(Errors(spec));
    }

    [Fact]
    public void Flow_VerbHeadAndVerbTail_RequireThoseMethods()
    {
        var spec = G("""
        { "nouns": ["Start", "End"],
          "verbs": [
            { "name": "Open", "on": "Start", "annotations": ["flow-start:f"], "outputs": [ { "name": "r", "type": "End", "returns": true } ] },
            { "name": "Close", "on": "End", "annotations": ["flow-tail:f"] } ] }
        """);
        var items = Assert.Single(Assert.Single(FlowAnalysis.Analyze(spec)).Paths).Items.Select(i => i.ToString());

        Assert.Equal(new[] { "type Start", "method Start.Open()", "type End", "method End.Close()" }, items);
        Assert.Equal(
            ["REPL : error REPL0100: flow 'f': incomplete implementation; missing, head to tail: method End.Close()"],
            Errors(G("""{ "nouns": ["Start", "End"], "verbs": [ { "name": "Open", "on": "Start", "annotations": ["flow-start:f"], "outputs": [ { "name": "r", "type": "End", "returns": true } ] } ] }"""), spec));
    }

    [Fact]
    public void Flow_MultipleTails_AreEachChecked()
    {
        var spec = G("""
        { "nouns": ["S", "T1", "T2"],
          "annotations": { "S": ["flow-start:f"], "T1": ["flow-tail:f"], "T2": ["flow-tail:f"] },
          "verbs": [
            { "name": "A", "on": "S", "outputs": [ { "name": "r", "type": "T1", "returns": true } ] },
            { "name": "B", "on": "S", "outputs": [ { "name": "r", "type": "T2", "returns": true } ] } ] }
        """);

        Assert.Equal(2, Assert.Single(FlowAnalysis.Analyze(spec)).Paths.Count);
        Assert.Empty(Errors(spec));
    }

    private const string TwoFlows = """
    { "nouns": ["S", "E", "R", "F"],
      "records": [ { "name": "Ctx", "fields": [ { "name": "Id", "type": "int" } ] } ],
      "annotations": { "S": ["flow-start:signup"], "E": ["flow-tail:signup"], "R": ["flow-start:reset"], "F": ["flow-tail:reset"], "Ctx": ["state:flow:signup", "state:flow:reset"] },
      "verbs": [
        { "name": "Go", "on": "S", "inputs": [ { "name": "ctx", "type": "Ctx" } ], "outputs": [ { "name": "r", "type": "E", "returns": true } ] },
        { "name": "Go", "on": "R", "inputs": [ { "name": "ctx", "type": "Ctx" } ], "outputs": [ { "name": "r", "type": "F", "returns": true } ] } ] }
    """;

    [Fact]
    public void State_NamingEveryFlow_Passes() => Assert.Empty(Errors(G(TwoFlows)));

    [Fact]
    public void State_NotNamingAFlow_IsReported() =>
        Assert.Equal(
            ["REPL : error REPL0201: Ctx: incorrect state specification; participates in flow 'reset' but does not name it (names: signup)"],
            Errors(G(TwoFlows.Replace(CtxAnnotations, "\"Ctx\": [\"state:flow:signup\"]"))));

    private const string CtxAnnotations = "\"Ctx\": [\"state:flow:signup\", \"state:flow:reset\"]";

    [Fact]
    public void State_SingletonAndFlowContext_AreExclusive() =>
        Assert.Contains(
            "REPL : error REPL0200: Ctx: incorrect state specification; a node cannot be both singleton and flow-context",
            Errors(G(TwoFlows.Replace(CtxAnnotations, "\"Ctx\": [\"state:flow:signup\", \"state:flow:reset\", \"state:singleton\"]"))));

    [Fact]
    public void State_UnknownFlow_IsReported() =>
        Assert.Contains(
            "REPL : error REPL0202: Ctx: incorrect state specification; names unknown flow 'nope'",
            Errors(G(TwoFlows.Replace(CtxAnnotations, "\"Ctx\": [\"state:flow:signup\", \"state:flow:reset\", \"state:flow:nope\"]"))));

    [Fact]
    public void State_FlowContextNoun_MustBeRecord() =>
        Assert.Equal(
            ["REPL : error REPL0203: S: flow-context state must be an immutable record"],
            Errors(G(TwoFlows.Replace("\"S\": [\"flow-start:signup\"", "\"S\": [\"flow-start:signup\", \"state:flow:signup\", \"state:flow:reset\""))));

    [Fact]
    public void State_MutableField_IsReported() =>
        Assert.Equal(
            ["REPL : error REPL0204: Ctx.Id: flow-context state must be immutable; field has a public setter (use init)"],
            Errors(G(TwoFlows.Replace("\"type\": \"int\" }", "\"type\": \"int\", \"mutable\": true }"))));

    [Fact]
    public void State_SingletonMayBeAnything() =>
        Assert.Empty(Errors(G("""{ "nouns": ["Cfg"], "annotations": { "Cfg": ["state:singleton"] } }""")));

    [Fact]
    public void Commands_UnknownType_IsReported() =>
        Assert.Equal(
            ["REPL : error REPL0001: A.V(x): type 'Nope' is not a [Node], built-in or library type"],
            Errors(new TypeGraphBuilder().AddNode("A")
                .AddVerb("A", new TypeGraphVerb("V", [new TypeGraphParam("x", "Nope", TypeGraphRole.Input)])).Build()));

    [Fact]
    public void Commands_CollectionOfNodes_IsFine() =>
        Assert.Empty(Errors(new TypeGraphBuilder().AddNode("A").AddNode("B")
            .AddVerb("A", new TypeGraphVerb("V", [new TypeGraphParam("x", "List<B>", TypeGraphRole.Input)], "B[]")).Build()));

    [Fact]
    public void Commands_AmbiguousAlias_IsReported() =>
        Assert.Equal(
            ["REPL : error REPL0002: A: alias 'Go' is ambiguous (used by V1(), V2())"],
            Errors(new TypeGraphBuilder().AddNode("A")
                .AddVerb("A", new TypeGraphVerb("V1", aliases: ["Go"]))
                .AddVerb("A", new TypeGraphVerb("V2", aliases: ["Go"])).Build()));

    private static string Form(string field) =>
        $$"""{ "records": [ { "name": "R", "fields": [ {{field}} ] } ] }""";

    [Fact]
    public void Forms_ValidRegexAndValidator_Pass() =>
        Assert.Empty(Errors(G(Form("""{ "name": "A", "type": "int", "validator": "Rules.Check" }, { "name": "B", "type": "string", "regex": "^[a-z]+$" }"""))));

    [Fact]
    public void Forms_BadRegex_IsReported() =>
        Assert.Equal(
            ["REPL : error REPL0300: R.A: regex constraint '(' is not a valid regular expression"],
            Errors(G(Form("""{ "name": "A", "type": "string", "regex": "(" }"""))));

    [Fact]
    public void Forms_RegexOnNonString_IsReported() =>
        Assert.Equal(
            ["REPL : error REPL0301: R.A: regex constraint requires a string field, not 'int'"],
            Errors(G(Form("""{ "name": "A", "type": "int", "regex": "^1$" }"""))));

    [Fact]
    public void Forms_MissingValidatorMethod_IsReported() =>
        Assert.Equal(
            ["REPL : error REPL0302: R.A: semantic validator 'Rules.Nope' not found (needs a public static method)"],
            Errors(G(Form("""{ "name": "A", "type": "int", "validator": "Rules.Nope" }"""))));

    [Fact]
    public void Forms_ValidatorWithWrongSignature_IsReported() =>
        Assert.Equal(
            ["REPL : error REPL0303: R.A: semantic validator 'Rules.Check' must have the signature bool Check(string)"],
            Errors(G(Form("""{ "name": "A", "type": "string", "validator": "Rules.Check" }"""))));

    [Fact]
    public void Reflection_DistinguishesMutableFromInitOnly()
    {
        var fields = ReflectionGraphBuilder.Build(typeof(Mutable.Loose).Assembly, "REPL.Tests.Mutable").NodeByName("Loose")!.Fields;

        Assert.True(fields.Single(f => f.Name == "Counter").Mutable);
        Assert.False(fields.Single(f => f.Name == "Frozen").Mutable);
    }
}
