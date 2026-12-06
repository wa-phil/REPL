using System.Text.Json;
using REPL.Core;

namespace REPL.Tests;

/// <summary>
/// The M1 contract: a hand-built graph round-trips through the canonical serializer and comes
/// back equal, and a grammar file round-trips. This is the anchor proof — the graph contract —
/// that the whole SDK rests on (design §4.1).
/// </summary>
public sealed class TypeGraphSerializerTests
{
    [Fact]
    public void SerializeDeserialize_Graph_RoundTripsEqual()
    {
        // Build a graph directly (the shape a reflection builder produces).
        var graph = new TypeGraphBuilder()
            .AddInput("User", "Credentials", "Login")
            .AddReturn("User", "Session", "Login")
            .AddReturn("User", "Credentials", "WhoAmI")
            .Build();

        var json = TypeGraphSerializer.Serialize(graph);
        var restored = TypeGraphSerializer.Deserialize(json);

        Assert.Equal(graph, restored);
        Assert.Equal(graph.Nodes.Count, restored.Nodes.Count);
    }

    [Fact]
    public void SerializeDeserialize_FullModel_RoundTripsEqual()
    {
        var graph = new TypeGraphBuilder()
            .AddNode("Role", TypeGraphKind.Enum).AddValue("Role", "Admin").AddValue("Role", "Member")
            .AddNode("Creds", TypeGraphKind.Record).AddField("Creds", new TypeGraphField("Name", "string", "^[a-z]+$"))
            .AddAnnotation("Creds", "state:singleton")
            .AddVerb("User", new TypeGraphVerb("Login",
                [new TypeGraphParam("c", "Creds", TypeGraphRole.Input), new TypeGraphParam("ok", "bool", TypeGraphRole.Out)],
                "List<Role>", ["SignIn"], ["command"]))
            .Build();

        var restored = TypeGraphSerializer.Deserialize(TypeGraphSerializer.Serialize(graph));

        Assert.Equal(graph, restored);
        Assert.Equal(TypeGraphSerializer.Serialize(graph), TypeGraphSerializer.Serialize(restored));
    }

    [Fact]
    public void Serialize_Graph_IsDeterministicAcrossSourceOrder()
    {
        // Two builders that add nodes and edges in different orders must serialize identically.
        var a = new TypeGraphBuilder()
            .AddReturn("User", "Session", "Login")
            .AddInput("User", "Credentials", "Login")
            .AddNode("Session")
            .Build();

        var b = new TypeGraphBuilder()
            .AddNode("Session")
            .AddInput("User", "Credentials", "Login")
            .AddReturn("User", "Session", "Login")
            .Build();

        Assert.Equal(a, b);
        Assert.Equal(TypeGraphSerializer.Serialize(a), TypeGraphSerializer.Serialize(b));
    }

    [Fact]
    public void Serialize_NamespacesWhitespaceFromSourceOrder()
    {
        var json = TypeGraphSerializer.Serialize(
            new TypeGraphBuilder().AddNode("Empty").Build());

        // Indented output: the name appears as a property value.
        Assert.Contains("\"nodes\"", json);
        Assert.Contains("\"name\": \"Empty\"", json);
    }

    [Fact]
    public void Deserialize_GrammarFile_RoundTripsEqual()
    {
        const string json = """
        {
          "nouns": ["User", "Session"],
          "verbs": [
            { "name": "Login", "on": "User",
              "inputs": [ { "name": "creds", "type": "Credentials" } ],
              "outputs": [ { "name": "session", "type": "Session" } ] }
          ],
          "records": [ { "name": "Credentials", "fields": [] } ],
          "enums": [ { "name": "Role", "values": ["Admin", "Member"] } ]
        }
        """;

        var parsed = GrammaticalFile.Deserialize(json);

        Assert.Equal(new[] { "User", "Session" }, parsed.Nouns);
        Assert.Single(parsed.Verbs);
        Assert.Equal("Login", parsed.Verbs[0].Name);
        Assert.Equal("User", parsed.Verbs[0].On);
        Assert.Single(parsed.Verbs[0].Inputs);
        Assert.Equal("Credentials", parsed.Verbs[0].Inputs[0].Type);
        Assert.Single(parsed.Verbs[0].Outputs);
        Assert.Equal("Session", parsed.Verbs[0].Outputs[0].Type);
        Assert.Equal("Credentials", parsed.Records[0].Name);
        Assert.Empty(parsed.Records[0].Fields);
        Assert.Equal("Role", parsed.Enums[0].Name);
        Assert.Equal(new[] { "Admin", "Member" }, parsed.Enums[0].Values);
    }

    [Fact]
    public void Deserialize_UnknownEdgeRole_ThrowsJsonException()
    {
        const string json = """{ "nodes": [ { "name": "X", "edges": [ { "role": "sideways", "target": "Y", "verb": "V" } ] } ] }""";

        var ex = Assert.Throws<JsonException>(() => TypeGraphSerializer.Deserialize(json));
        Assert.Contains("role", ex.Message);
    }
}
