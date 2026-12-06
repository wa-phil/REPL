using System.Text.RegularExpressions;
using REPL.Core;

namespace REPL.Tests;

/// <summary>Builds every tool through the single tools/tools.sln, once, and exposes where the outputs are.</summary>
public sealed class ToolsBuild
{
    public static string Root { get; } = Path.Combine(ConsumerBuildFixture.RepoRoot, "tools");
    public static string Solution { get; } = Path.Combine(Root, "tools.sln");

    private static readonly Lazy<(int Code, string Output)> Built = new(() =>
    {
        var (code, output, error) = ProcessRunner.Dotnet(["build", Solution, "-c", "Release", "-nologo"], timeoutMs: 280_000);
        return (code, output + error);
    });

    public static string Dll(string tool)
    {
        Assert.True(Built.Value.Code == 0, Built.Value.Output);
        return Path.Combine(Root, tool, "bin", "Release", "net10.0", $"{tool}.dll");
    }
}

/// <summary>tools/CommandsMD: spec first, generated partial types, hand-written bodies, and the REPL gates over all three.</summary>
[Collection("ReleaseBuilds")]
public sealed class ToolTests : IDisposable
{
    private const string Tool = "CommandsMD";
    private readonly string _dir = Directory.CreateTempSubdirectory("repl-tool").FullName;
    private static readonly string Repl = Path.Combine(AppContext.BaseDirectory, "REPL.dll");
    private static readonly string ToolDir = Path.Combine(ToolsBuild.Root, Tool);
    private static readonly string RootPage = Path.Combine(ConsumerBuildFixture.RepoRoot, "commands.md");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static (int Code, string Out, string Err) RunTool(params string[] args) => ProcessRunner.Dotnet(args.Prepend(ToolsBuild.Dll(Tool)));

    // ---- layout ----

