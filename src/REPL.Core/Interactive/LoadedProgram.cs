using System.Reflection;
using REPL.Attributes;

namespace REPL.Core;

/// <summary>
/// One loaded assembly, self-contained: its model, dispatcher, state, forms and flows. Running a command here reads arguments with forms and
/// menus, dispatches, prints the result and remembers it. Programs never share state or flows.
/// </summary>
public sealed class LoadedProgram : IDisposable
{
    private readonly IPrompter _prompter;
    private readonly FormRunner _forms;
    private readonly IDisposable? _owner;

    public string Name { get; }
    public string? Path { get; }
    public RuntimeModel Model { get; }
    public IReplDispatcher Dispatcher { get; }
    public StateStore State { get; }
    public IReadOnlyList<Flow> Flows { get; }

    public LoadedProgram(string name, string? path, RuntimeModel model, IReplDispatcher dispatcher, IPrompter prompter, IDisposable? owner = null)
    {
        Name = name;
        Path = path;
        Model = model;
        Dispatcher = dispatcher;
        _prompter = prompter;
        _owner = owner;
        _forms = new FormRunner(prompter, new FormContext(model.Graph, model.Assembly));
        Flows = FlowAnalysis.Analyze(model.Graph);
        State = new StateStore(model);
    }

    public void Dispose() => _owner?.Dispose();

    /// <summary>Runs one verb: resolves the receiver, reads arguments, dispatches, then prints and remembers the result.</summary>
    public void Invoke(CommandEntry entry)
    {
        var method = Model.Method(entry.Node.Name, entry.Verb.Signature) ?? throw new InvalidOperationException($"{entry} is not in the loaded assembly");
        Activate(entry);
        var target = method.IsStatic ? null : State.Resolve(method.DeclaringType!);
        if (!method.IsStatic && target is null) { _prompter.Print($"no {entry.Node.Name} to run this on yet; {Producers(entry.Node.Name)}"); return; }
        var args = ReadArguments(method, entry.Verb);
        if (args is null) { _prompter.Print("cancelled"); return; }
        var result = Dispatcher.Invoke(entry.Node.Name, entry.Verb.Signature, target, args);
        Report(method, Awaited(result.Value), result.Outs);
    }

    // Starting a flow activates it; otherwise a command that lies on exactly one flow activates that flow.
    private void Activate(CommandEntry entry)
    {
        var started = entry.Verb.Annotations.Where(a => a.StartsWith("flow-start:")).Select(a => a["flow-start:".Length..]).FirstOrDefault();
        var onPath = Flows.Where(f => f.Paths.Any(p => p.Items.Any(i => i.Node == entry.Node.Name && i.Verb?.Signature == entry.Verb.Signature))).Select(f => f.Name).ToArray();
        var next = started ?? (State.ActiveFlow is { } a && onPath.Contains(a) ? a : onPath.Length == 1 ? onPath[0] : State.ActiveFlow);
        if (next is not null && next != State.ActiveFlow)
        {
            State.ActiveFlow = next;
            _prompter.Print($"(flow: {next})");
        }
    }

    private object?[]? ReadArguments(MethodInfo method, TypeGraphVerb verb)
    {
        var inputs = method.GetParameters().Where(p => !p.IsOut).ToArray();
        var declared = verb.Params.Where(p => p.Role == TypeGraphRole.Input).Select(p => p.Type).ToArray();
        var read = inputs.Select((p, i) => (p, i)).Aggregate((Values: new List<object?>(), Ok: true), (acc, x) =>
        {
            var p = x.p;
            if (!acc.Ok) return acc;
            var optional = x.i < declared.Length && declared[x.i].EndsWith('?') && !p.ParameterType.IsValueType;
            var value = IsNounArgument(p.ParameterType) ? NounArgument(p) : _forms.Read(p.ParameterType, p.Name ?? "value", null, optional);
            if (value.Ok) acc.Values.Add(value.Value);
            return (acc.Values, value.Ok);
        });
        return read.Ok ? read.Values.ToArray() : null;
    }

    // Which commands hand back a value of this type, so the user knows what to run first.
    private string Producers(string type)
    {
        var makers = Model.Graph.Nodes.SelectMany(n => n.Verbs.Where(v => v.ReturnType is not null && TypeNames.Identifiers(v.ReturnType).Contains(type)
                || v.Params.Any(p => p.Role == TypeGraphRole.Out && TypeNames.Identifiers(p.Type).Contains(type))).Select(v => $"{n.Name} {v.Signature}")).ToArray();
        return makers.Length == 0 ? "run a command that produces one" : $"run one of: {string.Join(", ", makers)}";
    }

    private bool IsNounArgument(Type type) => Model.Graph.NodeByName(type.Name) is { Kind: TypeGraphKind.Noun };

    private FormResult NounArgument(ParameterInfo p)
    {
        var value = State.Resolve(p.ParameterType);
        if (value is null) _prompter.Print($"no {p.ParameterType.Name} available for '{p.Name}'; {Producers(p.ParameterType.Name)}");
        return new FormResult(value is not null, value);
    }

    // Waits for tasks; a Task<T> yields its result, a plain Task (or Task<VoidTaskResult>) yields nothing.
    private static object? Awaited(object? value)
    {
        if (value is not Task task) return value;
        task.GetAwaiter().GetResult();
        var result = task.GetType().IsGenericType ? task.GetType().GetProperty("Result")!.GetValue(task) : null;
        return result?.GetType().Name == "VoidTaskResult" ? null : result;
    }

    private void Report(MethodInfo method, object? value, object?[] outs)
    {
        var names = method.GetParameters().Where(p => p.IsOut).Select(p => p.Name ?? "out").ToArray();
        var returnsValue = method.ReturnType != typeof(void) && method.ReturnType != typeof(Task);
        (returnsValue ? ValueFormatter.Lines(value) : []).ToList().ForEach(_prompter.Print);
        outs.Select((o, i) => (o, name: names[i])).ToList().ForEach(x => ValueFormatter.Lines(x.o, "  ").Select((l, n) => n == 0 ? $"{x.name}: {l.TrimStart()}" : l).ToList().ForEach(_prompter.Print));
        if (!returnsValue && outs.Length == 0) _prompter.Print("ok");
        new[] { value }.Concat(outs).Select(State.Observe).OfType<string>().ToList().ForEach(n => _prompter.Print($"note: {n}"));
    }
}
