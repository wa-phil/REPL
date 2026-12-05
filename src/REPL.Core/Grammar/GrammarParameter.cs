using System.Text.Json.Serialization;

namespace REPL.Core;

/// <summary>
/// A single parameter of a grammar verb: the parameter's name and the type (node) it flows to.
/// The type name is the edge target; the <see cref="Role"/> selects how it lands on the graph
/// (an input is an incoming edge, a return is an outgoing edge).
/// </summary>
public sealed class GrammarParameter
{
    /// <summary>The parameter's name.</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    /// <summary>The type (node) this parameter connects to.</summary>
    [JsonPropertyName("type")]
    public string Type { get; set; } = "";

    /// <summary>
    /// Whether this parameter is the verb's return value. Returns produce an outgoing edge;
    /// inputs and out-parameters (unspecified) produce incoming edges.
    /// </summary>
    [JsonPropertyName("returns")]
    public bool Returns { get; set; }

    /// <summary>Whether this parameter is a verb's out parameter (outgoing edge).</summary>
    [JsonPropertyName("out")]
    public bool Out { get; set; }
}
