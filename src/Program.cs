// REPL SDK — single multi-mode executable. Modes: interactive (the default), grammar, diff, generate, validate, inspect.
// grammar, diff, generate, validate and the inspect report run through the annotated verbs of Workbench / TypeGraph / GrammaticalFile (the
// tool's own self-description); flow editing, --list-rules and the interactive session itself use their own code.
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
using Mono.Options.Describe;
using REPL.Attributes;
using REPL.Core;

class Program
{
    // The tool's own operations (see Workbench): every mode below runs through these annotated verbs.
    static readonly Workbench workbench = new();
    static bool showVersion;
    static bool showHelp;
    // Each option's value lives in a static field; [Encoding] says what the value is (the command-line description is generated from this).
    [Encoding("path(file,*.json)")] static string? grammar;
    [Encoding("path(file,*.json)")] static string? graph;
    [Encoding("path(assembly)")] static string? assembly;
    [Encoding("path(assembly)")] static readonly List<string> assemblyList = new();
    [Encoding("path(any)")] static string? outPath;
    [Encoding("text")] static string? ns;
    [Encoding("list(path(assembly))")] static string? references;
    [Encoding("text")] static readonly List<string> fromEndpoints = new();
    [Encoding("text")] static readonly List<string> toEndpoints = new();
    static bool ignoreNullability;
    static bool listRules;
    [Encoding("path(file)")] static readonly List<string> ruleFiles = new();
    [Encoding("code")] static readonly List<string> disabledCodes = new();
    [Encoding("list(code,sep=',')")] static string? emit;
    [Encoding("path(file)")] static string? historyFile;

