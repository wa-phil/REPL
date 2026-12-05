using System.Text.Json.Serialization;

namespace REPL.Core;

/// <summary>
/// An immutable record type in the grammar: a tuple of fields that users enter (via a form or as
/// command I/O). A record is a node in the type graph, like any noun.
/// </summary>
public sealed class GrammarRecord
{
    /// <summary>The record's type name — the graph node name.</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    /// <summary>The fields that make up this record.</summary>
    [JsonPropertyName("fields")]
    public GrammarField[] Fields { get; set; } = [];
}
