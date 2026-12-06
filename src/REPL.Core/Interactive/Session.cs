using System.Reflection;
using REPL.Attributes;

namespace REPL.Core;

/// <summary>
/// The interactive read-evaluate-print loop. Commands are `type verb` or a bare `verb` (aliases and any case); arguments are collected
/// by forms and menus, noun arguments come from session state, and results are printed and remembered.
/// </summary>
public sealed class Session
{
    public static readonly string[] Builtins = ["help", "types", "flows", "flow", "state", "history", "menu", "quit", "exit"];

    private readonly RuntimeModel _model;
    private readonly IReplDispatcher _dispatcher;
    private readonly IPrompter _prompter;
    private readonly History _history;
    private readonly CommandIndex _index;
    private readonly Completer _completer;
    private readonly FormRunner _forms;
    private readonly IReadOnlyList<Flow> _flows;

    public StateStore State { get; }

    public Session(RuntimeModel model, IReplDispatcher dispatcher, IPrompter prompter, History? history = null)
    {
        _model = model;
        _dispatcher = dispatcher;
        _prompter = prompter;
        _history = history ?? new History();
        _index = new CommandIndex(model.Graph);
        _completer = new Completer(_index, Builtins);
        _forms = new FormRunner(prompter, new FormContext(model.Graph, model.Assembly));
        _flows = FlowAnalysis.Analyze(model.Graph);
        State = new StateStore(model);
    }

    private string Prompt => State.ActiveFlow is { } flow ? $"repl[{flow}]> " : "repl> ";

    /// <summary>Runs until `quit` or end of input.</summary>
    public int Run()
    {
        _prompter.Print("REPL — type `help` for commands, Tab completes, Up/Down recall history.");
        Loop.Until(true, _ => ReadAndExecute(), alive => !alive);
        return 0;
    }

    private bool ReadAndExecute()
    {
        var line = _prompter.Command(Prompt, _history.Entries, _completer);
        if (line is null) return false;
        _history.Add(line);
        return Execute(line);
    }

    /// <summary>Executes one input line; false means the session should end.</summary>
    public bool Execute(string line)
    {
        var words = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return true;
        try { return Dispatch(words); }
        catch (Exception ex)
        {
            _prompter.Print($"error: {ex.GetType().Name}: {ex.Message}");
            return true;
        }
    }

    private bool Dispatch(string[] words)
    {
        var first = words[0].ToLowerInvariant();
        // `state open` runs the Open verb of a type named State; a built-in only wins when no such type verb exists.
        if (words.Length >= 2 && _index.IsType(words[0]) && _index.Find(words[0], words[1]).Count > 0) return Done(() => Command(words));
        return first switch
        {
            "quit" or "exit" => false,
            "help" => Done(Help),
            "types" => Done(Types),
            "flows" => Done(() => FlowLines().ToList().ForEach(_prompter.Print)),
            "flow" => Done(() => SetFlow(words.Skip(1).FirstOrDefault())),
            "state" => Done(ShowState),
            "history" => Done(() => _history.Entries.Select((h, i) => $"{i + 1,4}  {h}").ToList().ForEach(_prompter.Print)),
            "menu" => Done(PickCommand),
            _ => Done(() => Command(words)),
        };
    }

    private static bool Done(Action action)
    {
        action();
        return true;
    }

    private void Help()
    {
        _prompter.Print("Built-ins: " + string.Join(", ", Builtins));
        _prompter.Print("Commands (`type verb`, or just `verb`):");
        _index.Entries.Select(e => $"  {e.Node.Name} {e.Verb.Signature}" + (e.Verb.Aliases.Count > 0 ? $"   (aliases: {string.Join(", ", e.Verb.Aliases)})" : "")).ToList().ForEach(_prompter.Print);
    }

    private void Types() =>
        _model.Graph.Nodes.Select(n => $"  {n.Kind.ToString().ToLowerInvariant(),-7} {n.Name}{(n.Kind == TypeGraphKind.Enum ? ": " + string.Join(", ", n.Values) : "")}").ToList().ForEach(_prompter.Print);

    private IEnumerable<string> FlowLines() =>
        _flows.Count == 0 ? ["(no flows declared)"]
        : _flows.SelectMany(f => new[] { $"  {f.Name}{(f.Name == State.ActiveFlow ? "  (active)" : "")}: heads {string.Join(", ", f.Heads)}; tails {string.Join(", ", f.Tails)}" }
            .Concat(f.Paths.Select(p => "    " + string.Join(" -> ", p.Nodes))));

