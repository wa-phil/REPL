using System.Reflection;

namespace REPL.Core;

/// <summary>
/// Session state. Singletons are created once; flow-context records are keyed by (flow, type) so two flows never leak into each
/// other, and replaced by the newest value (they are immutable); other types remember their latest value.
/// </summary>
public sealed class StateStore(RuntimeModel model)
{
    private readonly Dictionary<(string Flow, Type Type), object> _flowValues = new();
    private readonly Dictionary<Type, object> _values = new();

    public string? ActiveFlow { get; set; }

    private static IEnumerable<string> FlowsOf(TypeGraphNode? node) =>
        (node?.Annotations ?? []).Where(a => a.StartsWith("state:flow:")).Select(a => a["state:flow:".Length..]);

    /// <summary>The value to use for <paramref name="type"/> as a receiver or noun-typed argument; null when there is none.</summary>
    public object? Resolve(Type type)
    {
        var node = model.Graph.NodeByName(type.Name);
        var flows = FlowsOf(node).ToArray();
        return node is not null && node.Annotations.Contains("state:singleton") ? Singleton(type)
            : flows.Length > 0 ? (Flow(flows) is { } flow && _flowValues.TryGetValue((flow, type), out var v) ? v : null)
            : _values.TryGetValue(type, out var current) ? current
            : Create(type);
    }

    private object? Singleton(Type type) =>
        _values.TryGetValue(type, out var existing) ? existing : Create(type);

    private object? Create(Type type) =>
        type.GetConstructor(Type.EmptyTypes) is { } ctor && !type.IsAbstract ? _values[type] = ctor.Invoke([]) : null;

    // The flow a context type belongs to right now: the active one if it names it, else its only flow.
    private string? Flow(string[] flows) =>
        ActiveFlow is { } active && flows.Contains(active) ? active : flows.Length == 1 ? flows[0] : null;

    /// <summary>Remembers a command result; returns a note when a flow-context value could not be placed.</summary>
    public string? Observe(object? value)
    {
        if (value is null || model.Graph.NodeByName(value.GetType().Name) is not { } node) return null;
        var flows = FlowsOf(node).ToArray();
        if (node.Annotations.Contains("state:singleton") || flows.Length == 0)
        {
            _values[value.GetType()] = value;
            return null;
        }
        if (Flow(flows) is not { } flow) return $"{node.Name} belongs to flows {string.Join(", ", flows)}; choose one with `flow <name>` to keep this value";
        _flowValues[(flow, value.GetType())] = value;
        return null;
    }

    /// <summary>Everything currently held, as `Type (flow)` labels, for the `state` built-in.</summary>
    public IEnumerable<(string Label, object Value)> Entries =>
        _values.Select(kv => (kv.Key.Name, kv.Value))
            .Concat(_flowValues.Select(kv => ($"{kv.Key.Type.Name} [{kv.Key.Flow}]", kv.Value)));
}
