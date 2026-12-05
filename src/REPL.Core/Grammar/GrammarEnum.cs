using System.Text.Json.Serialization;

namespace REPL.Core;

/// <summary>
/// A sum type / enum in the grammar: the type's name and its ordered set of value names.
/// An enum is a node in the type graph, like any noun.
/// </summary>
public sealed class GrammarEnum
{
    /// <summary>The enum's type name — the graph node name.</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    /// <summary>The ordered value names of the enum.</summary>
    [JsonPropertyName("values")]
    public string[] Values { get; set; } = [];
}