    [Fact]
    public void ThereIsExactlyOneToolsSolution_AndEveryToolProjectIsInIt()
    {
        var solutions = Directory.GetFiles(ToolsBuild.Root, "*.sln*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(ToolsBuild.Root, f)).ToArray();
        var projects = Directory.GetFiles(ToolsBuild.Root, "*.csproj", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(ToolsBuild.Root, f)).ToArray();
        var text = File.ReadAllText(ToolsBuild.Solution).Replace('\\', '/');

        Assert.Equal(new[] { "tools.sln" }, solutions);
        Assert.All(projects, p => Assert.Contains(p.Replace('\\', '/'), text));
        Assert.Contains($"{Tool}/{Tool}.csproj", projects.Select(p => p.Replace('\\', '/')));
    }

    // ---- every tool documents itself ----

    private static IEnumerable<string> ToolNames() =>
        Directory.GetDirectories(ToolsBuild.Root).Where(d => Directory.GetFiles(d, "*.csproj").Length == 1).Select(d => Path.GetFileName(d)!).OrderBy(n => n, StringComparer.Ordinal);

    [Fact]
    public void EveryTool_HasACommandsMdAtItsRoot_GeneratedFromItsOwnAssembly_AndEveryValueTakingOptionIsEncoded()
    {
        var tools = ToolNames().ToArray();
        Assert.Contains(Tool, tools);

        tools.ToList().ForEach(name =>
        {
            var page = Path.Combine(ToolsBuild.Root, name, "commands.md");
            var fresh = Path.Combine(_dir, $"{name}.md");
            var json = Path.Combine(_dir, $"{name}.json");
            Assert.True(File.Exists(page), $"tools/{name}/commands.md is missing. Generate it: dotnet tools/{Tool}/bin/Release/net10.0/{Tool}.dll --assembly tools/{name}/bin/Release/net10.0/{name}.dll --markdown tools/{name}/commands.md");
            var run = RunTool("--assembly", ToolsBuild.Dll(name), "--markdown", fresh, "--json", json);
            Assert.True(run.Code == 0, $"{name} must be describable (static BuildOptionSet(), Meta() and [CliMode] methods): {run.Err}");
            Assert.True(File.ReadAllText(page).ReplaceLineEndings() == File.ReadAllText(fresh).ReplaceLineEndings(), $"tools/{name}/commands.md is out of date with the tool's real command line; regenerate it with the command above.");
            Assert.StartsWith($"# {name}(1)", File.ReadAllText(fresh));
            var unencoded = System.Text.Json.JsonDocument.Parse(File.ReadAllText(json)).RootElement.GetProperty("options").EnumerateArray()
                .Where(o => o.GetProperty("takesValue").GetString() != "none" && o.GetProperty("encoding").ValueKind == System.Text.Json.JsonValueKind.Null)
                .Select(o => o.GetProperty("switches")[0].GetString());
            Assert.Empty(unencoded);
        });
    }

    // ---- spec first ----

    [Fact]
    public void TheGeneratedTypes_AreExactlyWhatREPLGeneratesFromTheSpec()
    {
        var model = Path.Combine(ToolDir, "spec", "model.json");
        var generated = Path.Combine(_dir, "gen");

        var run = ProcessRunner.Dotnet([Repl, "generate", "--grammar", model, "--out", generated, "--namespace", Tool, "--emit", "types,partial"]);

        Assert.Equal(0, run.Code);
        var checkedIn = Directory.GetFiles(Path.Combine(ToolDir, "Generated"), "*.g.cs").Select(Path.GetFileName).Order().ToArray();
        Assert.Equal(checkedIn, Directory.GetFiles(generated).Select(Path.GetFileName).Order().ToArray());
        Assert.All(checkedIn, f => Assert.True(
            File.ReadAllText(Path.Combine(generated, f!)).ReplaceLineEndings() == File.ReadAllText(Path.Combine(ToolDir, "Generated", f!)).ReplaceLineEndings(),
            $"Generated/{f} is out of date with spec/model.json. Regenerate: dotnet run --project src/REPL.csproj -- generate --grammar tools/{Tool}/spec/model.json --out tools/{Tool}/Generated --namespace {Tool} --emit types,partial"));
    }

    [Fact]
    public void WithoutTheHandWrittenHalf_TheCompilerRefusesToBuild_IncompleteImplementationAtCompileTime()
    {
        var files = Directory.GetFiles(Path.Combine(ToolDir, "Generated"), "*.g.cs").Select(f => (Path.GetFileName(f), File.ReadAllText(f))).ToArray();

        var ex = Assert.ThrowsAny<Exception>(() => TestCompiler.Compile(_dir, "NoBodies", files));

        Assert.Contains("CS8795", ex.Message);
        Assert.Contains("RenderMarkdown", ex.Message);
        Assert.Contains("Load", ex.Message);
    }

    [Fact]
    public void TheBuiltTool_DiffsCleanAgainstItsSpec_AndPassesREPLsRules()
    {
        var model = Path.Combine(ToolDir, "spec", "model.json");
        var rules = Path.Combine(ConsumerBuildFixture.RepoRoot, "spec", "repl.rules.json");

        var diff = ProcessRunner.Dotnet([Repl, "diff", "--grammar", model, "--assembly", ToolsBuild.Dll(Tool)]);
        var validate = ProcessRunner.Dotnet([Repl, "validate", "--assembly", ToolsBuild.Dll(Tool), "--grammar", model, "--rules", rules]);

        Assert.True(diff.Code == 0, diff.Err + diff.Out);
        Assert.True(validate.Code == 0, validate.Err + validate.Out);
        Assert.Contains("no violations", validate.Out);
    }

    [Fact]
    public void TheToolsOwnDescription_EqualsTheCommandLineSpecWrittenBeforeTheTool()
    {
        var described = RunTool("describe").Out;

        Assert.True(File.ReadAllText(Path.Combine(ToolDir, "spec", "commands.json")).ReplaceLineEndings() == described.ReplaceLineEndings(),
            $"The tool's command line no longer matches spec/commands.json. If the change is intended, update the spec: dotnet tools/{Tool}/bin/Release/net10.0/{Tool}.dll describe > tools/{Tool}/spec/commands.json");
    }

    // ---- the pipeline ----

    [Fact]
    public void TheRootCommandsMd_IsWhatTheToolMakesOfTheREPLAssembly()
    {
        var fresh = Path.Combine(_dir, "fresh.md");

        Assert.Equal(0, RunTool("--assembly", Repl, "--markdown", fresh).Code);

        Assert.True(File.ReadAllText(RootPage).ReplaceLineEndings() == File.ReadAllText(fresh).ReplaceLineEndings(),
            $"commands.md is out of date with REPL's command line. Regenerate: dotnet build src/REPL.csproj -c Release && dotnet tools/{Tool}/bin/Release/net10.0/{Tool}.dll --assembly src/bin/Release/net10.0/REPL.dll --markdown commands.md");
    }

    [Fact]
    public void AnAssemblyGivesTheJsonAndTheMarkdown_AndTheJsonIsExactlyWhatREPLPrints()
    {
        var json = Path.Combine(_dir, "a.json");
        var md = Path.Combine(_dir, "a.md");

        Assert.Equal(0, RunTool("--assembly", Repl, "--json", json, "--markdown", md).Code);

        Assert.Equal(ProcessRunner.Dotnet([Repl, "commands"]).Out, File.ReadAllText(json));
        Assert.Equal(File.ReadAllText(md), RunTool("--input", json).Out);
        Assert.Equal(File.ReadAllText(md), RunTool("--assembly", Repl).Out);
    }

    [Fact]
    public void JsonOnly_AndMarkdownOnly_WriteJustThatFile()
    {
        var json = Path.Combine(_dir, "only.json");
        var md = Path.Combine(_dir, "only.md");

        var onlyJson = RunTool("--assembly", Repl, "--json", json);
        var onlyMd = RunTool("--assembly", Repl, "--markdown", md);

        Assert.Equal(0, onlyJson.Code);
        Assert.Equal("", onlyJson.Out);
        Assert.Equal(0, onlyMd.Code);
        Assert.Equal("", onlyMd.Out);
        Assert.StartsWith("{", File.ReadAllText(json));
        Assert.StartsWith("# REPL(1)", File.ReadAllText(md));
    }

    [Fact]
    public void ReflectingAndReSerialising_ReproducesTheDescribersTextForTheToolItself()
    {
        var json = Path.Combine(_dir, "self.json");

        Assert.Equal(0, RunTool("--assembly", ToolsBuild.Dll(Tool), "--json", json).Code);

        Assert.Equal(File.ReadAllText(Path.Combine(ToolDir, "spec", "commands.json")), File.ReadAllText(json));
    }

    [Fact]
    public void ThePage_HasTheManPageSections_InOrder()
    {
        var md = File.ReadAllText(RootPage);
        var headings = Regex.Matches(md, @"^## (.+)$", RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToArray();

        Assert.StartsWith("# REPL(1)", md);
        Assert.Equal(new[] { "NAME", "SYNOPSIS", "DESCRIPTION", "MODES", "OPTIONS", "EXIT STATUS", "EXAMPLES" }, headings);
        Assert.Contains("### `interactive` (default)", md);
        Assert.Contains("| `--assembly`, `-a` |", md);
        Assert.Contains("Repeatable in `interactive`.", md);
    }

    [Fact]
    public void WithNeitherJsonNorMarkdown_TheManPageGoesToStandardOutput() =>
        Assert.StartsWith("# REPL(1)", RunTool("--assembly", Repl).Out);

    // ---- markdown escaping ----

    private const string Awkward = """
    { "program": "Odd|Name", "version": "1", "summary": "Does a|b and <things>.", "description": "Use *stars* and _scores_ with `code | pipe` and a `lone tick.",
      "defaultMode": "go",
      "modes": [ { "name": "go", "summary": "Go <fast>.", "synopsis": "odd go --glob <glob> | more", "isDefault": true, "examples": ["odd go `x`"], "options": ["--glob"] } ],
      "options": [ { "switches": ["--glob", "-g"], "takesValue": "required", "valueName": "glob", "encoding": "text",
                     "description": "Match <glob> like *.json or a|b, quote `x|y`, [link](x) and a `lone backtick.", "modes": ["go"], "repeatableIn": ["go"] } ],
      "exitCodes": [ { "code": 0, "meaning": "ok | fine" } ], "examples": ["odd ```fenced```"] }
    """;

    [Fact]
    public void Tables_SurviveHostileText_PipesGlobsAndBackticks()
    {
        var input = Path.Combine(_dir, "odd.json");
        File.WriteAllText(input, Awkward);

        var run = RunTool("--input", input);

        Assert.Equal(0, run.Code);
        // Every table row has exactly as many unescaped pipes as its own header row.
        var lines = run.Out.Split('\n');
        var pipes = (string row) => Regex.Matches(row, @"(?<!\\)\|").Count;
        var tables = lines.Select((l, i) => (l, i)).Where(x => x.l.StartsWith("| ---")).Select(x => (Header: lines[x.i - 1], Rows: lines.Skip(x.i + 1).TakeWhile(r => r.StartsWith('|')).ToArray())).ToArray();
        Assert.True(tables.Length >= 3);
        Assert.All(tables, t => Assert.All(t.Rows, r => Assert.Equal(pipes(t.Header), pipes(r))));
        Assert.Contains(@"Match &lt;glob&gt; like \*.json or a\|b, quote `x\|y`", run.Out);
        Assert.Contains(@"\[link\](x) and a \`lone backtick.", run.Out);
        Assert.Contains("`Odd|Name` — Does a|b and &lt;things&gt;.", run.Out);
        Assert.Contains("ok \\| fine", run.Out);
        Assert.Contains("````text", run.Out);
    }

    // ---- behaviour at the edges ----

    [Fact]
    public void Errors_AreReportedWithTheDocumentedExitCodes()
    {
        var bad = Path.Combine(_dir, "bad.json");
        File.WriteAllText(bad, """{ "nothing": true }""");
        var broken = Path.Combine(_dir, "broken.json");
        File.WriteAllText(broken, "{ not json");

        Assert.Equal(2, RunTool().Code);
        Assert.Equal(2, RunTool("--assembly", Repl, "--input", bad).Code);
        Assert.Equal(2, RunTool("--assembly", Path.Combine(_dir, "missing.dll")).Code);
        Assert.Equal(1, RunTool("--assembly", bad).Code);
        Assert.Contains("is not a managed assembly", RunTool("--assembly", bad).Err);
        var attributes = typeof(REPL.Attributes.NodeAttribute).Assembly.Location;
        Assert.Equal(1, RunTool("--assembly", attributes).Code);
        Assert.Contains("has no [CliMode] methods", RunTool("--assembly", attributes).Err);
        Assert.Equal(2, RunTool("--input", Path.Combine(_dir, "missing.json")).Code);
        Assert.Equal(2, RunTool("--bogus").Code);
        Assert.Equal(2, RunTool("frobnicate").Code);
        Assert.Equal(1, RunTool("--input", bad).Code);
        Assert.Equal(1, RunTool("--input", broken).Code);
        Assert.Contains("not a commands.json", RunTool("--input", bad).Err);
    }

    [Fact]
    public void VersionAndHelp_WorkWithoutInput()
    {
        Assert.Equal("CommandsMD 0.1.0.0", RunTool("--version").Out.Trim());
        var help = RunTool("--help");
        Assert.Equal(0, help.Code);
        Assert.Contains("--input, -i <file>", help.Out);
    }

    // ---- REPL drives the tool ----

    [Fact]
    public void REPL_LoadsTheToolAndRunsItsGeneratedVerbsAsCommands()
    {
        var input = $"load {ToolsBuild.Dll(Tool)}\ncatalog reflect\n{Repl}\ncommandcatalog rendermarkdown\nquit\n";

        var (code, output, error) = ProcessRunner.Dotnet([Repl], input);

        Assert.True(code == 0, output + error);
        Assert.Contains("loaded CommandsMD: 5 node(s), 4 command(s)", output);
        Assert.Contains("(flow: generate)", output);
        Assert.Contains("# REPL(1)", output);
        Assert.Contains("## EXIT STATUS", output);
    }
}
