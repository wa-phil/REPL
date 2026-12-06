namespace REPL.Core;

/// <summary>
/// The interactive read-evaluate-print loop over a workspace of programs. Commands are `type verb` or a bare `verb` (aliases and any case);
/// when several programs offer the same word you are asked which one. Assemblies are added with `load` (a menu over the file system, rooted
/// at the working directory) or `load path`, and removed with `unload`.
/// </summary>
public sealed class Session
{
    public static readonly string[] Builtins = ["help", "types", "flows", "flow", "state", "history", "menu", "load", "unload", "assemblies", "rules", "cd", "pwd", "quit", "exit"];

    private readonly IPrompter _prompter;
    private readonly History _history;
    private readonly List<LoadedProgram> _programs = [];
    private CommandIndex _index = new([]);

    /// <summary>The directory `load` starts from; `cd` changes it for this session only.</summary>
    public string WorkingDirectory { get; private set; } = Directory.GetCurrentDirectory();

    public IReadOnlyList<LoadedProgram> Programs => _programs;

    /// <summary>The first program's state (single-program sessions).</summary>
    public StateStore State => _programs[0].State;

    public Session(IPrompter prompter, History? history = null)
    {
        _prompter = prompter;
        _history = history ?? new History();
    }

    /// <summary>A session that already holds one program, as built from an in-memory model.</summary>
    public Session(RuntimeModel model, REPL.Attributes.IReplDispatcher dispatcher, IPrompter prompter, History? history = null) : this(prompter, history) =>
        Add(new LoadedProgram(model.Assembly.GetName().Name ?? "assembly", null, model, dispatcher, prompter));

    private static readonly string[] SkippedDirectories = ["bin", "obj", "node_modules"];

    /// <summary>Values for a `[Suggest]` source: `assemblies` (loaded paths) or `files:&lt;glob&gt;` under the working directory; null for an unknown source.</summary>
    public IReadOnlyList<string>? Suggest(string source) =>
        source == "assemblies" ? _programs.Where(p => p.Path is not null).Select(p => p.Path!).ToArray()
        : source.StartsWith("files:") ? FindFiles(WorkingDirectory, source["files:".Length..], 4).Take(100).ToArray()
        : null;

    private static IEnumerable<string> FindFiles(string directory, string glob, int depth)
    {
        try
        {
            var here = Directory.GetFiles(directory, glob).OrderBy(f => f, StringComparer.OrdinalIgnoreCase);
            var below = depth == 0 ? [] : Directory.GetDirectories(directory)
                .Where(d => System.IO.Path.GetFileName(d) is { } n && !n.StartsWith('.') && !SkippedDirectories.Contains(n))
                .OrderBy(d => d, StringComparer.OrdinalIgnoreCase).SelectMany(d => FindFiles(d, glob, depth - 1));
            return here.Concat(below);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { return []; }
    }

    public LoadedProgram Add(LoadedProgram program)
    {
        program.Suggestions = Suggest;
        _programs.Add(program);
        _index = new CommandIndex(_programs.Select(p => (p.Name, p.Model.Graph)));
        return program;
    }

    private string Prompt => _programs.Select(p => p.State.ActiveFlow).FirstOrDefault(f => f is not null) is { } flow ? $"repl[{flow}]> " : "repl> ";

    /// <summary>Loads an assembly into its own collectible context; false (with a message) when it cannot be loaded.</summary>
    public bool Load(string path, string? ns = null)
    {
        var full = System.IO.Path.GetFullPath(ExpandHome(path), WorkingDirectory);
        if (!File.Exists(full)) { _prompter.Print($"not found: {full}"); return false; }
        LoadedAssembly? loaded = null;
        try
        {
            loaded = LoadedAssembly.Open(full);
            var model = new RuntimeModel(loaded.Assembly, ReflectionGraphBuilder.Build(loaded.Assembly, ns));
            var name = Unique(loaded.Assembly.GetName().Name ?? System.IO.Path.GetFileNameWithoutExtension(full));
            var program = Add(new LoadedProgram(name, full, model, RuntimeLoader.Dispatcher(model), _prompter, loaded));
            _prompter.Print($"loaded {name}: {model.Graph.Nodes.Count} node(s), {_index.Entries.Count(e => e.Source == name)} command(s)" + (model.Graph.Nodes.Count == 0 ? " (no [Node] types found)" : ""));
            return true;
        }
        catch (Exception ex)
        {
            loaded?.Dispose();
            _prompter.Print($"cannot load {full}: {ex.GetType().Name}: {ex.Message}" + (ex is GraphBuildException g ? "\n  " + string.Join("\n  ", g.Errors) : ""));
            return false;
        }
    }

    /// <summary>Expands a leading `~` to <paramref name="home"/> (the user profile by default).</summary>
    public static string ExpandHome(string path, string? home = null) =>
        path == "~" || path.StartsWith("~/") || path.StartsWith("~\\")
            ? System.IO.Path.Join(home ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), path[1..].TrimStart('/', '\\'))
            : path;

