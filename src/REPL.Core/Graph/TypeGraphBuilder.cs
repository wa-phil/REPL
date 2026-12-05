using System.Collections.Generic;

namespace REPL.Core;

/// <summary>
/// Incremental builder for a <see cref="TypeGraph"/>. Both the grammar builder (M2) and the
/// reflection builder (M3) construct graphs through this so that "add a node, add an edge"
/// reads identically regardless of source.
///
/// Edge semantics: <see cref="AddInput"/> attaches an incoming edge to <paramref name="on"/>;
/// <see cref="AddReturn"/> / <see cref="AddOut"/> attach outgoing edges. Every edge's target is a
/// node name (not a <see cref="System.Type"/>), so builders never reference <see cref="System.Type"/>.
/// </summary>
public sealed class TypeGraphBuilder
{
    private readonly Dictionary<string, List<TypeGraphEdge>> _in = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<TypeGraphEdge>> _out = new(StringComparer.Ordinal);

    /// <summary>Adds a node with no edges (or grows the node if it already exists).</summary>
    public TypeGraphBuilder AddNode(string name)
    {
        if (!_in.ContainsKey(name))
        {
            _in.Add(name, new List<TypeGraphEdge>());
            _out.Add(name, new List<TypeGraphEdge>());
        }
        return this;
    }

    /// <summary>Adds an incoming edge from <paramref name="target"/> to <paramref name="on"/>.</summary>
    public TypeGraphBuilder AddInput(string on, string target, string verb)
    {
        AddNode(on);
        _in[on].Add(new TypeGraphEdge(TypeGraphRole.Input, verb, target));
        return this;
    }

    /// <summary>Adds an outgoing edge from <paramref name="on"/> to its return type.</summary>
    public TypeGraphBuilder AddReturn(string on, string returnTarget, string verb)
    {
        AddNode(on);
        _out[on].Add(new TypeGraphEdge(TypeGraphRole.Return, verb, returnTarget));
        return this;
    }

    /// <summary>Adds an outgoing edge from <paramref name="on"/> to its out parameter.</summary>
    public TypeGraphBuilder AddOut(string on, string outTarget, string verb)
    {
        AddNode(on);
        _out[on].Add(new TypeGraphEdge(TypeGraphRole.Out, verb, outTarget));
        return this;
    }

    /// <summary>Produces the immutable <see cref="TypeGraph"/>.</summary>
    public TypeGraph Build()
    {
        var nodes = new List<TypeGraphNode>(_in.Count);
        foreach (var name in _in.Keys.OrderBy(k => k, StringComparer.Ordinal))
            nodes.Add(new TypeGraphNode(name, _in[name], _out[name]));
        return new TypeGraph(nodes);
    }
}
