// REPL SDK — single multi-mode executable. Modes: grammar, diff, generate, validate, inspect
// and interactive (all implemented).
//
// All command-line parsing is delegated to the vendored Mono.Options library
// (MonoOptions/Mono.Options.cs at the repo root): the first leftover (non-option) argument
// is the mode, and each mode's flags are registered on the shared OptionSet.
//
// Parsed values live in static fields (not locals): C# definite-assignment
// analysis does not track assignments made through the OptionSet lambda
// closures, so locals would report as unassigned at point of use.

using System;
using Mono.Options;
using REPL.Core;

class Program
{
    static bool showVersion;
    static bool showHelp;
    static string? grammar;
    static string? graph;
    static string? assembly;
    static readonly List<string> assemblyList = new();
    static string? outPath;
    static string? ns;
    static string? references;
    static readonly List<string> fromEndpoints = new();
    static readonly List<string> toEndpoints = new();
    static bool ignoreNullability;
    static bool listRules;
    static readonly List<string> ruleFiles = new();
    static readonly List<string> disabledCodes = new();
    static string? emit;
    static string? historyFile;

    static string Version()
    {
        var v = typeof(Program).Assembly.GetName().Version;
        return v?.ToString() ?? "0.1.0";
    }

    static void Stub(string mode, string step, string detail) =>
        Console.WriteLine($"[stub] {mode}: {detail}  ({step})");

    static TypeGraph? ReflectGraph()
    {
        if (string.IsNullOrEmpty(assembly))
        {
            Console.Error.WriteLine("--assembly <dll> is required.");
            return null;
        }
        if (!File.Exists(assembly))
        {
            Console.Error.WriteLine($"Assembly not found: {assembly}");
            return null;
        }
        using var inspector = AssemblyInspector.Open(assembly, references?.Split(';', StringSplitOptions.RemoveEmptyEntries));
        return ReflectionGraphBuilder.Build(inspector.Assembly, ns);
    }

    static int ExtractGrammarCommand()
    {
        var reflected = ReflectGraph();
        if (reflected is null || string.IsNullOrEmpty(outPath))
            return reflected is null ? 2 : Fail("extracting a grammar requires --out <file>.");
        var spec = GrammarFromGraphBuilder.Build(reflected).Serialize();
        WriteGraphArtifact(outPath, spec, "grammar.json");
        Console.WriteLine($"REPL grammar: extracted {reflected.Nodes.Count} nodes — wrote {outPath}");
        return 0;
    }

    static RuleSet BuildRules() => ruleFiles.Aggregate(RuleSet.Default, (set, file) => set.With(PluginLoader.Load(file).ToArray()));

    static int ValidateCommand()
    {
        var rules = BuildRules();
        if (listRules)
        {
            PluginLoader.Describe(rules).ToList().ForEach(Console.WriteLine);
            return 0;
        }
        if (string.IsNullOrEmpty(assembly) || !File.Exists(assembly)) return Fail("validate requires an existing --assembly <dll>.");
        using var inspector = AssemblyInspector.Open(assembly, references?.Split(';', StringSplitOptions.RemoveEmptyEntries));
        var reflected = ReflectionGraphBuilder.Build(inspector.Assembly, ns);
        TypeGraph? spec = null;
        if (!string.IsNullOrEmpty(grammar))
        {
            if (!File.Exists(grammar)) return Fail($"Grammar file not found: {grammar}");
            try { spec = GrammarGraphBuilder.Build(GrammaticalFile.Deserialize(File.ReadAllText(grammar))); }
            catch (GrammarException ex)
            {
                ex.Errors.ToList().ForEach(e => Console.Error.WriteLine($"REPL : error REPL0000: {e}"));
                return 1;
            }
        }
        var disabled = disabledCodes.ToHashSet();
        var violations = RuleEngine.Run(reflected, spec, inspector.Assembly, rules, disabled);
        violations.ToList().ForEach(v => Console.Error.WriteLine(v));
        if (disabled.Count > 0) Console.WriteLine($"REPL validate: disabled {string.Join(", ", disabled.OrderBy(c => c, StringComparer.Ordinal))}");
        Console.WriteLine(violations.Count == 0
            ? $"REPL validate: {reflected.Nodes.Count} nodes, {rules.Rules.Count} rules, no violations."
            : $"REPL validate: {violations.Count} violation(s).");
        return violations.Count == 0 ? 0 : 1;
    }

