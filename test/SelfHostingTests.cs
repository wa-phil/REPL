using REPL.Core;

namespace REPL.Tests;

/// <summary>REPL pointed at itself: its own types, flows and verbs are the subject, the spec is checked in, and the CLI runs through the same verbs.</summary>
public sealed class SelfHostingTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("repl-self").FullName;
    private static readonly string Repl = Path.Combine(AppContext.BaseDirectory, "REPL.dll");
    private static readonly string Spec = Path.Combine(ConsumerBuildFixture.RepoRoot, "spec", "repl.json");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static (int Code, string Out, string Err) Cli(params string[] args) => ProcessRunner.Dotnet(args.Prepend(Repl));

    [Fact]
    public void REPL_ValidatesItself_AgainstItsCheckedInSpec()
    {
        var (code, output, error) = Cli("validate", "--assembly", Repl, "--grammar", Spec);

        Assert.True(code == 0, output + error);
        Assert.Contains("8 nodes, 4 rules, no violations", output);
    }

    [Fact]
    public void REPL_AlsoPassesItsOwnProjectRules_TheSameFileTheBuildStepUses()
    {
        var (code, output, error) = Cli("validate", "--assembly", Repl, "--grammar", Spec, "--rules", Path.Combine(ConsumerBuildFixture.RepoRoot, "spec", "repl.rules.json"));

        Assert.True(code == 0, output + error);
        Assert.Contains("8 nodes, 6 rules, no violations", output);
    }

    [Fact]
    public void TheCheckedInSpec_EqualsAFreshExtractionFromTheRunningTool()
    {
        var fresh = GrammarFromGraphBuilder.Build(ReflectionGraphBuilder.Build(typeof(Workbench).Assembly)).Serialize();

        Assert.True(File.ReadAllText(Spec).ReplaceLineEndings() == fresh.ReplaceLineEndings(),
            "spec/repl.json is out of date with REPL's own types and verbs. Regenerate it: " +
            "dotnet run --project src/REPL.csproj -- grammar --assembly src/bin/Debug/net10.0/REPL.dll --out spec/repl.json");
    }

    [Fact]
    public void Diff_OfTheToolAgainstItsOwnSpec_IsEmpty()
    {
        var (code, output, error) = Cli("diff", "--grammar", Spec, "--assembly", Repl);

        Assert.True(code == 0, output + error);
    }

    [Fact]
    public void ItsFlowsAreRealFlows_AllReachableAndImplemented()
    {
        var (code, output, _) = Cli("inspect", "flows", "--assembly", Repl);

        Assert.Equal(0, code);
        Assert.Contains("check: Workbench.Reflect(string,string,string) -> TypeGraph.Validate(CheckOptions)  [reachable]", output);
        Assert.Contains("author: Workbench.LoadGrammar(string) -> GrammaticalFile.Generate(string,string)  [reachable]", output);
        Assert.Contains("diff:", output);
        Assert.Contains("extract:", output);
        Assert.Contains("build: Workbench.LoadGrammar(string) -> TypeGraph.Validate(CheckOptions)  [reachable]", output);
    }

    [Fact]
    public void TheBuildFlow_HasARealInterstitialNode_AndTheSingletonAndEncodingRulesAreExercised()
    {
        var graph = ReflectionGraphBuilder.Build(typeof(Workbench).Assembly);
        var build = Assert.Single(FlowAnalysis.Analyze(graph), f => f.Name == "build");

        Assert.Equal(new[] { "Workbench", "GrammaticalFile", "TypeGraph" }, Assert.Single(build.Paths).Nodes);
        Assert.Contains("state:singleton", graph.NodeByName("Workbench")!.Annotations);
        Assert.Contains("encoding:Disable=list(code)", graph.NodeByName("CheckOptions")!.Annotations);
        Assert.Contains("encoding:Rules=list(path(file,*.json))", graph.NodeByName("CheckOptions")!.Annotations);
    }

    [Fact]
    public void CheckOptionsForm_RejectsMalformedRuleCodes_AndRePrompts()
    {
        var asm = typeof(Workbench).Assembly;
        var output = new StringWriter();
        var forms = new FormRunner(new PlainPrompter(new StringReader("\n\nbad code!\nORG1;ORG2\n"), output), new FormContext(ReflectionGraphBuilder.Build(asm), asm));

        var result = forms.Read(typeof(CheckOptions), "options");

        Assert.Equal(new CheckOptions(null, null, "ORG1;ORG2"), result.Value);
        Assert.Contains("'bad code!' is not a valid code", output.ToString());
    }

    [Fact]
    public void AMutatedSpec_FailsWithTheIncompleteImplementationError_AndDiffNamesTheMissingVerb()
    {
        var grammar = GrammaticalFile.Deserialize(File.ReadAllText(Spec));
        grammar.Verbs = [.. grammar.Verbs, new GrammarVerb { Name = "Audit", On = "TypeGraph" }];
        var edit = FlowEditor.Update(grammar.Serialize(), "check", [], ["TypeGraph.Audit"]);
        Assert.True(edit.Ok, string.Join("; ", edit.Errors));
        var mutated = Path.Combine(_dir, "mutated.json");
        File.WriteAllText(mutated, edit.Text);

        var validate = Cli("validate", "--assembly", Repl, "--grammar", mutated);
        var diff = Cli("diff", "--grammar", mutated, "--assembly", Repl);

        Assert.Equal(1, validate.Code);
        Assert.Contains("REPL0100: flow 'check': incomplete implementation; missing, head to tail: method TypeGraph.Audit()", validate.Err);
        Assert.Equal(1, diff.Code);
        Assert.Contains("missing: TypeGraph.Audit() — verb not implemented", diff.Err);
    }

    private string Subject() => TestCompiler.Compile(_dir, "SelfSubject",
        "using REPL.Attributes; namespace S; public sealed class Foo { } [Node] public sealed class Svc { [Verb] public Foo Bad() => new(); [Verb] public int Fine() => 1; }");

    [Fact]
    public void REPL_DrivesREPL_ReflectingAndValidatingAnotherAssemblyWithItsOwnCommands()
    {
        var input = string.Join("\n", "workbench reflect", Subject(), "", "", "typegraph validate", "", "", "", "typegraph inspect", "quit") + "\n";

        var (code, output, error) = ProcessRunner.Dotnet([Repl, "interactive", "--assembly", Repl], input);

        Assert.True(code == 0, output + error);
        Assert.Contains("loaded REPL: 8 node(s)", output);
        Assert.Contains("TypeGraph(1 nodes)", output);
        Assert.Contains("REPL : error REPL0001: Svc.Bad return: type 'Foo' is not a [Node], built-in or library type", output);
        Assert.Contains("noun Svc", output);
        Assert.Contains("(flow: check)", output);
    }

    [Fact]
    public void REPL_DrivesItself_GeneratingCodeFromAGrammar()
    {
        var grammar = Path.Combine(_dir, "g.json");
        File.WriteAllText(grammar, """{ "nouns": ["Desk"], "verbs": [ { "name": "Hello", "on": "Desk" } ] }""");

        var (code, output, error) = ProcessRunner.Dotnet([Repl, "interactive", "--assembly", Repl], $"workbench loadgrammar\n{grammar}\ngrammaticalfile generate\nDemo\ncatalog\nquit\n");

        Assert.True(code == 0, output + error);
        Assert.Contains("(flow: author)", output);
        Assert.Contains("Name: Catalog.g.cs", output);
        Assert.DoesNotContain("Desk.g.cs", output);
        Assert.DoesNotContain("Dispatcher.g.cs", output);
    }

    [Fact]
    public void TheToolsOwnTypes_AreNodesWithStableNames()
    {
        var graph = ReflectionGraphBuilder.Build(typeof(Workbench).Assembly);

        Assert.Equal(new[] { "CheckOptions", "DiffChange", "DiffEntry", "GeneratedFile", "GrammaticalFile", "TypeGraph", "Violation", "Workbench" }, graph.Nodes.Select(n => n.Name));
        Assert.Equal(TypeGraphKind.Enum, graph.NodeByName("DiffChange")!.Kind);
        Assert.Equal(TypeGraphKind.Record, graph.NodeByName("Violation")!.Kind);
    }
}
