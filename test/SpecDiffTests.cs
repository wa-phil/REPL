using REPL.Core;
using REPL.Tests.Sample;

namespace REPL.Tests;

/// <summary>Step 1b: reflection → grammar extraction and the spec/implementation diff.</summary>
public sealed class SpecDiffTests
{
    private static TypeGraph Reflected() => ReflectionGraphBuilder.Build(typeof(User).Assembly, "REPL.Tests.Sample");

    private static GrammaticalFile Extracted() => GrammarFromGraphBuilder.Build(Reflected());

    [Fact]
    public void GraphToGrammarToGraph_RoundTrips()
    {
        var graph = Reflected();
        Assert.Equal(graph, GrammarGraphBuilder.Build(GrammarFromGraphBuilder.Build(graph)));
    }

    [Fact]
    public void ExtractedGrammar_IsAFixedPoint()
    {
        var first = Extracted();
        var second = GrammarFromGraphBuilder.Build(GrammarGraphBuilder.Build(first));

        Assert.Equal(first.Serialize(), second.Serialize());
        Assert.Equal(first.Serialize(), GrammaticalFile.Deserialize(first.Serialize()).Serialize());
    }

    [Fact]
    public void ExtractedGrammar_IsValid() => Assert.Empty(GrammarValidator.Validate(Extracted()));

    [Fact]
    public void ReflectedGrammarVsImplementation_IsEmpty() =>
        Assert.Empty(GraphDiff.Compare(GrammarGraphBuilder.Build(Extracted()), Reflected()));

    public static TheoryData<string, Action<GrammaticalFile>, DiffChange, string> Mutations => new()
    {
        { "drop field", g => g.Records.Single(r => r.Name == "Credentials").Fields = [], DiffChange.Extra, "Credentials.Token" },
        { "field type", g => g.Records.Single(r => r.Name == "Credentials").Fields[0].Type = "string", DiffChange.Changed, "Credentials.Token" },
        { "add enum value", g => g.Enums[0].Values = [.. g.Enums[0].Values, "Guest"], DiffChange.Missing, "Role" },
        { "drop enum value", g => g.Enums[0].Values = [g.Enums[0].Values[0]], DiffChange.Extra, "Role" },
        { "add alias", g => g.Verbs.Single(v => v.Name == "Login").Aliases = ["SignIn"], DiffChange.Changed, "User.Login(Credentials)" },
        { "rename param", g => g.Verbs.Single(v => v.Name == "Login").Inputs[0].Name = "creds", DiffChange.Changed, "User.Login(Credentials)" },
        { "return type", g => g.Verbs.Single(v => v.Name == "WhoAmI").Outputs[0].Type = "Token", DiffChange.Changed, "User.WhoAmI()" },
        { "param type", g => g.Verbs.Single(v => v.Name == "Login").Inputs[0].Type = "Token", DiffChange.Changed, "User.Login" },
        { "add verb", g => g.Verbs = [.. g.Verbs, new GrammarVerb { Name = "Logout", On = "User" }], DiffChange.Missing, "User.Logout()" },
        { "drop verb", g => g.Verbs = g.Verbs.Where(v => v.Name != "WhoAmI").ToArray(), DiffChange.Extra, "User.WhoAmI()" },
        { "drop noun", g => { g.Nouns = ["Session"]; g.Verbs = g.Verbs.Where(v => v.On != "User").ToArray(); }, DiffChange.Extra, "User" },
        { "add noun", g => g.Nouns = [.. g.Nouns, "Audit"], DiffChange.Missing, "Audit" },
        { "kind", g => { g.Records = g.Records.Where(r => r.Name != "Token").ToArray(); g.Nouns = [.. g.Nouns, "Token"]; }, DiffChange.Changed, "Token" },
    };

    [Theory]
    [MemberData(nameof(Mutations))]
    public void SingleMutation_YieldsExactlyOneEntry(string name, Action<GrammaticalFile> mutate, DiffChange change, string path)
    {
        var spec = Extracted();
        mutate(spec);

        var entry = Assert.Single(GraphDiff.Compare(GrammarGraphBuilder.Build(spec), Reflected()));
        Assert.True(entry.Change == change && entry.Path.StartsWith(path), $"{name}: got {entry}");
    }
}
