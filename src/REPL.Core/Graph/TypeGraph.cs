using System.Collections.Generic;

namespace REPL.Core;

/// <summary>
/// The canonical type graph: one node per user-defined type.
///
/// This is the anchor type of the whole SDK. Both the grammar builder (from a JSON grammar) and
/// the reflection builder (from a compiled assembly) produce a graph of this shape; the defining
/// invariant is that they must be <em>identical</em> for the same subject. See design §4.1.
/// </summary>
public sealed class TypeGraph : IEquatable<TypeGraph>
{
    /// <summary>All nodes in the graph, in the order they were added.</summary>
    public IReadOnlyList<TypeGraphNode> Nodes { get; }

    public TypeGraph(IEnumerable<TypeGraphNode> nodes)
    {
        Nodes = (nodes ?? Array.Empty<TypeGraphNode>()).ToArray();
    }

    /// <summary>
    /// Looks up a node by name. The canonical <see cref="TypeGraphNode.Name"/>
    /// is used as every edge's target, so lookups are consistent regardless of who built the graph.
    /// </summary>
    public TypeGraphNode? NodeByName(string name)
    {
        foreach (var n in Nodes)
            if (n.Name == name) return n;
        return null;
    }

    public bool Equals(TypeGraph? other)
    {
        if (other is null) return false;
        if (Nodes.Count != other.Nodes.Count) return false;
        for (int i = 0; i < Nodes.Count; i++)
            if (!Nodes[i].Equals(other.Nodes[i])) return false;
        return true;
    }

    public override bool Equals(object? obj) => Equals(obj as TypeGraph);

    public override int GetHashCode()
    {
        var hc = new HashCode();
        hc.Add(Nodes.Count);
        foreach (var n in Nodes) hc.Add(n);
        return hc.ToHashCode();
    }

    public override string ToString() => $"TypeGraph({Nodes.Count} nodes)";
}
