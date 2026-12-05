using System.Linq;

namespace REPL.Core;

/// <summary>
/// Builds a <see cref="TypeGraph"/> from a parsed <see cref="GrammaticalFile"/>. This is the M2
/// grammar→graph pipeline: the first end-to-end path through the SDK (design §5.1).
///
/// Each node is one user-declared type — a noun, record, or enum. Each verb contributes an incoming
/// edge per input parameter and an outgoing edge per output parameter, tagged by role: a return
/// value is a Return edge, an out parameter an Out edge, a bare (non-returns, non-out) output
/// an Input edge. Built-in target types (e.g. <c>bool</c>) carry an edge but no node, matching how
/// the reflection builder (M3) treats them and keeping the two graphs identical.
/// </summary>
public sealed class GrammarGraphBuilder
{
    /// <summary>Builds the canonical type graph for a parsed grammar document.</summary>
    public static TypeGraph Build(GrammaticalFile grammar)
    {
        // Every user-declared type becomes a node: nouns, records, and enums.
        var builder = grammar.Nouns
            .Aggregate(new TypeGraphBuilder(), (acc, noun) => acc.AddNode(noun));
        builder = grammar.Records.Aggregate(builder, (acc, record) => acc.AddNode(record.Name));
        builder = grammar.Enums.Aggregate(builder, (acc, e) => acc.AddNode(e.Name));
        builder = grammar.Verbs.Aggregate(builder, (acc, verb) => BuildVerb(acc, verb));
        return builder.Build();
    }

    /// <summary>Applies one verb (its inputs and outputs) to the builder.</summary>
    private static TypeGraphBuilder BuildVerb(TypeGraphBuilder builder, GrammarVerb verb)
    {
        verb.Inputs.Aggregate(builder, (acc, input) =>
            acc.AddInput(verb.On, input.Type, verb.Name));
        verb.Outputs.Aggregate(builder, (acc, output) =>
        {
            if (output.Returns) return acc.AddReturn(verb.On, output.Type, verb.Name);
            if (output.Out) return acc.AddOut(verb.On, output.Type, verb.Name);
            return acc.AddInput(verb.On, output.Type, verb.Name);
        });
        return builder;
    }
}
