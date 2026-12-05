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
        // Nodes are sorted by name; edges within each node are sorted by (role, verb, target),
        // matching <see cref="TypeGraphSerializer"/>'s deterministic wire order. Sorting here —
        // not leaving emission order — is what lets the grammar-built and reflection-built graphs
        // compare equal regardless of how each builder enumerated its verbs.
        var nodes = _in.Keys
            .OrderBy(k => k, StringComparer.Ordinal)
            .Select(name => new TypeGraphNode(name, SortIn(_in[name]), SortOut(_out[name])))
            .ToArray();
        return new TypeGraph(nodes);
    }

    private static IReadOnlyList<TypeGraphEdge> SortIn(IReadOnlyList<TypeGraphEdge> edges) =>
        edges.OrderBy(e => e, EdgeComparer.Ordinal).ToList();

    private static IReadOnlyList<TypeGraphEdge> SortOut(IReadOnlyList<TypeGraphEdge> edges) =>
        edges.OrderBy(e => e, EdgeComparer.Ordinal).ToList();

    // Same (role, verb, target) order <see cref="TypeGraphSerializer"/> applies on the wire, so the
    // in-memory graph and the serialized graph agree before the two builders are compared.
    private sealed class EdgeComparer : IComparer<TypeGraphEdge>
    {
        public static readonly EdgeComparer Ordinal = new();

        public int Compare(TypeGraphEdge? x, TypeGraphEdge? y)
        {
            if (x is null) return y is null ? 0 : -1;
            if (y is null) return 1;
            var roleCmp = x.Role.ToString().CompareTo(y.Role.ToString());
            if (roleCmp != 0) return roleCmp;
            var verbCmp = x.Verb.CompareTo(y.Verb);
            if (verbCmp != 0) return verbCmp;
            return x.Target.CompareTo(y.Target);
        }
    }
}
