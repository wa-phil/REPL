using System.Reflection;
using REPL.Core;

// The compiled sample subject lives here; the reflection builder (M3) reflects over this assembly.
using REPL.Tests.Sample;

namespace REPL.Tests;

/// <summary>
/// M3: the reflection→graph builder. Reflecting over the sample subject's assembly builds a graph
/// structurally identical to the grammar-built graph over the same subject — the earliest proof
/// that the two paths converge on one canonical graph (design §4.1, plan M3).
/// </summary>
public sealed class ReflectionGraphBuilderTests
{
    private const string SubjectNamespace = "REPL.Tests.Sample";

    private const string grammarJson = """
    {
      "nouns": ["User", "Session"],
      "verbs": [
        {
          "name": "Login", "on": "User",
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
        { "name": "Credentials", "fields": [] },
        { "name": "Session", "fields": [] },
        { "name": "Token", "fields": [] }
      ],
      "enums": [ { "name": "Role", "values": [ "Admin", "Member" ] } ]
    }
    """;

    [Fact]
    public void BuildsGraphFromReflection()
    {
        var graph = ReflectionGraphBuilder.Build(typeof(User).Assembly, SubjectNamespace);

        // The verbs are reflected off the subject: User has the Login/WhoAmI edges, Session the
        // Save edges (the out bool carries an edge but the built-in is not a node).
        var user = graph.NodeByName("User");
        Assert.NotNull(user);
        Assert.Equal(2, user!.OutEdges.Count);
        Assert.All(user.OutEdges, e => Assert.Equal(TypeGraphRole.Return, e.Role));

        var session = graph.NodeByName("Session");
        Assert.NotNull(session);
        Assert.Equal("bool", session!.OutEdges.FirstOrDefault(e => e.Role == TypeGraphRole.Out)!.Target);
        Assert.Null(graph.NodeByName("bool"));

        // Every declared user type is a node; the built-in is not.
        Assert.NotNull(graph.NodeByName("Credentials"));
        Assert.NotNull(graph.NodeByName("Token"));
        Assert.NotNull(graph.NodeByName("Role"));
    }

    [Fact]
    public void EqualsGrammarBuilt()
    {
        var fromReflection = ReflectionGraphBuilder.Build(typeof(User).Assembly, SubjectNamespace);
        var fromGrammar = GrammarGraphBuilder.Build(GrammaticalFile.Deserialize(grammarJson));

        Assert.Equal(fromGrammar, fromReflection);
        Assert.Equal(
            TypeGraphSerializer.Serialize(fromGrammar),
            TypeGraphSerializer.Serialize(fromReflection));
    }
}
