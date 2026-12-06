using System.Reflection;
using REPL.Core;

namespace REPL.Tests;

/// <summary>[Suggest]: where a string input's values come from, wired from session state into forms; and the rule that asks for it.</summary>
public sealed class SuggestionTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("repl-suggest").FullName;
    private static readonly string Rules = Path.Combine(ConsumerBuildFixture.RepoRoot, "spec", "repl.rules.json");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private const string Tool = """
    #nullable enable
    using REPL.Attributes;
    namespace Sg;
    [Node, Tag("input")] public sealed record Request { [Suggest("files:*.json")] public string? Path { get; init; } public string Label { get; init; } = ""; }
    [Node]
    public sealed class Tool
    {
        [Verb] public string Open([Suggest("assemblies")] string target, [Suggest("assemblies")] string? extra) => $"{target}|{extra ?? "-"}";
        [Verb] public string Read([Suggest("files:*.txt")] string file) => $"read {System.IO.Path.GetFileName(file)}";
        [Verb] public string Odd([Suggest("nope")] string x) => x;
    }
    """;

    private string ToolDll(string name = "Tool") => TestCompiler.Compile(Directory.CreateDirectory(Path.Combine(_dir, name)).FullName, name, Tool);

    private static (Session Session, StringWriter Output) Start(string input)
    {
        var output = new StringWriter();
        return (new Session(new PlainPrompter(new StringReader(input), output)), output);
    }

    // ---- the attribute through reflection, code generation and the grammar ----

    [Fact]
    public void Reflection_RecordsParameterSuggestionsOnTheVerb_AndPropertySuggestionsOnTheRecord()
    {
        var graph = TestCompiler.Reflect(ToolDll(), "Sg");

        Assert.Equal(new[] { "suggest:extra=assemblies", "suggest:target=assemblies" }, graph.NodeByName("Tool")!.Verbs.Single(v => v.Name == "Open").Annotations);
        Assert.Equal(new[] { "suggest:Path=files:*.json", "tag:input" }, graph.NodeByName("Request")!.Annotations);
    }

    [Fact]
    public void CodeGeneration_PutsSuggestionsBackOnParametersAndProperties()
    {
        var reflected = TestCompiler.Reflect(ToolDll(), "Sg");
        var files = CodeGenerator.Generate(GrammarFromGraphBuilder.Build(reflected), "Sg");

        Assert.Contains("[Suggest(\"assemblies\")] string target", files.Single(f => f.Name == "Tool.g.cs").Content);
        Assert.Contains("[Suggest(\"files:*.json\")]", files.Single(f => f.Name == "Request.g.cs").Content);
        Assert.Empty(GraphDiff.Compare(reflected, TestCompiler.Reflect(TestCompiler.Compile(_dir, $"Regen{Guid.NewGuid():N}", files.Select(f => (f.Name, f.Content))), "Sg")));
    }

    [Theory]
    [InlineData("""{ "nouns": ["A"], "verbs": [ { "name": "V", "on": "A", "annotations": ["suggest:n=assemblies"], "inputs": [ { "name": "n", "type": "int" } ] } ] }""", "which is not a string input")]
    [InlineData("""{ "nouns": ["A"], "verbs": [ { "name": "V", "on": "A", "annotations": ["suggest:missing=assemblies"], "inputs": [ { "name": "n", "type": "string" } ] } ] }""", "names 'missing'")]
    [InlineData("""{ "nouns": ["A"], "verbs": [ { "name": "V", "on": "A", "annotations": ["suggest:n"], "inputs": [ { "name": "n", "type": "string" } ] } ] }""", "must look like suggest:Name=source")]
    [InlineData("""{ "records": [ { "name": "R", "fields": [ { "name": "F", "type": "int" } ] } ], "annotations": { "R": ["suggest:F=assemblies"] } }""", "which is not a string input")]
    [InlineData("""{ "nouns": ["A"], "annotations": { "A": ["suggest:F=assemblies"] } }""", "which is not a string input")]
    public void GrammarValidation_RejectsSuggestionsThatNameNoStringInput(string json, string expected) =>
        Assert.Contains(GrammarValidator.Validate(GrammaticalFile.Deserialize(json)), e => e.Contains(expected));

    // ---- entry: suggestions from session state ----

    [Fact]
    public void LoadedAssemblies_AreOfferedAsSuggestions_AndEnterTakesTheFirst()
    {
        var dll = ToolDll();
        var (session, output) = Start("tool open\n\n\n");
        session.Load(dll);

        session.Run();

        var text = output.ToString();
        Assert.Contains($"1) {dll}", text);
        Assert.Contains($"target: {dll}", text);
        Assert.Contains("extra: (none)", text);
        Assert.Contains($"{dll}|-", text);
    }

    [Fact]
    public void ATypedValue_IsAcceptedWhenItMatchesNoSuggestion_AndByNumberOrName()
    {
        var dll = ToolDll();
        var (session, output) = Start("tool open\n/somewhere/else.dll\n1\ntool open\n1\n" + dll + "\n");
        session.Load(dll);

        session.Run();

        var text = output.ToString();
        Assert.Contains($"/somewhere/else.dll|{dll}", text);
        Assert.Contains($"{dll}|{dll}", text);
    }

    [Fact]
    public void RichTerminal_EnterPicksTheHighlightedSuggestion_NoneIsOfferedForOptionalInputs_AndNewTextIsTheValue()
    {
        var dll = ToolDll();
        var term = new ScriptedTerminal(Keys.Script("tool open", Keys.Enter, Keys.Enter, Keys.Enter, "tool open", Keys.Enter, "/typed/path.dll", Keys.Enter, Keys.Down, Keys.Enter, Keys.Ctrl(ConsoleKey.D)), 100, 24);
        var session = new Session(new TerminalPrompter(term));
        session.Load(dll);

        session.Run();

        var screen = term.Output.ToString();
        Assert.Contains($"{dll}|-", screen);
        Assert.Contains($"/typed/path.dll|{dll}", screen);
        Assert.Contains("(type to filter, or enter a value)", screen);
    }

    [Fact]
    public void FileSuggestions_AreFoundUnderTheWorkingDirectory_SkippingBuildAndHiddenFolders()
    {
        var root = Directory.CreateDirectory(Path.Combine(_dir, "files")).FullName;
        new[] { "a.txt", "sub/b.txt", "bin/c.txt", "obj/d.txt", ".git/e.txt", "node_modules/f.txt", "sub/skip.md" }
            .ToList().ForEach(f => { Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(root, f))!); File.WriteAllText(Path.Combine(root, f), "x"); });
        var (session, output) = Start($"cd {root}\ntool read\nsub/b.txt\n");
        session.Load(ToolDll());

        session.Run();

        Assert.Equal(new[] { Path.Combine(root, "a.txt"), Path.Combine(root, "sub", "b.txt") }, session.Suggest("files:*.txt"));
        Assert.Contains("read b.txt", output.ToString());
    }

    [Fact]
    public void AnUnknownSource_SaysSo_AndFallsBackToTyping()
    {
        var (session, output) = Start("tool odd\nhello\n");
        session.Load(ToolDll());

        session.Run();

        Assert.Contains("(no suggestions: unknown source 'nope')", output.ToString());
        Assert.Contains("x (string): ", output.ToString());
        Assert.Null(session.Suggest("nope"));
    }

    [Fact]
    public void RecordFields_UseTheirSourceToo()
    {
        var asm = Assembly.LoadFrom(ToolDll("Fields"));
        var forms = new FormRunner(new PlainPrompter(new StringReader("1\nok\n"), new StringWriter()),
            new FormContext(ReflectionGraphBuilder.Build(asm), asm, s => s == "files:*.json" ? ["/spec/a.json"] : null));

        var request = forms.Read(asm.GetType("Sg.Request")!, "req");

        Assert.True(request.Ok);
        Assert.Equal("/spec/a.json", asm.GetType("Sg.Request")!.GetProperty("Path")!.GetValue(request.Value));
    }

    // ---- flows only stick when the command succeeds ----

    private const string Flows = """
    using REPL.Attributes;
    namespace Fl;
    [Node, StateSingleton] public sealed class Desk
    {
        [Command, FlowStart("order")] public string Open(string customer) => $"opened {customer}";
        [Command, FlowStart("order")] public string Break() => throw new System.InvalidOperationException("nope");
    }
    """;

    [Fact]
    public void AFailedOrCancelledCommand_DoesNotLeaveAFlowActive_ASuccessfulOneDoes()
    {
        var asm = Assembly.LoadFrom(TestCompiler.Compile(_dir, $"Fl{Guid.NewGuid():N}", Flows));
        var model = new RuntimeModel(asm, ReflectionGraphBuilder.Build(asm, "Fl"));
        var output = new StringWriter();
        var session = new Session(model, RuntimeLoader.Dispatcher(model), new PlainPrompter(new StringReader(""), output));

        session.Execute("desk break");
        Assert.Null(session.State.ActiveFlow);
        session.Execute("desk open");
        Assert.Null(session.State.ActiveFlow);
        Assert.Contains("cancelled", output.ToString());

        var ok = new Session(model, RuntimeLoader.Dispatcher(model), new PlainPrompter(new StringReader("Ann\n"), output));
        ok.Execute("desk open");
        Assert.Equal("order", ok.State.ActiveFlow);
        Assert.Contains("(flow: order)", output.ToString());
    }

    // ---- the prompter contract ----

    [Fact]
    public void PlainPrompter_ChooseOrType_FollowsTheContract()
    {
        string? Ask(string answer, bool optional = false) => new PlainPrompter(new StringReader(answer + "\n"), new StringWriter()).ChooseOrType("t", ["one", "two"], optional);

        Assert.Equal("one", Ask(""));
        Assert.Equal("", Ask("", optional: true));
        Assert.Equal("two", Ask("2"));
        Assert.Equal("two", Ask("TWO"));
        Assert.Equal("/new/path", Ask("/new/path"));
        Assert.Null(new PlainPrompter(new StringReader(""), new StringWriter()).ChooseOrType("t", ["one"]));
    }

    [Fact]
    public void MenuView_FreeText_AcceptsTheTypedFilterOnlyWhenNothingMatches()
    {
        Assert.Equal(new[] { "zzz" }, MenuView.Run(new ScriptedTerminal(Keys.Script("zzz", Keys.Enter)), ["one", "two"], freeText: true).Chosen);
        Assert.Equal(new[] { "two" }, MenuView.Run(new ScriptedTerminal(Keys.Script("tw", Keys.Enter)), ["one", "two"], freeText: true).Chosen);
        Assert.Empty(MenuView.Run(new ScriptedTerminal(Keys.Script("zzz", Keys.Enter)), ["one", "two"]).Chosen);
    }

    // ---- the blank-path failure from the field report ----

    [Fact]
    public void WorkbenchReflect_WithABlankAssembly_IsRejectedByTheEncodingBeforeItRuns()
    {
        var asm = typeof(Workbench).Assembly;
        var model = new RuntimeModel(asm, ReflectionGraphBuilder.Build(asm));
        var output = new StringWriter();

        new Session(model, RuntimeLoader.Dispatcher(model), new PlainPrompter(new StringReader("workbench reflect\n\n\n\n"), output)).Run();

        Assert.Contains("'' is not a valid assembly path", output.ToString());
        Assert.Contains("cancelled", output.ToString());
        Assert.DoesNotContain("(flow: check)", output.ToString());
    }

    // ---- the rule that would have caught it ----

    private string Subject(string source) => TestCompiler.Compile(_dir, $"Subj{Guid.NewGuid():N}", source);

    [Fact]
    public void TheStructuralRule_FlagsEveryStringInputWithoutAnEncoding_AndPassesOnceTheyHaveOne()
    {
        var bad = Subject("using REPL.Attributes; namespace S; [Node] public sealed class T { [Verb] public string Load(string path, string label, int count) => path; }");
        var good = Subject("using REPL.Attributes; namespace S; [Node] public sealed class T { [Verb] public string Load([Encoding(\"path(file)\")] string path, [Encoding(\"text\")] string label, int count) => path; }");

        var failing = ProcessRunner.Dotnet([Path.Combine(AppContext.BaseDirectory, "REPL.dll"), "validate", "--assembly", bad, "--rules", Rules]);
        var passing = ProcessRunner.Dotnet([Path.Combine(AppContext.BaseDirectory, "REPL.dll"), "validate", "--assembly", good, "--rules", Rules]);

        Assert.Equal(1, failing.Code);
        Assert.Contains("SELF001: T.Load(string,string,int) 'path': a string input must say what it encodes", failing.Err);
        Assert.Contains("'label'", failing.Err);
        Assert.DoesNotContain("'count'", failing.Err);
        Assert.Equal(0, passing.Code);
    }

    [Fact]
    public void TheStructuralRule_AppliesToTaggedInputRecordsOnly_SoOutputsAreNotFlagged()
    {
        var subject = Subject("using REPL.Attributes; namespace S; [Node, Tag(\"input\")] public sealed record In(string Path); [Node] public sealed record Out(string Path);");

        var result = ProcessRunner.Dotnet([Path.Combine(AppContext.BaseDirectory, "REPL.dll"), "validate", "--assembly", subject, "--rules", Rules]);

        Assert.Equal(1, result.Code);
        Assert.Contains("SELF002: In.Path", result.Err);
        Assert.DoesNotContain("Out.Path", result.Err);
    }

    [Fact]
    public void TheNewTemplateOptions_AreValidated()
    {
        var errors = Assert.Throws<RuleConfigurationException>(() => JsonRules.Parse("""
        { "rules": [
          { "id": "a", "code": "A1", "kind": "require-annotation", "select": "nodes", "nameMatches": "x", "require": "r" },
          { "id": "b", "code": "B1", "kind": "require-annotation", "select": "params", "nameMatches": "(", "require": "r" },
          { "id": "c", "code": "C1", "kind": "require-annotation", "select": "widgets", "require": "r" } ] }
        """)).Errors;

        Assert.Contains(errors, e => e.Contains("apply only to params and fields"));
        Assert.Contains(errors, e => e.Contains("\"nameMatches\" is not a valid regular expression"));
        Assert.Contains(errors, e => e.Contains("\"select\" must be one of nodes, verbs, params, fields"));
    }

    [Fact]
    public void ThePathRule_RequiresAPathEncoding_NotJustAnyEncoding()
    {
        string Run(string annotation, string name = "path") => ProcessRunner.Dotnet(
            [Path.Combine(AppContext.BaseDirectory, "REPL.dll"), "validate", "--rules", Rules, "--assembly",
             Subject($"using REPL.Attributes; namespace P; [Node] public sealed class T {{ [Verb] public string Load({annotation} string {name}) => {name}; }}")]).Err;

        Assert.Contains("SELF003: T.Load(string) 'path'", Run("[Encoding(\"text\")]"));
        Assert.Contains("requires annotation 'encoding:path=path(*' or 'encoding:path=list(path(*'", Run("[Encoding(\"text\")]"));
        Assert.DoesNotContain("SELF003", Run("[Encoding(\"path(file)\")]"));
        Assert.DoesNotContain("SELF003", Run("[Encoding(\"list(path(assembly))\")]"));
        Assert.DoesNotContain("SELF003", Run("[Encoding(\"text\")]", "label"));
    }

    [Fact]
    public void ThePathRule_AppliesToInputRecordFieldsToo()
    {
        var subject = Subject("using REPL.Attributes; namespace P; [Node, Tag(\"input\")] public sealed record In([property: Encoding(\"text\")] string Spec, [property: Encoding(\"path(file)\")] string Rules);");

        var result = ProcessRunner.Dotnet([Path.Combine(AppContext.BaseDirectory, "REPL.dll"), "validate", "--rules", Rules, "--assembly", subject]);

        Assert.Equal(1, result.Code);
        Assert.Contains("SELF004: In.Spec", result.Err);
        Assert.DoesNotContain("SELF004: In.Rules", result.Err);
    }

    [Fact]
    public void RequireAny_IsValidated_AndExclusiveWithRequire() =>
        Assert.Contains("not both", Assert.Throws<RuleConfigurationException>(() => JsonRules.Parse(
            """{ "rules": [ { "id": "a", "code": "A1", "kind": "require-annotation", "select": "params", "require": "x", "requireAny": ["y"] } ] }""")).Errors.Single());
}
