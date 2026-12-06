using System.Text.Json;
using System.Text.Json.Nodes;

namespace REPL.Core;

/// <summary>Deterministic JSON for a <see cref="TypeGraph"/>; the wire form is what builders must agree on.</summary>
public static class TypeGraphSerializer
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static string Serialize(TypeGraph graph) =>
        new JsonObject
        {
            ["externals"] = Strings(graph.Externals),
            ["nodes"] = new JsonArray(graph.Nodes
                .OrderBy(n => n.Name, StringComparer.Ordinal)
                .Select(n => (JsonNode)SerializeNode(n)).ToArray()),
        }.ToJsonString(Options);

    public static TypeGraph Deserialize(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var nodes = doc.RootElement.TryGetProperty("nodes", out var array)
            ? array.EnumerateArray().Select(DeserializeNode).ToList()
            : [];
        return new TypeGraph(nodes, StringItems(doc.RootElement, "externals").ToArray());
    }

    private static JsonArray Strings(IEnumerable<string> items) =>
        new(items.Select(s => (JsonNode)JsonValue.Create(s)!).ToArray());

    private static JsonObject SerializeNode(TypeGraphNode node) => new()
    {
        ["name"] = node.Name,
        ["kind"] = node.Kind.ToString().ToLowerInvariant(),
        ["annotations"] = Strings(node.Annotations),
        ["fields"] = new JsonArray(node.Fields.Select(f => (JsonNode)SerializeField(f)).ToArray()),
        ["values"] = Strings(node.Values),
        ["verbs"] = new JsonArray(node.Verbs.Select(v => (JsonNode)SerializeVerb(v)).ToArray()),
        ["edges"] = new JsonArray(node.AllEdges
            .OrderBy(e => e, EdgeComparer.Ordinal)
            .Select(e => (JsonNode)SerializeEdge(e)).ToArray()),
    };

    private static JsonObject SerializeField(TypeGraphField f)
    {
        var obj = new JsonObject { ["name"] = f.Name, ["type"] = f.Type };
        if (f.Regex is not null) obj["regex"] = f.Regex;
        if (f.Validator is not null) obj["validator"] = f.Validator;
        if (f.Mutable) obj["mutable"] = true;
        return obj;
    }

    private static JsonObject SerializeVerb(TypeGraphVerb v)
    {
        var obj = new JsonObject
        {
            ["name"] = v.Name,
            ["aliases"] = Strings(v.Aliases),
            ["annotations"] = Strings(v.Annotations),
            ["params"] = new JsonArray(v.Params.Select(p => (JsonNode)new JsonObject
            {
                ["name"] = p.Name, ["type"] = p.Type, ["role"] = RoleName(p.Role),
            }).ToArray()),
        };
        if (v.ReturnType is not null) obj["returns"] = v.ReturnType;
        return obj;
    }

    private static JsonObject SerializeEdge(TypeGraphEdge edge) => new()
    {
        ["role"] = RoleName(edge.Role),
        ["target"] = edge.Target,
        ["verb"] = edge.Verb,
    };

    private static string Required(JsonElement element, string property, string what) =>
        element.TryGetProperty(property, out var p) && p.GetString() is { } value
            ? value
            : throw new JsonException($"{what} is missing a string \"{property}\".");

    private static IEnumerable<JsonElement> Items(JsonElement element, string property) =>
        element.TryGetProperty(property, out var p) ? p.EnumerateArray() : [];

    private static IEnumerable<string> StringItems(JsonElement element, string property) =>
        Items(element, property).Select(i => i.GetString()!);

    private static TypeGraphEdge DeserializeEdge(JsonElement e) =>
        new(RoleFromName(Required(e, "role", "Edge")), Required(e, "verb", "Edge"), Required(e, "target", "Edge"));

    private static TypeGraphVerb DeserializeVerb(JsonElement v) =>
        new(Required(v, "name", "Verb"),
            Items(v, "params").Select(p => new TypeGraphParam(
                Required(p, "name", "Param"), Required(p, "type", "Param"), RoleFromName(Required(p, "role", "Param")))),
            v.TryGetProperty("returns", out var r) ? r.GetString() : null,
            StringItems(v, "aliases"),
            StringItems(v, "annotations"));

    private static TypeGraphNode DeserializeNode(JsonElement element)
    {
        var edges = Items(element, "edges").Select(DeserializeEdge).ToArray();
        var kind = element.TryGetProperty("kind", out var k)
            ? Enum.Parse<TypeGraphKind>(k.GetString()!, ignoreCase: true)
            : TypeGraphKind.Noun;
        return new TypeGraphNode(
            Required(element, "name", "Node"),
            edges.Where(e => e.Role == TypeGraphRole.Input).ToArray(),
            edges.Where(e => e.Role != TypeGraphRole.Input).ToArray(),
            kind,
            StringItems(element, "annotations"),
            Items(element, "fields").Select(f => new TypeGraphField(
                Required(f, "name", "Field"), Required(f, "type", "Field"),
                f.TryGetProperty("regex", out var rx) ? rx.GetString() : null,
                f.TryGetProperty("validator", out var val) ? val.GetString() : null,
                f.TryGetProperty("mutable", out var mut) && mut.GetBoolean())),
            StringItems(element, "values"),
            Items(element, "verbs").Select(DeserializeVerb));
    }

    private static string RoleName(TypeGraphRole role) => role switch
    {
        TypeGraphRole.Input => "input",
        TypeGraphRole.Return => "return",
        TypeGraphRole.Out => "out",
        _ => throw new ArgumentOutOfRangeException(nameof(role)),
    };

    private static TypeGraphRole RoleFromName(string name) => name switch
    {
        "input" => TypeGraphRole.Input,
        "return" => TypeGraphRole.Return,
        "out" => TypeGraphRole.Out,
        _ => throw new JsonException($"Unknown edge role \"{name}\"."),
    };
}
