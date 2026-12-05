namespace REPL.Core;

/// <summary>
/// A single node in the canonical type graph: one per user-defined type.
///
/// A node carries the set of incoming edges (verbs whose input parameters are this type)
/// and outgoing edges (verbs whose return or out parameters are this type). A node with
/// no incoming or outgoing edges is still a valid type node (e.g. an unused record).
/// </summary>
public sealed class TypeGraphNode : IEquatable<TypeGraphNode>
{
    /// <summary>The canonical name of the type this node represents.</summary>
    public string Name { get; }

    /// <summary>Edges flowing into this node (input parameters of verbs acting on the type).</summary>
    public IReadOnlyList<TypeGraphEdge> InEdges { get; }

    /// <summary>Edges leaving this node (return / out parameters of verbs acting on the type).</summary>
    public IReadOnlyList<TypeGraphEdge> OutEdges { get; }

    public TypeGraphNode(
        string name,
        IReadOnlyCollection<TypeGraphEdge> inEdges,
        IReadOnlyCollection<TypeGraphEdge> outEdges)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        InEdges = inEdges is null ? Array.Empty<TypeGraphEdge>() : inEdges.ToArray();
        OutEdges = outEdges is null ? Array.Empty<TypeGraphEdge>() : outEdges.ToArray();
    }

    /// <summary>All edges touching this node: incoming edges first, then outgoing.</summary>
    public IReadOnlyList<TypeGraphEdge> AllEdges =>
        InEdges.Concat(OutEdges).ToArray();

    public bool Equals(TypeGraphNode? other)
    {
        if (other is null) return false;
        if (Name != other.Name) return false;
        if (InEdges.Count != other.InEdges.Count) return false;
        if (OutEdges.Count != other.OutEdges.Count) return false;
        for (int i = 0; i < InEdges.Count; i++)
            if (!InEdges[i].Equals(other.InEdges[i])) return false;
        for (int i = 0; i < OutEdges.Count; i++)
            if (!OutEdges[i].Equals(other.OutEdges[i])) return false;
        return true;
    }

    public override bool Equals(object? obj) => Equals(obj as TypeGraphNode);

    public override int GetHashCode()
    {
        var hc = new HashCode();
        hc.Add(Name);
        foreach (var e in InEdges) hc.Add(e);
        foreach (var e in OutEdges) hc.Add(e);
        return hc.ToHashCode();
    }

    public override string ToString() => $"{Name}  in[{InEdges.Count}] out[{OutEdges.Count}]";
}