    // The rest of the line after the command word, so paths may contain spaces; surrounding quotes are removed.
    private static string? Argument(string line)
    {
        var trimmed = line.Trim();
        var space = trimmed.IndexOfAny([' ', '\t']);
        var rest = space < 0 ? "" : trimmed[(space + 1)..].Trim();
        return rest.Length == 0 ? null : rest.Length > 1 && rest[0] == rest[^1] && rest[0] is '"' or '\'' ? rest[1..^1] : rest;
    }

    private string Unique(string name) =>
        !_programs.Any(p => p.Name == name) ? name : Enumerable.Range(2, int.MaxValue - 2).Select(n => $"{name}#{n}").First(n => _programs.All(p => p.Name != n));

    private void Unload(string? name)
    {
        var program = _programs.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (program is null) { _prompter.Print(name is null ? "usage: unload <name>; see `assemblies`" : $"no loaded assembly '{name}'; loaded: {string.Join(", ", _programs.Select(p => p.Name))}"); return; }
        _programs.Remove(program);
        _index = new CommandIndex(_programs.Select(p => (p.Name, p.Model.Graph)));
        program.Dispose();
        _prompter.Print($"unloaded {program.Name}");
    }

    /// <summary>Runs until `quit` or end of input.</summary>
    public int Run()
    {
        _prompter.Print("REPL — type `help` for commands, `load` to add an assembly, Tab completes, Up/Down recall history.");
        Loop.Until(true, _ => ReadAndExecute(), alive => !alive);
        _programs.ToList().ForEach(p => p.Dispose());
        return 0;
    }

    private bool ReadAndExecute()
    {
        var line = _prompter.Command(Prompt, _history.Entries, new Completer(_index, Builtins));
        if (line is null) return false;
        _history.Add(line);
        return Execute(line);
    }

    /// <summary>Executes one input line; false means the session should end.</summary>
    public bool Execute(string line)
    {
        var words = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return true;
        try { return Dispatch(words, line); }
        catch (Exception ex)
        {
            _prompter.Print($"error: {ex.GetType().Name}: {ex.Message}");
            return true;
        }
    }

