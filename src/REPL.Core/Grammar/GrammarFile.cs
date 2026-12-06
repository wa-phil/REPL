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
[REPL.Attributes.Node]
public sealed partial class GrammaticalFile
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
    [JsonPropertyName("externals")]
    public string[] Externals { get; set; } = [];

    [JsonPropertyName("annotations")]
    public Dictionary<string, string[]> Annotations { get; set; } = new();

    /// <summary>A copy whose type strings have insignificant whitespace removed.</summary>
    public GrammaticalFile Normalized()
    {
        var copy = Deserialize(Serialize());
        copy.Records.SelectMany(r => r.Fields).ToList().ForEach(f => f.Type = TypeNames.Normalize(f.Type));
        copy.Verbs.SelectMany(v => v.Inputs.Concat(v.Outputs)).ToList().ForEach(p => p.Type = TypeNames.Normalize(p.Type));
        copy.Verbs.ToList().ForEach(v => v.Annotations = AnnotationText.Canonical(v.Annotations));
        copy.Annotations.Keys.ToList().ForEach(k => copy.Annotations[k] = AnnotationText.Canonical(copy.Annotations[k]));
        return copy;
    }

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
