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
        var root = new JsonObject { ["nodes"] = new JsonArray() };
        var nodes = (root["nodes"] as JsonArray)!;

        foreach (var node in graph.Nodes.OrderBy(n => n.Name, StringComparer.Ordinal))
            nodes.Add(SerializeNode(node));

        return root.ToJsonString(Options);
    }

    /// <summary>Parses a graph from JSON produced by <see cref="Serialize"/>.</summary>
    public static TypeGraph Deserialize(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var nodes = new List<TypeGraphNode>();
        if (doc.RootElement.TryGetProperty("nodes", out var edgesElement))
        {
            foreach (var nodeElement in edgesElement.EnumerateArray())
                nodes.Add(DeserializeNode(nodeElement));
        }
        return new TypeGraph(nodes);
    }

    private static JsonObject SerializeNode(TypeGraphNode node)
    {
        var obj = new JsonObject
        {
            ["name"] = node.Name,
            ["edges"] = new JsonArray(),
        };
        var edges = (obj["edges"] as JsonArray)!;
        foreach (var edge in node.AllEdges.OrderBy(e => e, EdgeComparer.Ordinal))
            edges.Add(SerializeEdge(edge));
        return obj;
    }

    private static JsonObject SerializeEdge(TypeGraphEdge edge) => new()
    {
        ["role"] = RoleName(edge.Role),
        ["target"] = edge.Target,
        ["verb"] = edge.Verb,
    };

    private static TypeGraphNode DeserializeNode(JsonElement element)
    {
        var name = element.GetProperty("name").GetString()
            ?? throw new JsonException("Node is missing a string \"name\".");

        var incoming = new List<TypeGraphEdge>();
        var outgoing = new List<TypeGraphEdge>();
        if (element.TryGetProperty("edges", out var edgesElement))
        {
            foreach (var e in edgesElement.EnumerateArray())
            {
                var role = RoleFromName(e.GetProperty("role").GetString()
                    ?? throw new JsonException("Edge is missing a string \"role\"."));
                var target = e.GetProperty("target").GetString()
                    ?? throw new JsonException("Edge is missing a string \"target\".");
                var verb = e.GetProperty("verb").GetString()
                    ?? throw new JsonException("Edge is missing a string \"verb\".");
                if (role == TypeGraphRole.Input)
                    incoming.Add(new TypeGraphEdge(role, verb, target));
                else
                    outgoing.Add(new TypeGraphEdge(role, verb, target));
            }
        }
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
