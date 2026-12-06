using System.Text.Json.Serialization;

namespace REPL.Core;

/// <summary>
/// A verb in the grammar: a method on a noun (its receiver), optionally with semantic
/// aliases, plus its input and output parameters. Mirrors the draft shape in design §6.
/// </summary>
public sealed class GrammarVerb
{
    /// <summary>The verb's canonical name (the method name).</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    /// <summary>The noun (node) that receives this verb; the method's receiver type.</summary>
    [JsonPropertyName("on")]
    public string On { get; set; } = "";

    /// <summary>Semantic aliases that also resolve to this verb.</summary>
    [JsonPropertyName("aliases")]
    public string[] Aliases { get; set; } = [];

    /// <summary>Annotations on the verb (command, flow head/tail, ...).</summary>
    [JsonPropertyName("annotations")]
    public string[] Annotations { get; set; } = [];

    /// <summary>The verb's declared parameters (inputs and outs) in order: by <c>position</c> when given, else inputs then outs.</summary>
    public IReadOnlyList<(GrammarParameter Param, bool IsOut)> OrderedParameters() =>
        Inputs.Select(p => (Param: p, IsOut: false))
            .Concat(Outputs.Where(o => o.Out).Select(o => (Param: o, IsOut: true)))
            .OrderBy(x => x.Param.Position ?? int.MaxValue)
            .ToArray();

    /// <summary>The graph signature: name plus ordered, normalised parameter types (outs prefixed <c>out</c>); <paramref name="enums"/> are the grammar's enum names.</summary>
    public string Signature(IReadOnlySet<string>? enums = null) =>
        $"{Name}({string.Join(",", OrderedParameters().Select(x => (x.IsOut ? "out " : "") + TypeNames.Identity(TypeNames.Normalize(x.Param.Type), enums)))})";

    /// <summary>Input parameters flowing into the verb.</summary>
    [JsonPropertyName("inputs")]
    public GrammarParameter[] Inputs { get; set; } = [];

    /// <summary>Output parameters leaving the verb (return value and out parameters).</summary>
    [JsonPropertyName("outputs")]
    public GrammarParameter[] Outputs { get; set; } = [];
}
