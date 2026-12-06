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
}
