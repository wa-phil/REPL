namespace REPL.Core;

/// <summary>
/// A verb (method) on a node: ordered named parameters, an optional return type, semantic aliases
/// and annotations. Edges are derived from verbs; the verb keeps what edges cannot (names, order).
/// </summary>
public sealed class TypeGraphVerb : IEquatable<TypeGraphVerb>
{
    public string Name { get; }
    public IReadOnlyList<string> Aliases { get; }
    public IReadOnlyList<string> Annotations { get; }
    public IReadOnlyList<TypeGraphParam> Params { get; }
    public string? ReturnType { get; }

    public TypeGraphVerb(
        string name,
        IEnumerable<TypeGraphParam>? parameters = null,
        string? returnType = null,
        IEnumerable<string>? aliases = null,
        IEnumerable<string>? annotations = null)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Params = (parameters ?? []).ToArray();
        ReturnType = returnType;
        Aliases = (aliases ?? []).Distinct().OrderBy(a => a, StringComparer.Ordinal).ToArray();
        Annotations = (annotations ?? []).Distinct().OrderBy(a => a, StringComparer.Ordinal).ToArray();
    }

    /// <summary>Overload-distinguishing signature: name plus ordered parameter types.</summary>
    private IReadOnlySet<string>? _valueTypes;

    /// <summary>The same verb, with the graph's value-type names (enums) so `Color?` keeps its `?` in the signature.</summary>
    public TypeGraphVerb WithValueTypes(IReadOnlySet<string> valueTypes) =>
        new(Name, Params, ReturnType, Aliases, Annotations) { _valueTypes = valueTypes };

    public string Signature =>
        $"{Name}({string.Join(",", Params.Select(p => (p.Role == TypeGraphRole.Out ? "out " : "") + TypeNames.Identity(p.Type, _valueTypes)))})";

    public bool Equals(TypeGraphVerb? other) =>
        other is not null &&
        Name == other.Name &&
        ReturnType == other.ReturnType &&
        Aliases.SequenceEqual(other.Aliases) &&
        Annotations.SequenceEqual(other.Annotations) &&
        Params.SequenceEqual(other.Params);

    public override bool Equals(object? obj) => Equals(obj as TypeGraphVerb);

    public override int GetHashCode() => HashCode.Combine(Name, ReturnType, Params.Count);

    public override string ToString() => Signature;
}
