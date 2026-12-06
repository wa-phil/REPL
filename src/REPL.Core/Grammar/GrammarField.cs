using System.Text.Json.Serialization;

namespace REPL.Core;

/// <summary>
/// A field of a <see cref="GrammarRecord"/>, describing the field's name, the type (node) it
/// holds, and any optional regex constraint on that field.
/// </summary>
public sealed class GrammarField
{
    /// <summary>The field's name.</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    /// <summary>The type (node) the field holds.</summary>
    [JsonPropertyName("type")]
    public string Type { get; set; } = "";

    /// <summary>An optional regex constraint on this field's value.</summary>
    [JsonPropertyName("regex")]
    public string? Regex { get; set; }

    /// <summary>True when the field is settable after construction (not init-only).</summary>
    [JsonPropertyName("mutable")]
    public bool Mutable { get; set; }

    /// <summary>Semantic validation method as "Type.Method".</summary>
    [JsonPropertyName("validator")]
    public string? Validator { get; set; }
}
