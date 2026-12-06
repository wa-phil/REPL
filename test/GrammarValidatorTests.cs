using REPL.Core;

namespace REPL.Tests;

public sealed class GrammarValidatorTests
{
    private static IReadOnlyList<string> Errors(string json) =>
        GrammarValidator.Validate(GrammaticalFile.Deserialize(json));

    [Fact]
    public void SampleGrammar_IsValid() =>
        Assert.Empty(Errors(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "samples", "login.json"))));

    [Theory]
    [InlineData("""{ "nouns": ["A"], "records": [ { "name": "A", "fields": [] } ] }""", "declared more than once")]
    [InlineData("""{ "nouns": ["A"], "verbs": [ { "name": "V", "on": "B" } ] }""", "receiver 'B'")]
    [InlineData("""{ "nouns": ["A"], "verbs": [ { "name": "V", "on": "A", "inputs": [ { "name": "x", "type": "Nope" } ] } ] }""", "unknown type 'Nope'")]
    [InlineData("""{ "nouns": ["A"], "verbs": [ { "name": "V", "on": "A", "outputs": [ { "name": "x", "type": "int" } ] } ] }""", "must set returns or out")]
    [InlineData("""{ "nouns": ["A"], "verbs": [ { "name": "V", "on": "A", "outputs": [ { "name": "x", "type": "int", "returns": true, "out": true } ] } ] }""", "both returns and out")]
    [InlineData("""{ "nouns": ["A"], "verbs": [ { "name": "V", "on": "A" }, { "name": "V", "on": "A" } ] }""", "declared more than once")]
    [InlineData("""{ "nouns": ["A"], "verbs": [ { "name": "V", "aliases": ["W"], "on": "A" }, { "name": "W", "on": "A" } ] }""", "collides")]
    [InlineData("""{ "enums": [ { "name": "E", "values": ["x", "x"] } ] }""", "value 'x'")]
    [InlineData("""{ "nouns": ["A"], "annotations": { "Z": ["x"] } }""", "unknown type 'Z'")]
    public void Violation_IsReported(string json, string expected) =>
        Assert.Contains(Errors(json), e => e.Contains(expected));

    [Fact]
    public void GenericAndArrayTypes_ResolveTheirElements() =>
        Assert.Empty(Errors("""{ "nouns": ["A"], "records": [ { "name": "R", "fields": [ { "name": "xs", "type": "List<A>" }, { "name": "ys", "type": "A[]" }, { "name": "z", "type": "int?" } ] } ] }"""));

    [Fact]
    public void Build_InvalidGrammar_ThrowsWithAllErrors()
    {
        var ex = Assert.Throws<GrammarException>(() =>
            GrammarGraphBuilder.Build(GrammaticalFile.Deserialize("""{ "nouns": ["A", "A"], "verbs": [ { "name": "V", "on": "B" } ] }""")));
        Assert.Equal(2, ex.Errors.Count);
    }

    [Theory]
    [InlineData("string?")]
    [InlineData("List<int>?")]
    [InlineData("int[]?")]
    [InlineData("List<string?>")]
    [InlineData("Token?")]
    public void NullableReferenceTypes_AreAccepted(string type) =>
        Assert.Empty(Errors($$"""{ "records": [ { "name": "Token", "fields": [] }, { "name": "R", "fields": [ { "name": "F", "type": "{{type}}" } ] } ] }"""));

    [Fact]
    public void OverloadsDifferingOnlyInReferenceNullability_AreTheSameVerb() =>
        Assert.Contains(Errors("""{ "nouns": ["A"], "records": [ { "name": "T", "fields": [] } ], "verbs": [ { "name": "V", "on": "A", "inputs": [ { "name": "x", "type": "T" } ] }, { "name": "V", "on": "A", "inputs": [ { "name": "x", "type": "T?" } ] } ] }"""),
            e => e.Contains("declared more than once"));

    [Theory]
    [InlineData("int?")]
    [InlineData("E?")]
    [InlineData("DateTime?")]
    [InlineData("List<int?>")]
    [InlineData("Dictionary<string, int?>")]
    public void NullableValueTypes_AreAccepted(string type) =>
        Assert.Empty(Errors($$"""{ "enums": [ { "name": "E", "values": ["a"] } ], "records": [ { "name": "R", "fields": [ { "name": "F", "type": "{{type}}" } ] } ] }"""));

    [Fact]
    public void WhitespaceInTypeStrings_IsNormalisedInTheGraph()
    {
        var graph = GrammarGraphBuilder.Build(GrammaticalFile.Deserialize("""{ "records": [ { "name": "R", "fields": [ { "name": "F", "type": "Dictionary< string , int >" } ] } ] }"""));

        Assert.Equal("Dictionary<string,int>", graph.NodeByName("R")!.Fields.Single().Type);
    }

    [Theory]
    [InlineData("""[ { "name": "a", "type": "int", "position": 1 } ]""", """[ { "name": "r", "type": "int", "returns": true }, { "name": "b", "type": "int", "out": true, "position": 1 } ]""")]
    [InlineData("""[ { "name": "a", "type": "int", "position": 0 } ]""", """[ { "name": "b", "type": "int", "out": true } ]""")]
    public void BadParameterPositions_AreRejected(string inputs, string outputs) =>
        Assert.Contains(Errors($$"""{ "nouns": ["A"], "verbs": [ { "name": "V", "on": "A", "inputs": {{inputs}}, "outputs": {{outputs}} } ] }"""),
            e => e.Contains("parameter positions"));

    [Fact]
    public void ExternalsDeclaredInTheGrammar_Resolve() =>
        Assert.Empty(Errors("""{ "externals": ["HttpClient"], "nouns": ["A"], "verbs": [ { "name": "V", "on": "A", "inputs": [ { "name": "c", "type": "HttpClient" } ] } ] }"""));
}
