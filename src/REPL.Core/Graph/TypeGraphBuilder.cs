namespace REPL.Core;

/// <summary>
/// Incremental builder for a <see cref="TypeGraph"/>, shared by the grammar and reflection builders.
/// <see cref="AddVerb"/> derives edges from a verb; <see cref="AddInput"/>/<see cref="AddReturn"/>/
/// <see cref="AddOut"/> add bare edges. Targets are node names, never <see cref="Type"/>s.
/// </summary>
public sealed class TypeGraphBuilder
{
    private sealed class NodeState
    {
        public TypeGraphKind Kind = TypeGraphKind.Noun;
        public readonly List<TypeGraphEdge> In = [];
        public readonly List<TypeGraphEdge> Out = [];
        public readonly List<TypeGraphField> Fields = [];
        public readonly List<string> Values = [];
        public readonly List<string> Annotations = [];
        public readonly List<TypeGraphVerb> Verbs = [];
    }

    private readonly Dictionary<string, NodeState> _nodes = new(StringComparer.Ordinal);

    private NodeState State(string name) =>
        _nodes.TryGetValue(name, out var s) ? s : _nodes[name] = new NodeState();

    /// <summary>Adds a node (idempotent); a non-default <paramref name="kind"/> overwrites the kind.</summary>
    public TypeGraphBuilder AddNode(string name, TypeGraphKind? kind = null)
    {
        var state = State(name);
        state.Kind = kind ?? state.Kind;
        return this;
    }

    public TypeGraphBuilder AddField(string on, TypeGraphField field) => Apply(on, s => s.Fields.Add(field));

    public TypeGraphBuilder AddValue(string on, string value) => Apply(on, s => s.Values.Add(value));

    public TypeGraphBuilder AddAnnotation(string on, string annotation) =>
        Apply(on, s => s.Annotations.Add(annotation));

    public TypeGraphBuilder AddInput(string on, string target, string verb) =>
        Apply(on, s => s.In.Add(new TypeGraphEdge(TypeGraphRole.Input, verb, target)));

    public TypeGraphBuilder AddReturn(string on, string returnTarget, string verb) =>
        Apply(on, s => s.Out.Add(new TypeGraphEdge(TypeGraphRole.Return, verb, returnTarget)));

    public TypeGraphBuilder AddOut(string on, string outTarget, string verb) =>
        Apply(on, s => s.Out.Add(new TypeGraphEdge(TypeGraphRole.Out, verb, outTarget)));

    /// <summary>Records the verb on <paramref name="on"/> and adds the edges it implies.</summary>
    public TypeGraphBuilder AddVerb(string on, TypeGraphVerb verb)
    {
        Apply(on, s => s.Verbs.Add(verb));
        var withParams = verb.Params.Aggregate(this, (b, p) =>
            p.Role == TypeGraphRole.Out ? b.AddOut(on, p.Type, verb.Name) : b.AddInput(on, p.Type, verb.Name));
        return verb.ReturnType is null ? withParams : withParams.AddReturn(on, verb.ReturnType, verb.Name);
    }

    private TypeGraphBuilder Apply(string on, Action<NodeState> action)
    {
        action(State(on));
        return this;
    }

    /// <summary>
    /// Produces the immutable graph. Nodes, edges, verbs and annotations are sorted so graphs built
    /// from the grammar and from reflection compare equal regardless of enumeration order; fields
    /// and enum values keep declared order, which is meaningful.
    /// </summary>
    public TypeGraph Build() => new(_nodes
        .OrderBy(kv => kv.Key, StringComparer.Ordinal)
        .Select(kv => new TypeGraphNode(
            kv.Key,
            kv.Value.In.OrderBy(e => e, EdgeComparer.Ordinal).ToList(),
            kv.Value.Out.OrderBy(e => e, EdgeComparer.Ordinal).ToList(),
            kv.Value.Kind,
            kv.Value.Annotations,
            kv.Value.Fields,
            kv.Value.Values,
            kv.Value.Verbs.OrderBy(v => v.Signature, StringComparer.Ordinal))));
}