    static GenerateParts EmitParts() =>
        string.IsNullOrEmpty(emit) ? GenerateParts.All
        : emit.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => Enum.Parse<GenerateParts>(p, ignoreCase: true)).Aggregate((GenerateParts)0, (a, b) => a | b);

    static int InteractiveCommand()
    {
        var rich = !Console.IsInputRedirected && !Console.IsOutputRedirected;
        IPrompter prompter = rich ? new TerminalPrompter(new ConsoleTerminal()) : new PlainPrompter(Console.In, Console.Out);
        var history = string.IsNullOrEmpty(historyFile) ? new History() : History.Load(historyFile);
        var session = new Session(prompter, history);
        return assemblyList.All(a => session.Load(a, ns)) ? session.Run() : 2;
    }

    static int GenerateCommand()
    {
        if (string.IsNullOrEmpty(grammar) || !File.Exists(grammar) || string.IsNullOrEmpty(outPath))
            return Fail("generate requires an existing --grammar <file> and --out <directory>.");
        try
        {
            var files = CodeGenerator.Generate(GrammaticalFile.Deserialize(File.ReadAllText(grammar)), ns ?? "Generated", EmitParts());
            Directory.CreateDirectory(outPath);
            files.ToList().ForEach(f => File.WriteAllText(Path.Combine(outPath, f.Name), f.Content));
            Console.WriteLine($"REPL generate: wrote {files.Count} file(s) to {outPath}");
            return 0;
        }
        catch (GrammarException ex)
        {
            ex.Errors.ToList().ForEach(e => Console.Error.WriteLine($"error: {e}"));
            return 1;
        }
    }

    static int InspectCommand()
    {
        TypeGraph? target;
        try
        {
            target = !string.IsNullOrEmpty(grammar) && File.Exists(grammar) ? GrammarGraphBuilder.Build(GrammaticalFile.Deserialize(File.ReadAllText(grammar)))
                : !string.IsNullOrEmpty(graph) && File.Exists(graph) ? TypeGraphSerializer.Deserialize(File.ReadAllText(graph))
                : !string.IsNullOrEmpty(assembly) ? ReflectGraph()
                : null;
        }
        catch (GrammarException ex)
        {
            ex.Errors.ToList().ForEach(e => Console.Error.WriteLine($"error: {e}"));
            return 1;
        }
        if (target is null) return Fail("inspect requires one existing input: --grammar <file>, --graph <file>, or --assembly <dll>.");
        Console.Write(InspectReport.Render(target));
        return 0;
    }

    // inspect flows | inspect flow show|add|update|remove NAME — edits go to the grammar file (or --out).
    static int FlowCommand(string[] args)
    {
        var (verb, name) = (args[0], args.Skip(1).FirstOrDefault());
        if (verb == "flows" || verb == "flow" && args.Length > 1 && args[1] == "show")
            return ShowFlows(verb == "flows" ? null : args.Skip(2).FirstOrDefault());
        if (verb != "flow" || args.Length < 3 || args[1] is not ("add" or "update" or "remove"))
            return Fail("usage: inspect flows | inspect flow show NAME | inspect flow add|update NAME --from X --to Y | inspect flow remove NAME");
        if (string.IsNullOrEmpty(grammar) || !File.Exists(grammar)) return Fail("flow edits change the grammar file; pass an existing --grammar <file>.");
        var text = File.ReadAllText(grammar);
        var flow = args[2];
        var edit = args[1] switch
        {
            "add" => FlowEditor.Add(text, flow, fromEndpoints, toEndpoints),
            "update" => FlowEditor.Update(text, flow, fromEndpoints, toEndpoints),
            _ => FlowEditor.Remove(text, flow),
        };
        edit.Errors.ToList().ForEach(e => Console.Error.WriteLine($"REPL : error REPL0500: {e}"));
        if (!edit.Ok) return 1;
        File.WriteAllText(string.IsNullOrEmpty(outPath) ? grammar : outPath, edit.Text);
        edit.Messages.ToList().ForEach(Console.WriteLine);
        Console.WriteLine($"REPL inspect: flow '{flow}' {args[1] switch { "add" => "added", "update" => "updated", _ => "removed" }}.");
        return 0;
    }

    static int ShowFlows(string? name)
    {
        var spec = !string.IsNullOrEmpty(grammar) && File.Exists(grammar) ? GrammarGraphBuilder.Build(GrammaticalFile.Deserialize(File.ReadAllText(grammar))) : null;
        var actual = !string.IsNullOrEmpty(assembly) ? ReflectGraph() : null;
        if (spec is null && actual is null) return Fail("pass --grammar <file> and/or --assembly <dll>.");
        var lines = name is null ? FlowEditor.List(spec ?? actual!) : FlowEditor.Show(spec ?? actual!, name, spec is null ? null : actual);
        lines.ToList().ForEach(Console.WriteLine);
        return name is not null && lines.Count == 1 && lines[0].StartsWith("unknown flow") ? 1 : 0;
    }

    // Options that only mean something to a specific mode: given without a mode they are almost certainly a forgotten mode word.
    static List<string> StrayOptions() => new[]
    {
        (grammar, "--grammar"), (graph, "--graph"), (outPath, "--out"), (emit, "--emit"), (references, "--references"),
        (fromEndpoints.FirstOrDefault(), "--from"), (toEndpoints.FirstOrDefault(), "--to"), (ruleFiles.FirstOrDefault(), "--rules"),
        (disabledCodes.FirstOrDefault(), "--disable"), (listRules ? "x" : null, "--list-rules"), (ignoreNullability ? "x" : null, "--ignore-nullability"),
    }.Where(o => o.Item1 is not null).Select(o => o.Item2).ToList();

    static int Usage(OptionSet set)
    {
        Console.WriteLine($"REPL {Version()} — read, evaluate, print, loop.");
        Console.WriteLine("Usage: REPL [mode] [options]");
        Console.WriteLine("Modes: interactive (default: a session; `load` adds assemblies from the file system), grammar, diff, generate, validate, inspect");
        Console.WriteLine("Options:");
        set.WriteOptionDescriptions(Console.Out);
        return 0;
    }

    static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        return 2;
    }

    static int DiffCommand()
    {
        if (string.IsNullOrEmpty(grammar) || !File.Exists(grammar))
            return Fail("diff requires an existing --grammar <file>.");
        var implementation = ReflectGraph();
        if (implementation is null) return 2;
        TypeGraph specGraph;
        try { specGraph = GrammarGraphBuilder.Build(GrammaticalFile.Deserialize(File.ReadAllText(grammar))); }
        catch (GrammarException ex)
        {
            ex.Errors.ToList().ForEach(e => Console.Error.WriteLine($"error: {e}"));
            return 1;
        }
        var entries = GraphDiff.Compare(specGraph, implementation, ignoreNullability);
        entries.ToList().ForEach(e => Console.Error.WriteLine($"error: {e}"));
        Console.WriteLine(entries.Count == 0
            ? "REPL diff: implementation matches spec."
            : $"REPL diff: {entries.Count} difference(s).");
        return entries.Count == 0 ? 0 : 1;
    }

    static int GrammarCommand()
    {
        if (!string.IsNullOrEmpty(assembly)) return ExtractGrammarCommand();
        if (string.IsNullOrEmpty(grammar) || string.IsNullOrEmpty(outPath))
        {
            Console.Error.WriteLine("grammar mode requires --grammar <file> and --out <file>.");
            return 2;
        }

        if (!File.Exists(grammar))
        {
            Console.Error.WriteLine($"Grammar file not found: {grammar}");
            return 2;
        }

        var grammarFile = GrammaticalFile.Deserialize(File.ReadAllText(grammar));
        TypeGraph graph;
        try { graph = GrammarGraphBuilder.Build(grammarFile); }
        catch (GrammarException ex)
        {
            ex.Errors.ToList().ForEach(e => Console.Error.WriteLine($"error: {e}"));
            return 1;
        }
        var json = TypeGraphSerializer.Serialize(graph);
        WriteGraphArtifact(outPath, json);

        Console.WriteLine($"REPL grammar: {graph.Nodes.Count} nodes — wrote {outPath}");
        return 0;
    }

    static void WriteGraphArtifact(string outPath, string json, string defaultName = "graph.json")
    {
        if (!outPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            outPath = Path.Combine(outPath, defaultName);
        var dir = Path.GetDirectoryName(outPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(outPath, json);
    }

    static int Main(string[] args)
    {
        try { return Run(args); }
        catch (GraphBuildException ex)
        {
            ex.Errors.ToList().ForEach(e => Console.Error.WriteLine($"REPL : error REPL0400: {e}"));
            return 1;
        }
        catch (GrammarException ex)
        {
            ex.Errors.ToList().ForEach(e => Console.Error.WriteLine($"REPL : error REPL0000: {e}"));
            return 1;
        }
        catch (RuleConfigurationException ex)
        {
            ex.Errors.ToList().ForEach(e => Console.Error.WriteLine($"REPL : error REPL0902: {e}"));
            return 2;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"REPL : error REPL0999: {ex.GetType().Name}: {ex.Message}");
            if (Environment.GetEnvironmentVariable("REPL_DEBUG") is not null) Console.Error.WriteLine(ex);
            return 3;
        }
    }

    static int Run(string[] args)
    {
        var set = new OptionSet
        {
            { "version|v", "Print the version and exit.", v => showVersion = v != null },
            { "help|h|?", "Print usage and exit.", v => showHelp = v != null },
            { "grammar|g=", "Path to the JSON grammar file.", v => grammar = v },
            { "graph|G=", "Path to a type graph JSON artifact.", v => graph = v },
            { "assembly|a=", "Path to the compiled assembly.", v => { assembly = v; assemblyList.Add(v); } },
            { "out|o=", "Output path (file or directory).", v => outPath = v },
            { "references|r=", "Semicolon-separated extra dependency assemblies (with --assembly).", v => references = v },
            { "from=", "With `inspect flow add|update`: a flow head, `Type` or `Type.Verb` (repeatable).", v => fromEndpoints.Add(v) },
            { "to=", "With `inspect flow add|update`: a flow tail, `Type` or `Type.Verb` (repeatable).", v => toEndpoints.Add(v) },
            { "ignore-nullability", "With diff: compare as if reference-type nullability annotations did not exist.", v => ignoreNullability = v != null },
            { "rules=", "With validate: a rule file (.json templates, or a plugin assembly with IRule classes); repeatable.", v => ruleFiles.Add(v) },
            { "disable=", "With validate: a rule code to switch off (repeatable); unknown codes are an error.", v => disabledCodes.Add(v) },
            { "list-rules", "With validate: print the rule catalog and exit.", v => listRules = v != null },
            { "emit=", "With generate: comma-separated parts to emit: types, catalog, dispatcher (default all).", v => emit = v },
            { "history=", "With interactive: file that persists command history.", v => historyFile = v },
            { "namespace|n=", "Only include [Node] types in this namespace (with --assembly).", v => ns = v },
        };

        var leftover = set.Parse(args);
        var command = leftover.FirstOrDefault();

        if (showVersion)
        {
            Console.WriteLine($"REPL {Version()}");
            return 0;
        }
        if (showHelp || command == "help") return Usage(set);

        switch (command)
        {
            case "grammar":
                return GrammarCommand();
            case "diff":
                return DiffCommand();
            case "generate":
                return GenerateCommand();
            case "validate":
                return ValidateCommand();
            case "interactive":
                return InteractiveCommand();
            case "inspect":
                return leftover.Count > 1 ? FlowCommand(leftover.Skip(1).ToArray()) : InspectCommand();
            case null:
                return StrayOptions() is { Count: > 0 } stray
                    ? Fail($"No mode given, but {string.Join(", ", stray)} belong to a mode; say which: grammar, diff, generate, validate, inspect. (Without a mode, REPL starts an interactive session.)")
                    : InteractiveCommand();
            default:
                return Fail($"Unknown mode '{command}'. Modes: grammar, diff, generate, validate, interactive (the default), inspect; try --help.");
        }

        return 0;
    }
}