    private bool Dispatch(string[] words, string line)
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
            "load" => Done(() => LoadCommand(Argument(line))),
            "unload" => Done(() => Unload(words.Skip(1).FirstOrDefault())),
            "assemblies" => Done(ShowAssemblies),
            "rules" => Done(() => PluginLoader.Describe(RuleSet.Default, _prompter.Width).ToList().ForEach(_prompter.Print)),
            "cd" => Done(() => ChangeDirectory(Argument(line))),
            "pwd" => Done(() => _prompter.Print(WorkingDirectory)),
            _ => Done(() => Command(words)),
        };
    }

    private static bool Done(Action action)
    {
        action();
        return true;
    }

    private void LoadCommand(string? path)
    {
        var chosen = path ?? FileSystemMenu.Pick(_prompter, WorkingDirectory);
        if (chosen is null) _prompter.Print("cancelled");
        else Load(chosen);
    }

    private void ChangeDirectory(string? path)
    {
        var target = System.IO.Path.GetFullPath(ExpandHome(path ?? "~"), WorkingDirectory);
        if (Directory.Exists(target)) WorkingDirectory = target;
        else _prompter.Print($"no such directory: {target}");
    }

    private void ShowAssemblies() =>
        (_programs.Count == 0 ? ["(none loaded; use `load`)"] : _programs.Select(p => $"  {p.Name}  {p.Model.Graph.Nodes.Count} node(s)  {p.Path ?? "(in memory)"}").ToArray()).ToList().ForEach(_prompter.Print);

    private IEnumerable<string> Each(Func<LoadedProgram, IEnumerable<string>> lines) =>
        _programs.Count == 0 ? ["(no assemblies loaded; use `load`)"]
        : _programs.Count == 1 ? lines(_programs[0])
        : _programs.SelectMany(p => lines(p).Prepend($"[{p.Name}]"));

    private void Help()
    {
        _prompter.Print("Built-ins: " + string.Join(", ", Builtins));
        _prompter.Print("Commands (`type verb`, or just `verb`):");
        Each(p => new CommandIndex(p.Model.Graph).Entries.Select(e => $"  {e.Node.Name} {e.Verb.Signature}" + (e.Verb.Aliases.Count > 0 ? $"   (aliases: {string.Join(", ", e.Verb.Aliases)})" : ""))).ToList().ForEach(_prompter.Print);
    }

    private void Types() =>
        Each(p => p.Model.Graph.Nodes.Select(n => $"  {n.Kind.ToString().ToLowerInvariant(),-7} {n.Name}{(n.Kind == TypeGraphKind.Enum ? ": " + string.Join(", ", n.Values) : "")}")).ToList().ForEach(_prompter.Print);

    private IEnumerable<string> FlowLines() =>
        _programs.All(p => p.Flows.Count == 0) ? ["(no flows declared)"]
        : Each(p => p.Flows.SelectMany(f => new[] { $"  {f.Name}{(f.Name == p.State.ActiveFlow ? "  (active)" : "")}: heads {string.Join(", ", f.Heads)}; tails {string.Join(", ", f.Tails)}" }
            .Concat(f.Paths.Select(path => "    " + string.Join(" -> ", path.Nodes)))));

    private void SetFlow(string? name)
    {
        var known = _programs.SelectMany(p => p.Flows).Select(f => f.Name).Distinct().ToArray();
        if (name is null) _prompter.Print(_programs.Select(p => p.State.ActiveFlow).FirstOrDefault(f => f is not null) is { } a ? $"active flow: {a}" : "no active flow");
        else if (known.FirstOrDefault(f => f.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } flow) _programs.Where(p => p.Flows.Any(f => f.Name == flow)).ToList().ForEach(p => p.State.ActiveFlow = flow);
        else _prompter.Print($"unknown flow '{name}'; known: {string.Join(", ", known)}");
    }

    private void ShowState() =>
        Each(p => p.State.Entries.SelectMany(e => ValueFormatter.Lines(e.Value, "  ").Prepend(e.Label + ":")).DefaultIfEmpty("(empty)")).ToList().ForEach(_prompter.Print);

    private string Label(CommandEntry entry) => _programs.Count > 1 ? $"{entry} [{entry.Source}]" : entry.ToString();

    private void PickCommand()
    {
        if (Pick(_index.Entries, "Run which command?") is { } entry) Run(entry);
    }

    private CommandEntry? Pick(IReadOnlyList<CommandEntry> entries, string title)
    {
        var chosen = _prompter.Choose(title, entries.Select(Label).ToArray(), false);
        return chosen is null ? null : entries.First(m => Label(m) == chosen[0]);
    }

    private void Run(CommandEntry entry) => _programs.First(p => p.Name == entry.Source).Invoke(entry);

    private void Command(string[] words)
    {
        var matches = _index.IsType(words[0]) ? (words.Length >= 2 ? _index.Find(words[0], words[1]) : []) : _index.Find(null, words[0]);
        if (matches.Count == 0) Unknown(words);
        else if ((matches.Count == 1 ? matches[0] : Pick(matches, "Which one?")) is { } entry) Run(entry);
    }

    private void Unknown(string[] words)
    {
        if (_programs.Count == 0) _prompter.Print("nothing is loaded; use `load` to add an assembly");
        else if (_index.IsType(words[0]) && words.Length < 2) _prompter.Print($"{words[0]} verbs: {string.Join(", ", _index.VerbNames(words[0]))}");
        else if (_index.IsType(words[0])) _prompter.Print($"{words[0]} has no verb '{words[1]}'; try: {string.Join(", ", _index.VerbNames(words[0]))}");
        else _prompter.Print($"unknown command '{words[0]}'; type `help`");
    }
}
