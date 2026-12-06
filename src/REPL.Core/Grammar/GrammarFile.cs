using System.Text.Json;
using System.Text.Json.Serialization;

namespace REPL.Core;

/// <summary>
/// The root of a grammar JSON document: the nouns, verbs, records, and enums that describe a
/// subject. This is the POCO the grammar file (design §6) deserializes into.
///
/// See <see cref="TypeGraphSerializer"/> for how the resulting <see cref="TypeGraph"/> is
/// serialized — that output must be byte-identical whether built from a grammar or from reflection.
/// </summary>
public sealed class GrammaticalFile
{
    [JsonPropertyName("nouns")]
    public string[] Nouns { get; set; } = [];

    [JsonPropertyName("verbs")]
    public GrammarVerb[] Verbs { get; set; } = [];

    [JsonPropertyName("records")]
    public GrammarRecord[] Records { get; set; } = [];

    [JsonPropertyName("enums")]
    public GrammarEnum[] Enums { get; set; } = [];

    /// <summary>Node-level annotations keyed by type name (nouns are bare strings, so they live here).</summary>
    [JsonPropertyName("annotations")]
    public Dictionary<string, string[]> Annotations { get; set; } = new();

    /// <summary>Parses a grammar JSON document.</summary>
    public static GrammaticalFile Deserialize(string json) =>
        JsonSerializer.Deserialize<GrammaticalFile>(json)
        ?? throw new JsonException("Grammar file deserialized to null.");

    /// <summary>Serializes a grammar document back to JSON.</summary>
    public string Serialize() => JsonSerializer.Serialize(this, Canonical);

    // Indented, nulls omitted: stable, diffable output for extracted specs.
    private static readonly JsonSerializerOptions Canonical = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}
