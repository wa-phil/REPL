using REPL.Core;
using REPL.Tests.Attributed;

namespace REPL.Tests;

/// <summary>Step 2: attribute-driven reflection over overloads, generics, statics, properties and annotations.</summary>
public sealed class ReflectionAttributeTests
{
    private const string Spec = """
    {
      "nouns": ["Settings", "Wizard"],
      "annotations": {
        "Settings": ["state:singleton"],
        "Wizard": ["flow-start:signup", "state:flow:signup", "state:flow:reset"]
      },
      "enums": [ { "name": "Level", "values": ["Low", "High"] } ],
      "records": [ { "name": "Account", "fields": [
        { "name": "Name", "type": "string", "regex": "^[a-z]+$" },
        { "name": "Age", "type": "int", "validator": "Rules.Check" },
        { "name": "Levels", "type": "List<Level>" },
        { "name": "Maybe", "type": "int?" },
        { "name": "Tags", "type": "string[]" } ] } ],
      "verbs": [
        { "name": "Begin", "on": "Wizard", "annotations": ["command", "flow-start:signup"],
          "inputs": [ { "name": "name", "type": "string" } ],
          "outputs": [ { "name": "result", "type": "Account", "returns": true } ] },
        { "name": "Run", "on": "Wizard", "aliases": ["Go", "Execute"],
          "inputs": [ { "name": "x", "type": "int" } ],
          "outputs": [ { "name": "result", "type": "int", "returns": true } ] },
        { "name": "Run", "on": "Wizard",
          "inputs": [ { "name": "x", "type": "string" } ],
          "outputs": [ { "name": "result", "type": "int", "returns": true } ] },
        { "name": "Create", "on": "Wizard", "annotations": ["static"],
          "outputs": [ { "name": "result", "type": "Wizard", "returns": true } ] },
        { "name": "Try", "on": "Wizard", "annotations": ["flow-tail:signup"],
          "inputs": [ { "name": "map", "type": "Dictionary<string,int>" } ],
          "outputs": [ { "name": "result", "type": "bool", "returns": true }, { "name": "level", "type": "Level", "out": true } ] }
      ]
    }
    """;

    private static TypeGraph Reflected() => ReflectionGraphBuilder.Build(typeof(Wizard).Assembly, "REPL.Tests.Attributed");

    [Fact]
    public void EqualsExplicitGrammar()
    {
        var expected = GrammarGraphBuilder.Build(GrammaticalFile.Deserialize(Spec));

        Assert.Empty(GraphDiff.Compare(expected, Reflected()));
        Assert.Equal(expected, Reflected());
    }

    [Fact]
    public void OnlyNodeAttributedTypes_BecomeNodes()
    {
        var names = Reflected().Nodes.Select(n => n.Name);

        Assert.Equal(new[] { "Account", "Level", "Settings", "Wizard" }, names);
    }

    [Fact]
    public void Overloads_AreDistinctVerbs() =>
        Assert.Equal(new[] { "Run(int)", "Run(string)" },
            Reflected().NodeByName("Wizard")!.Verbs.Where(v => v.Name == "Run").Select(v => v.Signature));

    [Fact]
    public void UnattributedMethodsAndProperties_AreNotVerbs() =>
        Assert.DoesNotContain(Reflected().NodeByName("Wizard")!.Verbs, v => v.Name is "NotAVerb" or "get_Property" or "set_Property");

    [Fact]
    public void StaticVerb_IsAnnotatedStatic() =>
        Assert.Contains("static", Reflected().NodeByName("Wizard")!.Verbs.Single(v => v.Name == "Create").Annotations);

    [Fact]
    public void NamespaceFilter_ExcludesOtherNamespaces() =>
        Assert.Empty(ReflectionGraphBuilder.Build(typeof(Wizard).Assembly, "Nowhere").Nodes);

    [Fact]
    public void NoFilter_IncludesEveryNodeAttributedType() =>
        Assert.True(ReflectionGraphBuilder.Build(typeof(Wizard).Assembly).Nodes.Count > Reflected().Nodes.Count);
}
