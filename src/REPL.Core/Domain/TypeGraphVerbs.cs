using System.Reflection;
using REPL.Attributes;

namespace REPL.Core;

public sealed partial class TypeGraph
{
    /// <summary>The assembly this graph was reflected from (inspection only), when there is one; lets rules resolve semantic validators.</summary>
    public Assembly? Source { get; private init; }

    public TypeGraph WithSource(Assembly source) => new(Nodes, Externals) { Source = source };

    /// <summary>Runs the rules (built-ins, plus any in <paramref name="options"/>); flows are checked against the options' grammar when given.</summary>
    [Command, FlowTail("check"), FlowTail("build")]
    public IReadOnlyList<Violation> Validate(CheckOptions options)
    {
        var spec = string.IsNullOrEmpty(options.Spec) ? null : GrammarGraphBuilder.Build(GrammaticalFile.Deserialize(File.ReadAllText(options.Spec)));
        return RuleEngine.Run(this, spec, Source, options.BuildRuleSet(), options.DisabledCodes());
    }

    /// <summary>Compares this implementation with a grammar (the specification), in both directions.</summary>
    [Command, FlowTail("diff")]
    public IReadOnlyList<DiffEntry> Diff([Encoding("path(file,*.json)")] string grammar, bool ignoreNullability) =>
        GraphDiff.Compare(GrammarGraphBuilder.Build(GrammaticalFile.Deserialize(File.ReadAllText(grammar))), this, ignoreNullability);

    /// <summary>Recovers the grammar this implementation corresponds to.</summary>
    [Command, FlowTail("extract")]
    public GrammaticalFile ExtractGrammar() => GrammarFromGraphBuilder.Build(this);

    [Verb]
    public string Inspect() => InspectReport.Render(this);
}
