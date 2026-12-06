namespace REPL.Core;

/// <summary>
/// A node in the canonical type graph: one per user-defined type. Carries its kind, record fields,
/// enum values, annotations and verbs, plus the edges derived from those verbs.
/// </summary>
public sealed class TypeGraphNode : IEquatable<TypeGraphNode>
{
    public string Name { get; }
    public TypeGraphKind Kind { get; }
    public IReadOnlyList<string> Annotations { get; }
    public IReadOnlyList<TypeGraphField> Fields { get; }
    public IReadOnlyList<string> Values { get; }
    public IReadOnlyList<TypeGraphVerb> Verbs { get; }

    /// <summary>Edges flowing into this node (input parameters of verbs acting on the type).</summary>
    public IReadOnlyList<TypeGraphEdge> InEdges { get; }

    /// <summary>Edges leaving this node (return / out parameters of verbs acting on the type).</summary>
    public IReadOnlyList<TypeGraphEdge> OutEdges { get; }

    public TypeGraphNode(
        string name,
        IReadOnlyCollection<TypeGraphEdge>? inEdges,
        IReadOnlyCollection<TypeGraphEdge>? outEdges,
        TypeGraphKind kind = TypeGraphKind.Noun,
        IEnumerable<string>? annotations = null,
        IEnumerable<TypeGraphField>? fields = null,
        IEnumerable<string>? values = null,
        IEnumerable<TypeGraphVerb>? verbs = null)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Kind = kind;
        InEdges = inEdges?.ToArray() ?? [];
        OutEdges = outEdges?.ToArray() ?? [];
        Annotations = (annotations ?? []).Distinct().OrderBy(a => a, StringComparer.Ordinal).ToArray();
        Fields = (fields ?? []).ToArray();
        Values = (values ?? []).ToArray();
        Verbs = (verbs ?? []).ToArray();
    }

    public TypeGraphNode WithVerbs(IEnumerable<TypeGraphVerb> verbs) =>
        new(Name, InEdges, OutEdges, Kind, Annotations, Fields, Values, verbs);

    /// <summary>All edges touching this node: incoming edges first, then outgoing.</summary>
    public IReadOnlyList<TypeGraphEdge> AllEdges => InEdges.Concat(OutEdges).ToArray();

    public bool Equals(TypeGraphNode? other) =>
        other is not null &&
        Name == other.Name &&
        Kind == other.Kind &&
        Annotations.SequenceEqual(other.Annotations) &&
        Fields.SequenceEqual(other.Fields) &&
        Values.SequenceEqual(other.Values) &&
        Verbs.SequenceEqual(other.Verbs) &&
        InEdges.SequenceEqual(other.InEdges) &&
        OutEdges.SequenceEqual(other.OutEdges);

    public override bool Equals(object? obj) => Equals(obj as TypeGraphNode);

    public override int GetHashCode() =>
        InEdges.Concat(OutEdges).Aggregate(HashCode.Combine(Name, Kind), (h, e) => HashCode.Combine(h, e));

    public override string ToString() => $"{Kind} {Name}  in[{InEdges.Count}] out[{OutEdges.Count}]";
}
