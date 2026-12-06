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
          "inputs": [ { "name": "credentials", "type": "Credentials" } ],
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

    // Each mutation of the spec must make the graphs differ: the equivalence proof has teeth.
    [Theory]
    [InlineData("\"fields\": [ { \"name\": \"Token\", \"type\": \"Token\" } ]", "\"fields\": []")]
    [InlineData("\"fields\": [ { \"name\": \"Token\", \"type\": \"Token\" } ]", "\"fields\": [ { \"name\": \"Token\", \"type\": \"string\" } ]")]
    [InlineData("\"Admin\", \"Member\"", "\"Admin\", \"Guest\"")]
    [InlineData("\"name\": \"Login\", \"on\": \"User\"", "\"name\": \"Login\", \"aliases\": [\"SignIn\"], \"on\": \"User\"")]
    [InlineData("\"name\": \"credentials\"", "\"name\": \"creds\"")]
    [InlineData("\"name\": \"ok\"", "\"name\": \"success\"")]
    public void DiffersWhenSpecIsMutated(string from, string to)
    {
        Assert.Contains(from, grammarJson);
        var fromReflection = ReflectionGraphBuilder.Build(typeof(User).Assembly, SubjectNamespace);
        var mutated = GrammarGraphBuilder.Build(GrammaticalFile.Deserialize(grammarJson.Replace(from, to)));

        Assert.NotEqual(mutated, fromReflection);
    }

    [Fact]
    public void ReflectsNodeKinds()
    {
        var graph = ReflectionGraphBuilder.Build(typeof(User).Assembly, SubjectNamespace);

        Assert.Equal(TypeGraphKind.Noun, graph.NodeByName("User")!.Kind);
        Assert.Equal(TypeGraphKind.Record, graph.NodeByName("Credentials")!.Kind);
        Assert.Equal(TypeGraphKind.Enum, graph.NodeByName("Role")!.Kind);
        Assert.Equal(new[] { "Admin", "Member" }, graph.NodeByName("Role")!.Values);
        Assert.Equal("Token", graph.NodeByName("Credentials")!.Fields.Single().Type);
    }
}