    static string Version()
    {
        var v = typeof(Program).Assembly.GetName().Version;
        return v?.ToString() ?? "0.1.0";
    }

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
        return workbench.Reflect(assembly, ns, references);
    }

    static int ExtractGrammarCommand()
    {
        var reflected = ReflectGraph();
        if (reflected is null || string.IsNullOrEmpty(outPath))
            return reflected is null ? 2 : Fail("extracting a grammar requires --out <file>.");
        var spec = reflected.ExtractGrammar().Serialize();
        WriteGraphArtifact(outPath, spec, "grammar.json");
        Console.WriteLine($"REPL grammar: extracted {reflected.Nodes.Count} nodes — wrote {outPath}");
        return 0;
    }

    [CliMode("validate", "Read an assembly, build its type graph and enforce the rules; a violation exits non-zero.",
        Synopsis = "REPL validate --assembly DLL [--grammar FILE] [--rules FILE]... [--disable CODE]...", Examples = ["REPL validate --assembly App.dll --grammar spec/app.json --rules spec/app.rules.json", "REPL validate --list-rules"])]
    static int ValidateCommand()
    {
        var options = CheckOptions.Of(grammar, ruleFiles, disabledCodes);
        var rules = options.BuildRuleSet();
        if (listRules)
        {
            PluginLoader.Describe(rules).ToList().ForEach(Console.WriteLine);
            return 0;
        }
        if (string.IsNullOrEmpty(assembly) || !File.Exists(assembly)) return Fail("validate requires an existing --assembly <dll>.");
        if (!string.IsNullOrEmpty(grammar) && !File.Exists(grammar)) return Fail($"Grammar file not found: {grammar}");
        var reflected = workbench.Reflect(assembly, ns, references);
        var disabled = options.DisabledCodes();
        var violations = reflected.Validate(options);
        violations.ToList().ForEach(v => Console.Error.WriteLine(v));
        if (disabled.Count > 0) Console.WriteLine($"REPL validate: disabled {string.Join(", ", disabled.OrderBy(c => c, StringComparer.Ordinal))}");
        Console.WriteLine(violations.Count == 0
            ? $"REPL validate: {reflected.Nodes.Count} nodes, {rules.Rules.Count} rules, no violations."
            : $"REPL validate: {violations.Count} violation(s).");
        return violations.Count == 0 ? 0 : 1;
    }

    [CliMode("interactive", "Start a session: menus, forms, history and tab completion; `load` adds assemblies from the file system.",
        IsDefault = true, Synopsis = "REPL [interactive] [--assembly DLL]... [--namespace NS] [--history FILE]", Examples = ["REPL", "REPL --assembly App.dll"])]
    static int InteractiveCommand()
    {
        var rich = !Console.IsInputRedirected && !Console.IsOutputRedirected;
        IPrompter prompter = rich ? new TerminalPrompter(new ConsoleTerminal()) : new PlainPrompter(Console.In, Console.Out);
        var history = string.IsNullOrEmpty(historyFile) ? new History() : History.Load(historyFile);
        var session = new Session(prompter, history);
        return assemblyList.All(a => session.Load(a, ns)) ? session.Run() : 2;
    }

    [CliMode("generate", "Generate C# from a grammar: types, a catalog, and a dispatcher.",
        Synopsis = "REPL generate --grammar FILE --out DIR [--namespace NS] [--emit PARTS]", Examples = ["REPL generate --grammar spec/app.json --out Generated --namespace App --emit types,partial"])]
    static int GenerateCommand()
    {
        if (string.IsNullOrEmpty(grammar) || !File.Exists(grammar) || string.IsNullOrEmpty(outPath))
            return Fail("generate requires an existing --grammar <file> and --out <directory>.");
        try
        {
            var files = workbench.LoadGrammar(grammar).Generate(ns ?? "Generated", emit);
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

    [CliMode("inspect", "Print a graph's nodes, verbs and flows, or list and edit flows in a grammar file.",
        Synopsis = "REPL inspect (--grammar FILE | --graph FILE | --assembly DLL) | REPL inspect flows | REPL inspect flow (show|add|update|remove) NAME",
        Examples = ["REPL inspect --assembly App.dll", "REPL inspect flow add signup --grammar spec/app.json --from User --to Session"])]
    static int InspectCommand()
    {
        TypeGraph? target;
        try
        {
            target = !string.IsNullOrEmpty(grammar) && File.Exists(grammar) ? workbench.LoadGrammar(grammar).ToGraph()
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
        Console.Write(target.Inspect());
        return 0;
    }

    // inspect flows | inspect flow show|add|update|remove NAME — edits go to the grammar file (or --out).
    [CliMode("inspect", "Print a graph's nodes, verbs and flows, or list and edit flows in a grammar file.")]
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
        var spec = !string.IsNullOrEmpty(grammar) && File.Exists(grammar) ? workbench.LoadGrammar(grammar).ToGraph() : null;
        var actual = !string.IsNullOrEmpty(assembly) ? ReflectGraph() : null;
        if (spec is null && actual is null) return Fail("pass --grammar <file> and/or --assembly <dll>.");
        var lines = name is null ? FlowEditor.List(spec ?? actual!) : FlowEditor.Show(spec ?? actual!, name, spec is null ? null : actual);
        lines.ToList().ForEach(Console.WriteLine);
        return name is not null && lines.Count == 1 && lines[0].StartsWith("unknown flow") ? 1 : 0;
    }

    // Options that belong to some mode but not the default one: given without a mode they are almost certainly a forgotten mode word.
    static List<string> StrayOptions(string[] args)
    {
        var description = Describe();
        var given = args.Where(a => a.StartsWith('-')).Select(a => a.TrimStart('-').Split('=')[0]).ToHashSet();
        return description.Options
            .Where(o => o.Modes.Count > 0 && !o.Modes.Contains(description.DefaultMode ?? "") && o.Switches.Any(sw => given.Contains(sw.TrimStart('-'))))
            .Select(o => o.Switches[0]).ToList();
    }

    static int Usage()
    {
        var d = Describe();
        Console.WriteLine($"REPL {Version()} — {d.Meta.Summary}");
        Console.WriteLine("Usage: REPL [mode] [options]");
        Console.WriteLine("Modes:");
        TextTable.Format(d.Modes.Select(m => new[] { m.Name + (m.IsDefault ? " (default)" : ""), m.Summary }).ToArray(), Console.IsOutputRedirected ? 100 : Math.Max(60, Console.WindowWidth), "  ").ToList().ForEach(Console.WriteLine);
        Console.WriteLine("Options:");
        TextTable.Format(d.Options.Select(o => new[] { string.Join(", ", o.Switches) + (o.TakesValue == "none" ? "" : $" <{o.ValueName}>"), o.Description + (o.Modes.Count == 0 ? "" : $" ({string.Join(", ", o.Modes)})") }).ToArray(), Console.IsOutputRedirected ? 100 : Math.Max(60, Console.WindowWidth), "  ").ToList().ForEach(Console.WriteLine);
        return 0;
    }

    [CliMode("commands", "Describe REPL's own command line as JSON (modes, switches, values, exit codes), generated by reflection.",
        Synopsis = "REPL commands [--out FILE]", Examples = ["REPL commands --out docs/commands.json"])]
    static int CommandsCommand()
    {
        var json = Describe().ToJson() + "\n";
        if (string.IsNullOrEmpty(outPath)) Console.Write(json);
        else File.WriteAllText(outPath, json);
        return 0;
    }

    static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        return 2;
    }

    [CliMode("diff", "Compare a grammar (the specification) with an assembly (the implementation) in both directions.",
        Synopsis = "REPL diff --grammar FILE --assembly DLL", Examples = ["REPL diff --grammar spec/app.json --assembly App.dll"])]
    static int DiffCommand()
    {
        if (string.IsNullOrEmpty(grammar) || !File.Exists(grammar))
            return Fail("diff requires an existing --grammar <file>.");
        var implementation = ReflectGraph();
        if (implementation is null) return 2;
        var entries = implementation.Diff(grammar, ignoreNullability);
        entries.ToList().ForEach(e => Console.Error.WriteLine($"error: {e}"));
        Console.WriteLine(entries.Count == 0
            ? "REPL diff: implementation matches spec."
            : $"REPL diff: {entries.Count} difference(s).");
        return entries.Count == 0 ? 0 : 1;
    }

    [CliMode("grammar", "Build a type graph from a grammar, or extract the grammar from an assembly.",
        Synopsis = "REPL grammar --grammar FILE --out FILE | REPL grammar --assembly DLL --out FILE",
        Examples = ["REPL grammar --grammar spec/app.json --out graph.json", "REPL grammar --assembly App.dll --out spec/app.json"])]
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

        var grammarFile = workbench.LoadGrammar(grammar);
        TypeGraph graph;
        try { graph = grammarFile.ToGraph(); }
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
        finally { workbench.Dispose(); }
    }

    static OptionSet BuildOptionSet() => new()
    {
        { "version|v", "Print the version and exit.", v => showVersion = v != null },
        { "help|h|?", "Print usage and exit.", v => showHelp = v != null },
        { "grammar|g=", "The JSON grammar file: the specification.", v => grammar = v },
        { "graph|G=", "A type graph JSON artifact.", v => graph = v },
        { "assembly|a=", "A compiled assembly. An interactive session accepts several and loads each.", v => { assembly = v; assemblyList.Add(v); } },
        { "out|o=", "Where to write the result: a file, or a directory when several files are written.", v => outPath = v },
        { "references|r=", "Extra dependency assemblies, as an encoded list, for reading --assembly.", v => references = v },
        { "from=", "A flow head: `Type` or `Type.Verb`. Repeatable.", v => fromEndpoints.Add(v) },
        { "to=", "A flow tail: `Type` or `Type.Verb`. Repeatable.", v => toEndpoints.Add(v) },
        { "ignore-nullability", "Compare as if reference-type nullability annotations did not exist.", v => ignoreNullability = v != null },
        { "rules=", "A rule file: `.json` templates, or an assembly with IRule classes. Repeatable.", v => ruleFiles.Add(v) },
        { "disable=", "A rule code to switch off. Repeatable; an unknown code is an error.", v => disabledCodes.Add(v) },
        { "list-rules", "Print the rule catalog and exit.", v => listRules = v != null },
        { "emit=", "The parts to generate: types, catalog, dispatcher; add `partial` for partial verb declarations (default: all).", v => emit = v },
        { "history=", "A file that persists command history between sessions.", v => historyFile = v },
        { "namespace|n=", "Only [Node] types in this namespace; also the namespace of generated code.", v => ns = v },
    };

    static CliMeta Meta() => new("REPL", Version(), "Typed grammar, type graph and build-time rule enforcement.",
        "REPL reads a project's compiled assemblies, builds a type graph, and enforces rules over it. With no mode it starts an interactive session. "
        + "Every mode but `interactive` reads files and exits with a status that makes it usable as a build step.",
        [(0, "Success: no violations, no drift, or the session ended normally."), (1, "Rule violations, spec drift, or invalid input files."),
         (2, "Usage error: a missing or unknown option, a forgotten mode, or an unreadable input."), (3, "An unexpected error (set REPL_DEBUG for the stack trace).")],
        ["REPL", "REPL --assembly bin/Debug/net10.0/App.dll", "REPL validate --assembly App.dll --grammar spec/app.json", "REPL commands --out docs/commands.json"]);

    static CommandLineDescription Describe() => OptionSetDescriber.Describe(BuildOptionSet(), typeof(Program), Meta());

    static int Run(string[] args)
    {
        var set = BuildOptionSet();
        var leftover = set.Parse(args);
        var command = leftover.FirstOrDefault();

        if (showVersion)
        {
            Console.WriteLine($"REPL {Version()}");
            return 0;
        }
        if (showHelp || command == "help") return Usage();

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
            case "commands":
                return CommandsCommand();
            case "inspect":
                return leftover.Count > 1 ? FlowCommand(leftover.Skip(1).ToArray()) : InspectCommand();
            case null:
                return StrayOptions(args) is { Count: > 0 } stray
                    ? Fail($"No mode given, but {string.Join(", ", stray)} belong to a mode; say which: grammar, diff, generate, validate, inspect. (Without a mode, REPL starts an interactive session.)")
                    : InteractiveCommand();
            default:
                return Fail($"Unknown mode '{command}'. Modes: grammar, diff, generate, validate, interactive (the default), inspect; try --help.");
        }
    }
}
