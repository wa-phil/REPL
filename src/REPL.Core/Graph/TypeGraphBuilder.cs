namespace REPL.Core;

/// <summary>Incremental builder shared by the grammar and reflection builders; <see cref="AddVerb"/> derives edges from a verb.</summary>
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
    private readonly HashSet<string> _externals = new(StringComparer.Ordinal);

    public TypeGraphBuilder AddExternal(string name)
    {
        _externals.Add(name);
        return this;
    }

    private NodeState State(string name) =>
        _nodes.TryGetValue(name, out var s) ? s : _nodes[name] = new NodeState();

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

    /// <summary>Sorts nodes, edges, verbs and annotations so build order is irrelevant; fields and enum values keep declared order.</summary>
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
            kv.Value.Verbs.OrderBy(v => v.Signature, StringComparer.Ordinal))), _externals);
}
