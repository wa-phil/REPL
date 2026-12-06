using System.Diagnostics;

namespace REPL.Tests;

/// <summary>End-to-end CLI checks: exit codes and output for the grammar, extract and diff modes.</summary>
public sealed class CliTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("repl-cli").FullName;
    private static readonly string Samples = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "samples"));
    private const string Namespace = "REPL.Tests.Sample";

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static (int Code, string Out, string Err) Run(params string[] args)
    {
        var info = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        new[] { Path.Combine(AppContext.BaseDirectory, "REPL.dll") }.Concat(args).ToList().ForEach(info.ArgumentList.Add);
        using var p = Process.Start(info)!;
        var err = p.StandardError.ReadToEndAsync();
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit(60_000);
        return (p.ExitCode, output, err.Result);
    }

    private string TestAssembly => Path.Combine(AppContext.BaseDirectory, "REPL.Tests.dll");

    [Fact]
    public void Grammar_SampleGrammar_WritesGraph()
    {
        var (code, _, _) = Run("grammar", "--grammar", Path.Combine(Samples, "login.json"), "--out", Path.Combine(_dir, "g.json"));

        Assert.Equal(0, code);
        Assert.Contains("\"nodes\"", File.ReadAllText(Path.Combine(_dir, "g.json")));
    }

    [Fact]
    public void Grammar_InvalidGrammar_ExitsOneWithErrors()
    {
        var bad = Path.Combine(_dir, "bad.json");
        File.WriteAllText(bad, """{ "nouns": ["A"], "verbs": [ { "name": "V", "on": "Nope" } ] }""");

        var (code, _, err) = Run("grammar", "--grammar", bad, "--out", Path.Combine(_dir, "g.json"));

        Assert.Equal(1, code);
        Assert.Contains("receiver 'Nope'", err);
    }

    [Fact]
    public void Generate_SampleGrammar_WritesCompilableFiles()
    {
        var (code, _, _) = Run("generate", "--grammar", Path.Combine(Samples, "login.json"), "--out", _dir, "--namespace", "Demo");

        Assert.Equal(0, code);
        Assert.Contains("namespace Demo;", File.ReadAllText(Path.Combine(_dir, "User.g.cs")));
        Assert.True(File.Exists(Path.Combine(_dir, "Catalog.g.cs")));
    }

    [Fact]
    public void Generate_InvalidGrammar_ExitsOne()
    {
        var bad = Path.Combine(_dir, "bad.json");
        File.WriteAllText(bad, """{ "nouns": ["A"], "annotations": { "A": ["state:weird"] } }""");

        Assert.Equal(1, Run("generate", "--grammar", bad, "--out", Path.Combine(_dir, "o")).Code);
    }

    [Fact]
    public void Inspect_SampleGrammar_ListsNodesAndVerbs()
    {
        var (code, output, _) = Run("inspect", "--grammar", Path.Combine(Samples, "login.json"));

        Assert.Equal(0, code);
        Assert.Contains("noun User", output);
        Assert.Contains("Login(Credentials) -> Session  aliases: SignIn", output);
        Assert.Contains("enum Role", output);
        Assert.Contains("Flows (0)", output);
    }

    [Fact]
    public void Inspect_ShowsFlowPaths()
    {
        var (_, output, _) = Run("inspect", "--grammar", Path.Combine(Samples, "corpus", "flows.json"));

        Assert.Contains("signup: heads S; tails E", output);
        Assert.Contains("S -> E", output);
    }

    [Fact]
    public void Inspect_NoInput_ExitsTwo() => Assert.Equal(2, Run("inspect").Code);

    [Fact]
    public void UnknownMode_ExitsTwo() => Assert.Equal(2, Run("frobnicate").Code);

    [Fact]
    public void UnreadableAssembly_ReportsAReadableErrorNotAStackTrace()
    {
        var bad = Path.Combine(_dir, "bad.dll");
        File.WriteAllText(bad, "not an assembly");

        var (code, _, err) = Run("validate", "--assembly", bad);

        Assert.Equal(3, code);
        Assert.StartsWith("REPL : error REPL0999:", err.TrimStart());
        Assert.DoesNotContain("   at ", err);
    }

    [Fact]
    public void Grammar_MissingArgs_ExitsTwo() => Assert.Equal(2, Run("grammar").Code);

    [Fact]
    public void ExtractThenDiff_IsClean()
    {
        var spec = Path.Combine(_dir, "spec.json");
        Assert.Equal(0, Run("grammar", "--assembly", TestAssembly, "--namespace", Namespace, "--out", spec).Code);

        var (code, output, _) = Run("diff", "--grammar", spec, "--assembly", TestAssembly, "--namespace", Namespace);

        Assert.Equal(0, code);
        Assert.Contains("matches spec", output);
    }

    [Fact]
    public void Diff_DriftedSpec_ExitsOneAndNamesTheDifference()
    {
        var spec = Path.Combine(_dir, "spec.json");
        Run("grammar", "--assembly", TestAssembly, "--namespace", Namespace, "--out", spec);
        File.WriteAllText(spec, File.ReadAllText(spec).Replace("\"Admin\"", "\"Root\""));

        var (code, _, err) = Run("diff", "--grammar", spec, "--assembly", TestAssembly, "--namespace", Namespace);

        Assert.Equal(1, code);
        Assert.Contains("Role", err);
    }
}
