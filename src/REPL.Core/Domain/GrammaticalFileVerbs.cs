using REPL.Attributes;

namespace REPL.Core;

public sealed partial class GrammaticalFile
{
    /// <summary>Builds the type graph this grammar describes.</summary>
    [Verb]
    public TypeGraph ToGraph() => GrammarGraphBuilder.Build(this);

    /// <summary>Generates C# in namespace <paramref name="ns"/>; <paramref name="parts"/> is a comma list of types, catalog, dispatcher (default all).</summary>
    [Command, FlowTail("author")]
    public IReadOnlyList<GeneratedFile> Generate(string ns, string? parts) =>
        CodeGenerator.Generate(this, ns, string.IsNullOrWhiteSpace(parts) ? GenerateParts.All
            : parts.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(p => Enum.Parse<GenerateParts>(p, ignoreCase: true)).Aggregate((GenerateParts)0, (a, b) => a | b));
}
