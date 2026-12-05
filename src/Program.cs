// REPL SDK — M0 skeleton.
//
// Single multi-mode executable. Modes: grammar, generate, validate, interactive, inspect.
// Each mode is currently a stub that reports intent; real logic is added in M1+.
//
// All command-line parsing is delegated to the vendored Mono.Options library
// (src/MonoOptions/Mono.Options.cs): the first leftover (non-option) argument
// is the mode, and each mode's flags are registered on the shared OptionSet.
//
// Parsed values live in static fields (not locals): C# definite-assignment
// analysis does not track assignments made through the OptionSet lambda
// closures, so locals would report as unassigned at point of use.

using System;
using Mono.Options;

class Program
{
    static bool showVersion;
    static string? grammar;
    static string? graph;
    static string? assembly;
    static string? outPath;

    static string Version()
    {
        var v = typeof(Program).Assembly.GetName().Version;
        return v?.ToString() ?? "0.1.0";
    }

    static void Stub(string mode, string step, string detail) =>
        Console.WriteLine($"[stub] {mode}: {detail}  ({step})");

    static int Main(string[] args)
    {
        var set = new OptionSet
        {
            { "version|v", "Print the version and exit.", v => showVersion = v != null },
            { "grammar|g=", "Path to the JSON grammar file.", v => grammar = v },
            { "graph|G=", "Path to a type graph JSON artifact.", v => graph = v },
            { "assembly|a=", "Path to the compiled assembly.", v => assembly = v },
            { "out|o=", "Output path (file or directory).", v => outPath = v },
        };

        var leftover = set.Parse(args);
        var command = leftover.FirstOrDefault();

        if (showVersion)
        {
            Console.WriteLine($"REPL {Version()}");
            return 0;
        }

        switch (command)
        {
            case "grammar":
                Stub("grammar", "M2", $"--grammar {grammar} --out {outPath}");
                break;
            case "generate":
                Stub("generate", "M4", $"--grammar {grammar} --graph {graph} --out {outPath}");
                break;
            case "validate":
                Stub("validate", "M5", $"--assembly {assembly} --graph {graph}");
                break;
            case "interactive":
                Stub("interactive", "M7", $"--graph {graph} --assembly {assembly}");
                break;
            case "inspect":
                Stub("inspect", "M8", $"--assembly {assembly} --graph {graph}");
                break;
            default:
                Console.WriteLine($"REPL {Version()} — read, evaluate, print, loop.");
                Console.WriteLine("Usage: REPL <grammar|generate|validate|interactive|inspect> [options]");
                break;
        }

        return 0;
    }
}
