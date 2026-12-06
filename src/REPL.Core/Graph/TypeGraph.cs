using System.Collections.Generic;

namespace REPL.Core;

/// <summary>
/// The canonical type graph: one node per user-defined type.
///
/// This is the anchor type of the whole SDK. Both the grammar builder (from a JSON grammar) and
/// the reflection builder (from a compiled assembly) produce a graph of this shape; the defining
/// invariant is that they must be <em>identical</em> for the same subject. See design §4.1.
/// </summary>
[REPL.Attributes.Node]
public sealed partial class TypeGraph : IEquatable<TypeGraph>
{
    /// <summary>All nodes in the graph, in the order they were added.</summary>
    public IReadOnlyList<TypeGraphNode> Nodes { get; }

    /// <summary>Names of non-node, non-library types the implementation references (e.g. HttpClient); known, so not violations.</summary>
    public IReadOnlyList<string> Externals { get; }

    public TypeGraph(IEnumerable<TypeGraphNode> nodes, IEnumerable<string>? externals = null)
    {
        var all = (nodes ?? Array.Empty<TypeGraphNode>()).ToArray();
        var enums = all.Where(n => n.Kind == TypeGraphKind.Enum).Select(n => n.Name).ToHashSet();
        Nodes = all.Select(n => n.WithVerbs(n.Verbs.Select(v => v.WithValueTypes(enums)))).ToArray();
        Externals = (externals ?? []).Distinct().OrderBy(e => e, StringComparer.Ordinal).ToArray();
    }

    /// <summary>
    /// Looks up a node by name. The canonical <see cref="TypeGraphNode.Name"/>
    /// is used as every edge's target, so lookups are consistent regardless of who built the graph.
    /// </summary>
    public TypeGraphNode? NodeByName(string name)
    {
        return Nodes.FirstOrDefault(n => n.Name == name);
    }

    public bool Equals(TypeGraph? other)
    {
        if (other is null) return false;
        if (Nodes.Count != other.Nodes.Count) return false;
        return Nodes.SequenceEqual(other.Nodes) && Externals.SequenceEqual(other.Externals);
    }

    public override bool Equals(object? obj) => Equals(obj as TypeGraph);

    public override int GetHashCode() => Nodes.Aggregate(0, (h, n) => HashCode.Combine(h, n));

    public override string ToString() => $"TypeGraph({Nodes.Count} nodes)";
}
