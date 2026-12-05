using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace REPL.Core;

/// <summary>
/// Deterministic (de)serialization for <see cref="TypeGraph"/>.
///
/// Determinism is a hard requirement: the grammar-built and reflection-built graphs must serialize
/// to byte-identical JSON so they can be diffed across builds and compared for equality. Sorting is
/// applied to nodes, to edges within each node, and to object keys, so the output is stable regardless
/// of source ordering.
/// </summary>
public static class TypeGraphSerializer
{
    // role values on the wire, kept lowercase for a clean, diffable schema.
    private const string RoleInput = "input";
    private const string RoleReturn = "return";
    private const string RoleOut = "out";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
    };

    /// <summary>Serializes a graph to deterministic JSON.</summary>
    public static string Serialize(TypeGraph graph)
    {
        var root = new JsonObject
        {
            ["nodes"] = new JsonArray(
                graph.Nodes.OrderBy(n => n.Name, StringComparer.Ordinal)
                    .Select(SerializeNode).ToArray()),
        };
        return root.ToJsonString(Options);
    }

    /// <summary>Parses a graph from JSON produced by <see cref="Serialize"/>.</summary>
    public static TypeGraph Deserialize(string json)
    {
        using var doc = JsonDocument.Parse(json);
        List<TypeGraphNode> nodes = new();
        if (doc.RootElement.TryGetProperty("nodes", out var edgesElement))
            nodes = edgesElement.EnumerateArray().Select(DeserializeNode).ToList();
        return new TypeGraph(nodes);
    }

    private static JsonObject SerializeNode(TypeGraphNode node)
    {
        var obj = new JsonObject
        {
            ["name"] = node.Name,
            ["edges"] = new JsonArray(node.AllEdges
                .OrderBy(e => e, EdgeComparer.Ordinal)
                .Select(SerializeEdge).ToArray()),
        };
        return obj;
    }

    private static JsonObject SerializeEdge(TypeGraphEdge edge) => new()
    {
        ["role"] = RoleName(edge.Role),
        ["target"] = edge.Target,
        ["verb"] = edge.Verb,
    };

    private static TypeGraphEdge DeserializeEdge(JsonElement element)
    {
        var role = RoleFromName(element.GetProperty("role").GetString()
            ?? throw new JsonException("Edge is missing a string \"role\"."));
        var target = element.GetProperty("target").GetString()
            ?? throw new JsonException("Edge is missing a string \"target\".");
        var verb = element.GetProperty("verb").GetString()
            ?? throw new JsonException("Edge is missing a string \"verb\".");
        return new TypeGraphEdge(role, verb, target);
    }

    private static TypeGraphNode DeserializeNode(JsonElement element)
    {
        var name = element.GetProperty("name").GetString()
            ?? throw new JsonException("Node is missing a string \"name\".");

        var incoming = element.TryGetProperty("edges", out var edgesElement)
            ? edgesElement.EnumerateArray().Select(DeserializeEdge)
                .Where(e => e.Role == TypeGraphRole.Input).ToArray()
            : Array.Empty<TypeGraphEdge>();
        var outgoing = element.TryGetProperty("edges", out var edgesElement2)
            ? edgesElement2.EnumerateArray().Select(DeserializeEdge)
                .Where(e => e.Role != TypeGraphRole.Input).ToArray()
            : Array.Empty<TypeGraphEdge>();
        return new TypeGraphNode(name, incoming, outgoing);
    }

    private static string RoleName(TypeGraphRole role) => role switch
    {
        TypeGraphRole.Input => RoleInput,
        TypeGraphRole.Return => RoleReturn,
        TypeGraphRole.Out => RoleOut,
        _ => throw new ArgumentOutOfRangeException(nameof(role)),
    };

    private static TypeGraphRole RoleFromName(string name) => name switch
    {
        RoleInput => TypeGraphRole.Input,
        RoleReturn => TypeGraphRole.Return,
        RoleOut => TypeGraphRole.Out,
        _ => throw new JsonException($"Unknown edge role \"{name}\"."),
    };

    private sealed class EdgeComparer : IComparer<TypeGraphEdge>
    {
        public static readonly EdgeComparer Ordinal = new();

        public int Compare(TypeGraphEdge? x, TypeGraphEdge? y)
        {
            if (x is null) return y is null ? 0 : -1;
            if (y is null) return 1;
            var roleCmp = x.Role.ToString().CompareTo(y.Role.ToString());
            if (roleCmp != 0) return roleCmp;
            var verbCmp = x.Verb.CompareTo(y.Verb);
            if (verbCmp != 0) return verbCmp;
            return x.Target.CompareTo(y.Target);
        }
    }
}
