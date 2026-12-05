// REPL SDK — M0 skeleton.
//
// Single multi-mode executable. Modes: grammar, generate, validate, interactive, inspect.
// Each mode is currently a stub that reports intent; real logic is added in M1+.
// Uses minimal manual arg parsing so the M0 build has no third-party dependency.

using System;

string Version()
{
    var v = typeof(Program).Assembly.GetName().Version;
    return v?.ToString() ?? "0.1.0";
}

string? Opt(string name)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

void Stub(string mode, string step, string detail) =>
    Console.WriteLine($"[stub] {mode}: {detail}  ({step})");

if (args.Contains("--version") || args.Contains("-v"))
{
    Console.WriteLine($"REPL {Version()}");
    return;
}

var command = args.FirstOrDefault();
switch (command)
{
    case "grammar":
        Stub("grammar", "M2", $"--grammar {Opt("--grammar")} --out {Opt("--out")}");
        break;
    case "generate":
        Stub("generate", "M4", $"--grammar {Opt("--grammar")} --graph {Opt("--graph")} --out {Opt("--out")}");
        break;
    case "validate":
        Stub("validate", "M5", $"--assembly {Opt("--assembly")} --graph {Opt("--graph")}");
        break;
    case "interactive":
        Stub("interactive", "M7", $"--graph {Opt("--graph")} --assembly {Opt("--assembly")}");
        break;
    case "inspect":
        Stub("inspect", "M8", $"--assembly {Opt("--assembly")} --graph {Opt("--graph")}");
        break;
    case null:
    default:
        Console.WriteLine($"REPL {Version()} — read, evaluate, print, loop.");
        Console.WriteLine("Usage: REPL <grammar|generate|validate|interactive|inspect> [options]");
        break;
}

return;
