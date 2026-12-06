using REPL.Core;

namespace REPL.Tests;

public sealed class FlowEditorTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("repl-flow").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static readonly string[] Start = ["Start"];
    private static readonly string[] End = ["End"];

    // The same grammar in four layouts; edits must preserve whichever one a file uses.
    private const string Compact = """{"nouns":["Start","Mid","End"],"verbs":[{"name":"Begin","on":"Start","outputs":[{"name":"r","type":"Mid","returns":true}]},{"name":"Next","on":"Mid","outputs":[{"name":"r","type":"End","returns":true}]}]}""";

    private const string Pretty = """
    {
      "nouns": ["Start", "Mid", "End"],
      "verbs": [
        {
          "name": "Begin",
          "on": "Start",
          "outputs": [ { "name": "r", "type": "Mid", "returns": true } ]
        },
        {
          "name": "Next",
          "on": "Mid",
          "outputs": [ { "name": "r", "type": "End", "returns": true } ]
        }
      ]
    }
    """;

    private const string WithAnnotations = """
    {
      "nouns": ["Start", "Mid", "End"],
      "annotations": {
        "Mid": ["state:singleton"]
      },
      "verbs": [
        { "name": "Begin", "on": "Start", "annotations": ["command"], "outputs": [ { "name": "r", "type": "Mid", "returns": true } ] },
        { "name": "Next", "on": "Mid", "outputs": [ { "name": "r", "type": "End", "returns": true } ] }
      ]
    }
    """;

    private const string Tabs = "{\n\t\"nouns\": [\"Start\", \"Mid\", \"End\"],\n\t\"verbs\": [\n\t\t{ \"name\": \"Begin\", \"on\": \"Start\", \"outputs\": [ { \"name\": \"r\", \"type\": \"Mid\", \"returns\": true } ] },\n\t\t{ \"name\": \"Next\", \"on\": \"Mid\", \"outputs\": [ { \"name\": \"r\", \"type\": \"End\", \"returns\": true } ] }\n\t]\n}\n";

    public static TheoryData<string> Layouts() => new(Compact, Pretty, WithAnnotations, Tabs);

    private static FlowEdit Ok(FlowEdit edit)
    {
        Assert.True(edit.Ok, string.Join("; ", edit.Errors));
        return edit;
    }

    [Theory]
    [MemberData(nameof(Layouts))]
    public void AddThenRemove_RestoresTheFileByteForByte_ForTypeEndpoints(string original)
    {
        var added = Ok(FlowEditor.Add(original, "signup", Start, End));

        Assert.NotEqual(original, added.Text);
        Assert.Equal(original, Ok(FlowEditor.Remove(added.Text, "signup")).Text);
    }

    [Theory]
    [MemberData(nameof(Layouts))]
    public void AddThenRemove_RestoresTheFileByteForByte_ForVerbEndpoints(string original)
    {
        var added = Ok(FlowEditor.Add(original, "signup", ["Start.Begin"], ["Mid.Next"]));

        Assert.Equal(original, Ok(FlowEditor.Remove(added.Text, "signup")).Text);
    }

    [Theory]
    [MemberData(nameof(Layouts))]
    public void AddingSeveralFlowsAndRemovingThemInAnyOrder_RestoresTheFile(string original)
    {
        var a = Ok(FlowEditor.Add(original, "one", Start, End)).Text;
        var b = Ok(FlowEditor.Add(a, "two", ["Start.Begin"], ["End"])).Text;
        var c = Ok(FlowEditor.Add(b, "three", ["Mid"], ["Mid.Next"])).Text;

        var restored = Ok(FlowEditor.Remove(Ok(FlowEditor.Remove(Ok(FlowEditor.Remove(c, "two")).Text, "one")).Text, "three")).Text;

        Assert.Equal(original, restored);
    }

    [Theory]
    [MemberData(nameof(Layouts))]
    public void Edit_TouchesAtMostTheLinesAroundTheInsertion(string original)
    {
        var edited = Ok(FlowEditor.Add(original, "signup", Start, End)).Text;
        var editedLines = edited.Split('\n');

        Assert.True(original.Split('\n').Count(l => !editedLines.Contains(l)) <= 2, edited);
    }

    [Fact]
    public void PreExistingEmptyAnnotationsObject_IsDroppedByRemove_ButTheGrammarIsUnchanged()
    {
        const string withEmpty = "{ \"nouns\": [\"Start\", \"End\"], \"annotations\": {} }";

        var restored = Ok(FlowEditor.Remove(Ok(FlowEditor.Add(withEmpty, "f", Start, End)).Text, "f")).Text;

        Assert.DoesNotContain("annotations", restored);
        Assert.Equal(GrammaticalFile.Deserialize(withEmpty).Nouns, GrammaticalFile.Deserialize(restored).Nouns);
    }

    [Fact]
    public void Add_WritesTheExpectedAnnotations_AndReportsThePath()
    {
        var edit = Ok(FlowEditor.Add(Pretty, "signup", Start, End));
        var g = GrammaticalFile.Deserialize(edit.Text);

        Assert.Equal(new[] { "flow-start:signup", "flow-tail:signup" }, g.Annotations.Values.SelectMany(a => a).OrderBy(a => a, StringComparer.Ordinal));
        Assert.Contains("path: Start -> Mid -> End", edit.Messages);
        Assert.Empty(GrammarValidator.Validate(g));
    }

    [Fact]
    public void Add_VerbEndpoints_AnnotateTheVerbs()
    {
        var g = GrammaticalFile.Deserialize(Ok(FlowEditor.Add(Pretty, "f", ["Start.Begin"], ["Mid.Next"])).Text);

        Assert.Equal(new[] { "flow-start:f" }, g.Verbs.Single(v => v.Name == "Begin").Annotations);
        Assert.Equal(new[] { "flow-tail:f" }, g.Verbs.Single(v => v.Name == "Next").Annotations);
    }

    [Fact]
    public void Add_AppendsToExistingAnnotationArrays()
    {
        var text = Ok(FlowEditor.Add(WithAnnotations, "f", ["Start.Begin"], ["Mid"])).Text;
        var g = GrammaticalFile.Deserialize(text);

        Assert.Equal(new[] { "command", "flow-start:f" }, g.Verbs.Single(v => v.Name == "Begin").Annotations);
        Assert.Equal(new[] { "state:singleton", "flow-tail:f" }, g.Annotations["Mid"]);
        Assert.Contains("\"annotations\": [\"command\", \"flow-start:f\"]", text);
    }

    [Fact]
    public void Add_WarnsWhenNoPathExists_ButStillWrites()
    {
        var edit = Ok(FlowEditor.Add(Pretty, "broken", ["End"], ["Start"]));

        Assert.Contains("warning: tail Start is not reachable from head End", edit.Messages);
        Assert.Contains("flow-tail:broken", edit.Text);
    }

    [Fact]
    public void Update_ReplacesHeadsAndTails_KeepingTheRest()
    {
        var added = Ok(FlowEditor.Add(Pretty, "f", Start, End)).Text;
        var updated = Ok(FlowEditor.Update(added, "f", ["Mid"], [])).Text;
        var g = GrammaticalFile.Deserialize(updated);

        Assert.Equal(new[] { "flow-start:f" }, g.Annotations["Mid"]);
        Assert.Equal(new[] { "flow-tail:f" }, g.Annotations["End"]);
        Assert.False(g.Annotations.ContainsKey("Start"));
        Assert.Equal(Pretty, Ok(FlowEditor.Remove(updated, "f")).Text);
    }

    [Fact]
    public void Remove_ReportsStateAnnotationsThatStillNameTheFlow()
    {
        var text = Ok(FlowEditor.Add(WithAnnotations, "f", Start, End)).Text.Replace("\"state:singleton\"", "\"state:flow:f\"");

        Assert.Contains("note: Mid still names flow 'f' in its state annotations", Ok(FlowEditor.Remove(text, "f")).Messages);
    }

    [Theory]
    [InlineData("add", "f", "Nope", "End", "unknown type 'Nope'")]
    [InlineData("add", "f", "Start.Nope", "End", "Start has no verb 'Nope'")]
    [InlineData("add", "f", "", "End", "needs at least one --from")]
    [InlineData("add", "f", "Start", "", "needs at least one --to")]
    [InlineData("update", "ghost", "Start", "", "unknown flow 'ghost'")]
    [InlineData("remove", "ghost", "", "", "unknown flow 'ghost'")]
    public void Errors_AreReported_AndLeaveTheTextUntouched(string op, string name, string from, string to, string expected)
    {
        IReadOnlyList<string> Split(string s) => s.Length == 0 ? [] : [s];
        var edit = op switch
        {
            "add" => FlowEditor.Add(Pretty, name, Split(from), Split(to)),
            "update" => FlowEditor.Update(Pretty, name, Split(from), Split(to)),
            _ => FlowEditor.Remove(Pretty, name),
        };

        Assert.False(edit.Ok);
        Assert.Contains(edit.Errors, e => e.Contains(expected));
        Assert.Equal(Pretty, edit.Text);
    }

    [Fact]
    public void DuplicateFlow_AndAmbiguousOverload_AreRejected()
    {
        var withFlow = Ok(FlowEditor.Add(Pretty, "f", Start, End)).Text;
        Assert.Contains("already exists", FlowEditor.Add(withFlow, "f", Start, End).Errors.Single());

        var overloaded = Pretty.Replace("\"verbs\": [", "\"verbs\": [ { \"name\": \"Begin\", \"on\": \"Start\", \"inputs\": [ { \"name\": \"x\", \"type\": \"int\" } ] },");
        var ambiguous = FlowEditor.Add(overloaded, "g", ["Start.Begin"], End);
        Assert.Contains("Start.Begin is ambiguous", ambiguous.Errors.Single());
        Assert.True(FlowEditor.Add(overloaded, "g", ["Start.Begin(int)"], End).Ok);
    }

    [Fact]
    public void LargeGrammars_AreEditedQuickly()
    {
        var nouns = string.Join(",", Enumerable.Range(0, 3000).Select(i => $"\"N{i}\""));
        var verbs = string.Join(",", Enumerable.Range(0, 3000).Select(i => $"{{ \"name\": \"V{i}\", \"on\": \"N{i}\", \"outputs\": [ {{ \"name\": \"r\", \"type\": \"N{(i + 1) % 3000}\", \"returns\": true }} ] }}"));
        var big = $"{{ \"nouns\": [{nouns}], \"verbs\": [{verbs}] }}";
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var added = FlowEditor.Remove(Ok(FlowEditor.Add(big, "f", ["N0.V0"], ["N2999"])).Text, "f");

        Assert.Equal(big, added.Text);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), $"took {watch.Elapsed}");
    }

    [Fact]
    public void Scanner_HandlesStringsWithEscapesAndBracesInside()
    {
        const string tricky = """{ "nouns": ["A"], "verbs": [ { "name": "V", "on": "A", "aliases": ["a,\"b]\\"], "annotations": [ "x{y}" ] } ] }""";

        var edited = Ok(FlowEditor.Add(tricky, "f", ["A.V"], ["A"])).Text;

        Assert.Equal(new[] { "x{y}", "flow-start:f" }, GrammaticalFile.Deserialize(edited).Verbs[0].Annotations);
        Assert.Equal(tricky, Ok(FlowEditor.Remove(edited, "f")).Text);
    }

    [Fact]
    public void ListAndShow_DescribeFlows_AndImplementationStatus()
    {
        var spec = GrammarGraphBuilder.Build(GrammaticalFile.Deserialize(Ok(FlowEditor.Add(Pretty, "signup", Start, End)).Text));
        var partial = GrammarGraphBuilder.Build(GrammaticalFile.Deserialize("""{ "nouns": ["Start", "Mid", "End"], "verbs": [ { "name": "Begin", "on": "Start", "outputs": [ { "name": "r", "type": "Mid", "returns": true } ] } ] }"""));

        Assert.Equal(new[] { "signup: Start -> End  [reachable]" }, FlowEditor.List(spec));
        Assert.Equal(new[] { "(no flows)" }, FlowEditor.List(partial));
        Assert.Contains("  path: Start -> Mid -> End", FlowEditor.Show(spec, "signup", null));
        Assert.Contains("  implementation: complete", FlowEditor.Show(spec, "signup", spec));
        Assert.Contains(FlowEditor.Show(spec, "signup", partial), l => l.Contains("incomplete implementation") && l.Contains("method Mid.Next()"));
        Assert.Equal(new[] { "unknown flow 'x'" }, FlowEditor.Show(spec, "x", null));
    }

    // ---- CLI ----

    private (int Code, string Out, string Err) Cli(params string[] args) =>
        ProcessRunner.Dotnet(args.Prepend(Path.Combine(AppContext.BaseDirectory, "REPL.dll")));

    [Fact]
    public void Cli_AddShowListUpdateRemove_RoundTripsTheFile()
    {
        var file = Path.Combine(_dir, "spec.json");
        File.WriteAllText(file, Pretty);

        Assert.Equal(0, Cli("inspect", "flow", "add", "signup", "--grammar", file, "--from", "Start", "--to", "End").Code);
        Assert.Contains("flow-start:signup", File.ReadAllText(file));
        Assert.Contains("signup: Start -> End  [reachable]", Cli("inspect", "flows", "--grammar", file).Out);
        Assert.Contains("path: Start -> Mid -> End", Cli("inspect", "flow", "show", "signup", "--grammar", file).Out);
        Assert.Equal(0, Cli("inspect", "flow", "update", "signup", "--grammar", file, "--from", "Mid").Code);
        Assert.Equal(0, Cli("inspect", "flow", "remove", "signup", "--grammar", file).Code);
        Assert.Equal(Pretty, File.ReadAllText(file));
    }

    [Fact]
    public void Cli_Errors_ExitOneWithAReadableLine_AndLeaveTheFile()
    {
        var file = Path.Combine(_dir, "spec.json");
        File.WriteAllText(file, Pretty);

        var (code, _, err) = Cli("inspect", "flow", "add", "f", "--grammar", file, "--from", "Nope", "--to", "End");

        Assert.Equal(1, code);
        Assert.Contains("REPL : error REPL0500: unknown type 'Nope'", err);
        Assert.Equal(Pretty, File.ReadAllText(file));
        Assert.Equal(2, Cli("inspect", "flow", "add", "f", "--from", "Start", "--to", "End").Code);
        Assert.Equal(2, Cli("inspect", "flow", "bogus", "x").Code);
    }

    [Fact]
    public void Cli_ShowWithAssembly_ReportsWhatIsStillMissing()
    {
        var file = Path.Combine(_dir, "spec.json");
        File.WriteAllText(file, Ok(FlowEditor.Add(Pretty, "signup", Start, End)).Text);
        var dll = TestCompiler.Compile(_dir, "FlowImpl", "using REPL.Attributes; namespace Impl; [Node] public sealed class Start { [Verb] public Mid Begin() => new(); } [Node] public sealed class Mid { } [Node] public sealed class End { }");

        var (code, output, _) = Cli("inspect", "flow", "show", "signup", "--grammar", file, "--assembly", dll);

        Assert.Equal(0, code);
        Assert.Contains("incomplete implementation; missing, head to tail: method Mid.Next()", output);
    }

    [Fact]
    public void Cli_OutWritesElsewhere_AndLeavesTheOriginal()
    {
        var file = Path.Combine(_dir, "spec.json");
        var copy = Path.Combine(_dir, "edited.json");
        File.WriteAllText(file, Pretty);

        Assert.Equal(0, Cli("inspect", "flow", "add", "f", "--grammar", file, "--from", "Start", "--to", "End", "--out", copy).Code);

        Assert.Equal(Pretty, File.ReadAllText(file));
        Assert.Contains("flow-tail:f", File.ReadAllText(copy));
    }
}
