using REPL.Core;

namespace REPL.Tests;

/// <summary>
/// M2: the grammar→graph builder. A parsed grammar builds a graph whose structure matches both a
/// hand-built <see cref="TypeGraphBuilder"/> and the canonical serializer's deterministic output.
/// </summary>
public sealed class GrammarGraphBuilderTests
{
    private const string grammarJson = """
    {
      "nouns": ["User", "Session"],
      "verbs": [
        {
          "name": "Login", "aliases": ["SignIn"], "on": "User",
          "inputs": [ { "name": "creds", "type": "Credentials" } ],
          "outputs": [ { "name": "session", "type": "Session", "returns": true } ]
        },
        {
          "name": "WhoAmI", "on": "User",
          "inputs": [],
          "outputs": [ { "name": "result", "type": "Credentials", "returns": true } ]
        },
        {
          "name": "Save", "on": "Session",
          "inputs": [ { "name": "data", "type": "Session" } ],
          "outputs": [
            { "name": "ok", "type": "bool", "out": true },
            { "name": "id", "type": "Token", "returns": true }
          ]
        }
      ],
      "records": [
        { "name": "Credentials", "fields": [ { "name": "Token", "type": "Token" } ] },
        { "name": "Token", "fields": [] }
      ],
      "enums": [ { "name": "Role", "values": [ "Admin", "Member" ] } ]
    }
    """;

    [Fact]
    public void BuildsGraphFromGrammar()
    {
        var graph = GrammarGraphBuilder.Build(GrammaticalFile.Deserialize(grammarJson));

        // User: a single incoming edge (Login's input), two outgoing Return edges (Login's
        // return, WhoAmI's return).
        var user = NotNull(graph.NodeByName("User"));
        Assert.Single(user!.InEdges);
        Assert.Equal(TypeGraphRole.Input, user!.InEdges[0].Role);
        Assert.Equal("Credentials", user!.InEdges[0].Target);
        Assert.Equal("Login", user!.InEdges[0].Verb);
        Assert.Equal(2, user!.OutEdges.Count);
        Assert.All(user!.OutEdges, e => Assert.Equal(TypeGraphRole.Return, e.Role));

        // The Save verb's out param (bool) is a built-in: it carries an edge but no node.
        var session = NotNull(graph.NodeByName("Session"));
        Assert.Equal("bool", session!.OutEdges[0].Target);
        Assert.Null(graph.NodeByName("bool"));

        // Every declared user type is present as a node.
        Assert.NotNull(graph.NodeByName("Credentials"));
        Assert.NotNull(graph.NodeByName("Token"));
        Assert.NotNull(graph.NodeByName("Role"));
    }

    [Fact]
    public void EqualsHandBuilder()
    {
        var fromGrammar = GrammarGraphBuilder.Build(GrammaticalFile.Deserialize(grammarJson));
        var p = (string n, string t) => new TypeGraphParam(n, t, TypeGraphRole.Input);
        var expected = new TypeGraphBuilder()
            .AddNode("User").AddNode("Session").AddNode("Token", TypeGraphKind.Record).AddNode("Role", TypeGraphKind.Enum)
            .AddNode("Credentials", TypeGraphKind.Record)
            .AddField("Credentials", new TypeGraphField("Token", "Token"))
            .AddValue("Role", "Admin").AddValue("Role", "Member")
            .AddVerb("User", new TypeGraphVerb("Login", [p("creds", "Credentials")], "Session", ["SignIn"]))
            .AddVerb("User", new TypeGraphVerb("WhoAmI", [], "Credentials"))
            .AddVerb("Session", new TypeGraphVerb("Save",
                [p("data", "Session"), new TypeGraphParam("ok", "bool", TypeGraphRole.Out)], "Token"))
            .Build();

        Assert.Equal(fromGrammar, expected);
        Assert.Equal(TypeGraphSerializer.Serialize(fromGrammar), TypeGraphSerializer.Serialize(expected));
    }

    private static TypeGraphNode NotNull(TypeGraphNode? node) =>
        node ?? throw new InvalidOperationException("Node was null.");
}
