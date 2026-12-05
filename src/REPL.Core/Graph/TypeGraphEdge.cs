namespace REPL.Core;

/// <summary>
/// A single connection in the canonical type graph.
///
/// An edge is the tuple (verb, role, target), fully identifying how one node relates to
/// another:
/// <list type="bullet">
/// <item><see cref="TypeGraphRole.Input"/> — an input parameter flowing into the receiver node.</item>
/// <item><see cref="TypeGraphRole.Return"/> — the verb's return type leaving the receiver node.</item>
/// <item><see cref="TypeGraphRole.Out"/> — a verb's out parameter leaving the receiver node.</item>
/// </list>
/// The <see cref="Target"/> is the connected node's canonical <see cref="TypeGraphNode.Name"/>,
/// not a <see cref="System.Type"/>, so the serialized graph is assembly-independent and the
/// grammar-built and reflection-built graphs compare equal.
/// </summary>
public sealed class TypeGraphEdge : IEquatable<TypeGraphEdge>
{
    /// <summary>The direction this edge plays relative to its receiver node.</summary>
    public TypeGraphRole Role { get; }

    /// <summary>The verb that owns this edge (the method's name).</summary>
    public string Verb { get; }

    /// <summary>The name of the node this edge connects to (param/return/out type).</summary>
    public string Target { get; }

    public TypeGraphEdge(TypeGraphRole role, string verb, string target)
    {
        Role = role;
        Verb = verb ?? throw new ArgumentNullException(nameof(verb));
        Target = target ?? throw new ArgumentNullException(nameof(target));
    }

    public bool Equals(TypeGraphEdge? other)
    {
        if (other is null) return false;
        return Role == other.Role && Verb == other.Verb && Target == other.Target;
    }

    public override bool Equals(object? obj) => Equals(obj as TypeGraphEdge);

    public override int GetHashCode()
    {
        // Role is an enum; fold into an int alongside the string hashes.
        return HashCode.Combine((int)Role, Verb, Target);
    }

    public override string ToString() => $"{Role} {Verb} -> {Target}";
}