    private void SetFlow(string? name)
    {
        if (name is null) _prompter.Print(State.ActiveFlow is { } a ? $"active flow: {a}" : "no active flow");
        else if (_flows.FirstOrDefault(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } flow) State.ActiveFlow = flow.Name;
        else _prompter.Print($"unknown flow '{name}'; known: {string.Join(", ", _flows.Select(f => f.Name))}");
    }

    private void ShowState() =>
        (State.Entries.Any() ? State.Entries : []).SelectMany(e => ValueFormatter.Lines(e.Value, "  ").Prepend(e.Label + ":")).DefaultIfEmpty("(empty)").ToList().ForEach(_prompter.Print);

    private void PickCommand()
    {
        if (Pick(_index.Entries, "Run which command?") is { } entry) Invoke(entry);
    }

    private void Command(string[] words)
    {
        var matches = _index.IsType(words[0]) ? (words.Length >= 2 ? _index.Find(words[0], words[1]) : []) : _index.Find(null, words[0]);
        if (matches.Count == 0) Unknown(words);
        else if ((matches.Count == 1 ? matches[0] : Pick(matches, "Which one?")) is { } entry) Invoke(entry);
    }

    private void Unknown(string[] words)
    {
        if (_index.IsType(words[0]) && words.Length < 2) _prompter.Print($"{words[0]} verbs: {string.Join(", ", _index.VerbNames(words[0]))}");
        else if (_index.IsType(words[0])) _prompter.Print($"{words[0]} has no verb '{words[1]}'; try: {string.Join(", ", _index.VerbNames(words[0]))}");
        else _prompter.Print($"unknown command '{words[0]}'; type `help`");
    }

    private CommandEntry? Pick(IReadOnlyList<CommandEntry> entries, string title)
    {
        var chosen = _prompter.Choose(title, entries.Select(m => m.ToString()).ToArray(), false);
        return chosen is null ? null : entries.First(m => m.ToString() == chosen[0]);
    }

    private void Invoke(CommandEntry entry)
    {
        var method = _model.Method(entry.Node.Name, entry.Verb.Signature) ?? throw new InvalidOperationException($"{entry} is not in the loaded assembly");
        Activate(entry);
        var target = method.IsStatic ? null : State.Resolve(method.DeclaringType!);
        if (!method.IsStatic && target is null) { _prompter.Print($"no {entry.Node.Name} to run this on yet; run a command that produces one"); return; }
        var args = ReadArguments(method, entry.Verb);
        if (args is null) { _prompter.Print("cancelled"); return; }
        var result = _dispatcher.Invoke(entry.Node.Name, entry.Verb.Signature, target, args);
        Report(entry, method, Awaited(result.Value), result.Outs);
    }

    // Starting a flow activates it; otherwise a command that lies on exactly one flow activates that flow.
    private void Activate(CommandEntry entry)
    {
        var started = entry.Verb.Annotations.Where(a => a.StartsWith("flow-start:")).Select(a => a["flow-start:".Length..]).FirstOrDefault();
        var onPath = _flows.Where(f => f.Paths.Any(p => p.Items.Any(i => i.Node == entry.Node.Name && i.Verb?.Signature == entry.Verb.Signature))).Select(f => f.Name).ToArray();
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

    private bool IsNounArgument(Type type) => _model.Graph.NodeByName(type.Name) is { Kind: TypeGraphKind.Noun };

    private FormResult NounArgument(ParameterInfo p)
    {
        var value = State.Resolve(p.ParameterType);
        if (value is null) _prompter.Print($"no {p.ParameterType.Name} available for '{p.Name}'");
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

    private void Report(CommandEntry entry, MethodInfo method, object? value, object?[] outs)
    {
        var names = method.GetParameters().Where(p => p.IsOut).Select(p => p.Name ?? "out").ToArray();
        var returnsValue = method.ReturnType != typeof(void) && method.ReturnType != typeof(Task);
        (returnsValue ? ValueFormatter.Lines(value) : []).ToList().ForEach(_prompter.Print);
        outs.Select((o, i) => (o, name: names[i])).ToList().ForEach(x => ValueFormatter.Lines(x.o, "  ").Select((l, n) => n == 0 ? $"{x.name}: {l.TrimStart()}" : l).ToList().ForEach(_prompter.Print));
        if (!returnsValue && outs.Length == 0) _prompter.Print("ok");
        new[] { value }.Concat(outs).Select(State.Observe).OfType<string>().ToList().ForEach(n => _prompter.Print($"note: {n}"));
    }
}
