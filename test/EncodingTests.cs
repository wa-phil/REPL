using System.Reflection;
using REPL.Core;

namespace REPL.Tests;

/// <summary>The encoding specification: language, canonical spelling, escaping, validation, and how it flows through graphs, rules, code generation and forms.</summary>
public sealed class EncodingTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("repl-enc").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static string Canon(string spec) => EncodingSpec.Parse(spec).ToString();

    // ---- the language ----

    [Theory]
    [InlineData("text", "text")]
    [InlineData(" code ", "code")]
    [InlineData("enum(Color)", "enum(Color)")]
    [InlineData("path(file)", "path(file)")]
    [InlineData("path( assembly )", "path(assembly)")]
    [InlineData("path(file, *.json)", "path(file,*.json)")]
    [InlineData("list(code)", "list(code)")]
    [InlineData("list( code , sep=';' )", "list(code)")]
    [InlineData("list(code,sep=;)", "list(code)")]
    [InlineData("list(code,esc='\\')", "list(code)")]
    [InlineData("list(code,sep=',')", "list(code,sep=',')")]
    [InlineData("list(code,sep=:)", "list(code,sep=':')")]
    [InlineData("list(text,esc=none)", "list(text,esc=none)")]
    [InlineData("list(path(file))", "list(path(file))")]
    [InlineData("list(path(file),esc='\\')", "list(path(file),esc='\\')")]
    [InlineData("list(path(file),esc=none)", "list(path(file))")]
    [InlineData("map(code,int)", "map(code,int)")]
    [InlineData("map(code, list(int,sep=','), sep='|', pair=':')", "map(code,list(int,sep=','),sep='|',pair=':')")]
    public void Specs_HaveOneCanonicalSpelling(string written, string canonical)
    {
        Assert.Equal(canonical, Canon(written));
        Assert.Equal(canonical, Canon(canonical));
    }

    [Theory]
    [InlineData("wat", "unknown encoding 'wat'")]
    [InlineData("list", "list needs one item spec")]
    [InlineData("list(code,text)", "list needs one item spec")]
    [InlineData("list(code,sep=;;)", "sep must be one character")]
    [InlineData("list(code,esc=xx)", "esc must be one character or none")]
    [InlineData("map(code)", "map needs a key spec and a value spec")]
    [InlineData("path(folder)", "path kind 'folder' must be file, dir, assembly or any")]
    [InlineData("path", "path needs a kind")]
    [InlineData("enum()", "enum needs one type name")]
    [InlineData("text(x)", "text takes no arguments")]
    [InlineData("list(code", "is not an encoding spec")]
    [InlineData("", "is not an encoding spec")]
    public void BadSpecs_AreRejectedWithAReason(string spec, string expected) =>
        Assert.Contains(expected, Assert.Throws<EncodingException>(() => EncodingSpec.Parse(spec)).Message);

    // ---- escaping ----

    [Fact]
    public void Lists_EscapeTheSeparatorAndTheEscapeCharacter()
    {
        var spec = EncodingSpec.Parse("list(text)");
        var items = new[] { "a;b", @"c\d", ";", "" , "plain" };
        var encoded = Encodings.EncodeList("list(text)", items.Where(i => i.Length > 0));

        Assert.Equal(@"a\;b;c\\d;\;;plain", encoded);
        Assert.Equal(items.Where(i => i.Length > 0), Encodings.DecodeList("list(text)", encoded));
        Assert.Equal(new[] { "x", "y" }, Encodings.DecodeList("list(text)", "x;y"));
        Assert.Empty(Encodings.DecodeList("list(text)", ""));
        Assert.Empty(Encodings.DecodeList("list(text)", null));
        Assert.Equal("list(text)", spec.ToString());
    }

    [Fact]
    public void ADanglingEscape_IsAnError() =>
        Assert.Contains("dangling escape", Assert.Throws<EncodingException>(() => Encodings.DecodeList("list(text)", @"a;b\")).Message);

    [Fact]
    public void PathLists_HaveNoEscape_SoWindowsPathsSurvive()
    {
        var windows = @"C:\a\b.dll;C:\c.dll";

        Assert.Equal(new[] { @"C:\a\b.dll", @"C:\c.dll" }, Encodings.DecodeList("list(path(assembly))", windows));
        Assert.Equal(windows, Encodings.EncodeList("list(path(assembly))", [@"C:\a\b.dll", @"C:\c.dll"]));
        Assert.Contains("contains a separator and this encoding defines no escape",
            Assert.Throws<EncodingException>(() => Encodings.EncodeList("list(path(assembly))", ["/odd;name.dll"])).Message);
        Assert.Equal(new[] { "/odd;name.dll" }, Encodings.DecodeList("list(path(assembly),esc='\\')", Encodings.EncodeList("list(path(assembly),esc='\\')", ["/odd;name.dll"])));
    }

    [Fact]
    public void Maps_SplitOnTheFirstUnescapedPairCharacter()
    {
        const string spec = "map(text,text)";
        var parsed = EncodingSpec.Parse(spec);
        var value = new EncodedValue.Pairs([(new EncodedValue.Scalar("k=1"), new EncodedValue.Scalar("v;2=3")), (new EncodedValue.Scalar("b"), new EncodedValue.Scalar(@"x\y"))]);

        var text = Encodings.Encode(parsed, value);

        Assert.Equal(@"k\=1=v\;2\=3;b=x\\y", text);
        var decoded = Assert.IsType<EncodedValue.Pairs>(Encodings.Decode(parsed, text));
        Assert.Equal(new[] { "k=1", "b" }, decoded.Entries.Select(e => ((EncodedValue.Scalar)e.Key).Text));
        Assert.Equal(new[] { "v;2=3", @"x\y" }, decoded.Entries.Select(e => ((EncodedValue.Scalar)e.Value).Text));
        Assert.Contains("not a key=value pair", Assert.Throws<EncodingException>(() => Encodings.Decode(parsed, "novalue")).Message);
    }

    [Fact]
    public void NestedLists_UseDistinctSeparators()
    {
        var spec = EncodingSpec.Parse("list(list(int,sep=','))");

        var decoded = Assert.IsType<EncodedValue.Items>(Encodings.Decode(spec, "1,2;3"));

        Assert.Equal(2, decoded.Values.Count);
        Assert.Equal("1,2;3", Encodings.Encode(spec, decoded));
    }

    [Fact]
    public void RoundTrip_HoldsForRandomTextWithEveryAwkwardCharacter()
    {
        var random = new Random(20261205);
        const string alphabet = "ab ;\\=,'()|x";
        string Word() => string.Concat(Enumerable.Range(0, random.Next(1, 8)).Select(_ => alphabet[random.Next(alphabet.Length)]));
        var listSpec = EncodingSpec.Parse("list(text)");
        var mapSpec = EncodingSpec.Parse("map(text,text)");
        var pipeSpec = EncodingSpec.Parse("list(text,sep='|',esc='\\')");

        Enumerable.Range(0, 500).ToList().ForEach(_ =>
        {
            var items = Enumerable.Range(0, random.Next(1, 5)).Select(__ => (EncodedValue)new EncodedValue.Scalar(Word())).ToArray();
            var list = new EncodedValue.Items(items);
            Assert.Equal(list, Encodings.Decode(listSpec, Encodings.Encode(listSpec, list)), new ItemsComparer());
            Assert.Equal(list, Encodings.Decode(pipeSpec, Encodings.Encode(pipeSpec, list)), new ItemsComparer());
            var map = new EncodedValue.Pairs(items.Select(i => (i, (EncodedValue)new EncodedValue.Scalar(Word()))).ToArray());
            var back = (EncodedValue.Pairs)Encodings.Decode(mapSpec, Encodings.Encode(mapSpec, map));
            Assert.Equal(map.Entries.Select(e => (((EncodedValue.Scalar)e.Key).Text, ((EncodedValue.Scalar)e.Value).Text)), back.Entries.Select(e => (((EncodedValue.Scalar)e.Key).Text, ((EncodedValue.Scalar)e.Value).Text)));
        });
    }

    private sealed class ItemsComparer : IEqualityComparer<EncodedValue>
    {
        public bool Equals(EncodedValue? x, EncodedValue? y) =>
            x is EncodedValue.Items a && y is EncodedValue.Items b && a.Values.Select(v => ((EncodedValue.Scalar)v).Text).SequenceEqual(b.Values.Select(v => ((EncodedValue.Scalar)v).Text));
        public int GetHashCode(EncodedValue obj) => 0;
    }

    // ---- validation and suggestions ----

    [Theory]
    [InlineData("int", "12", true)]
    [InlineData("int", "twelve", false)]
    [InlineData("bool", "true", true)]
    [InlineData("bool", "maybe", false)]
    [InlineData("code", "REPL0001", true)]
    [InlineData("code", "bad code", false)]
    [InlineData("code", "1abc", false)]
    [InlineData("json", """{"a":[1,2]}""", true)]
    [InlineData("json", "{nope", false)]
    [InlineData("path(file)", "", false)]
    [InlineData("path(file)", "/some/file.json", true)]
    [InlineData("list(code)", "A1;B2", true)]
    [InlineData("list(code)", "A1;b b", false)]
    [InlineData("map(code,int)", "a=1;b=2", true)]
    [InlineData("map(code,int)", "a=1;b=x", false)]
    [InlineData("text", "anything ; at all", true)]
    public void Validate_ChecksEveryScalarInsideTheStructure(string spec, string text, bool valid) =>
        Assert.Equal(valid, Encodings.Validate(EncodingSpec.Parse(spec), text).Count == 0);

    [Fact]
    public void Validate_NamesTheOffendingElement_AndKnowsEnumMembers()
    {
        Assert.Equal(new[] { "'b b' is not a valid code" }, Encodings.Validate(EncodingSpec.Parse("list(code)"), "A1;b b"));
        Assert.Equal(new[] { "'/x' is not a valid file path" }.Length, Encodings.Validate(EncodingSpec.Parse("path(file)"), "").Count);
        IReadOnlyList<string>? Members(string name) => name == "Color" ? ["Red", "Blue"] : null;
        Assert.Empty(Encodings.Validate(EncodingSpec.Parse("enum(Color)"), "red", Members));
        Assert.Equal(new[] { "'Green' is not a valid Color" }, Encodings.Validate(EncodingSpec.Parse("enum(Color)"), "Green", Members));
        Assert.Empty(Encodings.Validate(EncodingSpec.Parse("enum(Unknown)"), "Anything", Members));
        Assert.Contains("dangling escape", Encodings.Validate(EncodingSpec.Parse("list(text)"), @"a\")[0]);
    }

    [Theory]
    [InlineData("path(assembly)", "assemblies")]
    [InlineData("path(file,*.json)", "files:*.json")]
    [InlineData("path(file)", "files:*")]
    [InlineData("list(path(assembly))", "assemblies")]
    [InlineData("list(path(file,*.dll))", "files:*.dll")]
    [InlineData("path(dir)", null)]
    [InlineData("text", null)]
    [InlineData("list(code)", null)]
    public void Suggestions_AreDerivedFromTheEncoding(string spec, string? source) =>
        Assert.Equal(source, Encodings.SuggestionFor(EncodingSpec.Parse(spec)));

    // ---- graphs, rules, code generation ----

    private string Compile(string source) => TestCompiler.Compile(_dir, $"Enc{Guid.NewGuid():N}", source);

    [Fact]
    public void EquivalentSpellings_GiveEqualGraphs()
    {
        static TypeGraph G(string spec) => GrammarGraphBuilder.Build(GrammaticalFile.Deserialize($$"""{ "nouns": ["A"], "verbs": [ { "name": "V", "on": "A", "annotations": ["encoding:x={{spec}}"], "inputs": [ { "name": "x", "type": "string" } ] } ] }"""));

        Assert.Equal(G("list(code,sep=';')"), G("list( code )"));
        Assert.Equal(G("list(path(file),esc=none)"), G("list(path(file))"));
        Assert.NotEqual(G("list(code)"), G("list(code,sep=',')"));
        Assert.Equal("encoding:x=list(code)", G("list(code,sep=';')").NodeByName("A")!.Verbs.Single().Annotations.Single());
    }

    [Fact]
    public void Reflection_ReadsEncodingsOnParametersAndProperties_InCanonicalForm()
    {
        var graph = TestCompiler.Reflect(Compile("""
            using REPL.Attributes; namespace E;
            [Node, Tag("input")] public sealed record Cfg { [Encoding("list(code, sep=';')")] public string Codes { get; init; } = ""; }
            [Node] public sealed class T { [Verb] public string M([Encoding("path( file , *.json )")] string f, [Encoding("text")] string t) => f; }
            """), "E");

        Assert.Equal(new[] { "encoding:Codes=list(code)", "tag:input" }, graph.NodeByName("Cfg")!.Annotations);
        Assert.Equal(new[] { "encoding:f=path(file,*.json)", "encoding:t=text" }, graph.NodeByName("T")!.Verbs.Single().Annotations);
    }

    [Fact]
    public void BuiltInRules_FlagEncodingsThatDoNotParse_OrNameNonStringInputs()
    {
        var graph = new TypeGraphBuilder().AddNode("A")
            .AddVerb("A", new TypeGraphVerb("V", [new TypeGraphParam("n", "int", TypeGraphRole.Input), new TypeGraphParam("s", "string", TypeGraphRole.Input)], null,
                annotations: ["encoding:n=text", "encoding:s=list(", "encoding:ghost=text"])).Build();

        var messages = RuleEngine.Run(graph).Select(v => v.ToString()).ToArray();

        Assert.Contains(messages, m => m.Contains("REPL0304: A.V(int,string): encoding for 's' is not valid"));
        Assert.Contains(messages, m => m.Contains("REPL0305: A.V(int,string): encoding names 'n', which is not a string input"));
        Assert.Contains(messages, m => m.Contains("REPL0305") && m.Contains("'ghost'"));
    }

    [Theory]
    [InlineData("""{ "nouns": ["A"], "verbs": [ { "name": "V", "on": "A", "annotations": ["encoding:n=text"], "inputs": [ { "name": "n", "type": "int" } ] } ] }""", "which is not a string input")]
    [InlineData("""{ "nouns": ["A"], "verbs": [ { "name": "V", "on": "A", "annotations": ["encoding:s=list("], "inputs": [ { "name": "s", "type": "string" } ] } ] }""", "encoding for 's' is not valid")]
    [InlineData("""{ "nouns": ["A"], "verbs": [ { "name": "V", "on": "A", "annotations": ["encoding:s"], "inputs": [ { "name": "s", "type": "string" } ] } ] }""", "must look like encoding:Name=spec")]
    public void GrammarValidation_ChecksEncodings(string json, string expected) =>
        Assert.Contains(GrammarValidator.Validate(GrammaticalFile.Deserialize(json)), e => e.Contains(expected));

    [Fact]
    public void CodeGeneration_RoundTripsEncodings_OnParametersAndProperties()
    {
        var grammar = GrammaticalFile.Deserialize(File.ReadAllText(Path.Combine(ConsumerBuildFixture.RepoRoot, "samples", "corpus", "encodings.json")));
        var expected = GrammarGraphBuilder.Build(grammar);

        var files = CodeGenerator.Generate(grammar, "Enc");
        var actual = TestCompiler.Reflect(TestCompiler.Compile(_dir, $"EncGen{Guid.NewGuid():N}", files.Select(f => (f.Name, f.Content))), "Enc");

        Assert.Contains("[Encoding(\"path(file,*.json)\")] string file", files.Single(f => f.Name == "Loader.g.cs").Content);
        Assert.Contains("[Encoding(\"list(code,sep=',')\")]", files.Single(f => f.Name == "Settings.g.cs").Content);
        Assert.Empty(GraphDiff.Compare(expected, actual));
    }

    // ---- producers and forms ----

    [Fact]
    public void CheckOptions_EncodeTheirListsWithTheCodec_AndDecodeThemBack()
    {
        var options = CheckOptions.Of("spec.json", ["a.json", @"C:\rules\b.json"], ["ORG1", "ORG2"]);

        Assert.Equal(@"a.json;C:\rules\b.json", options.Rules);
        Assert.Equal("ORG1;ORG2", options.Disable);
        Assert.Equal(new[] { "ORG1", "ORG2" }, options.DisabledCodes().OrderBy(c => c));
        Assert.Null(CheckOptions.Of(null, [], []).Rules);
        Assert.Contains("contains a separator", Assert.Throws<EncodingException>(() => CheckOptions.Of(null, ["we;ird.json"], [])).Message);
    }

    [Fact]
    public void ListEncodedInputs_AreEnteredElementByElement_AndEncoded()
    {
        var assembly = Compile("using REPL.Attributes; namespace Fm; [Node] public sealed class T { [Verb] public string M([Encoding(\"list(path(assembly))\")] string dlls) => dlls; }");
        var output = new StringWriter();
        var session = new Session(new PlainPrompter(new StringReader("t m\n1\n/typed/extra.dll\n\n"), output));
        session.Load(assembly);

        session.Run();

        var text = output.ToString();
        Assert.Contains($"dlls: {assembly};/typed/extra.dll", text);
        Assert.Contains($"{assembly};/typed/extra.dll", text.Split("dlls: ").Last());
    }

    [Fact]
    public void WholeEncodedValues_CanStillBeTypedAtOnePrompt_AndAreValidatedByTheCodec()
    {
        var asm = Assembly.LoadFrom(Compile("using REPL.Attributes; namespace Wv; [Node] public sealed class T { [Verb] public string M([Encoding(\"list(code)\")] string codes) => codes; }"));
        var model = new RuntimeModel(asm, ReflectionGraphBuilder.Build(asm, "Wv"));
        var output = new StringWriter();

        new Session(model, RuntimeLoader.Dispatcher(model), new PlainPrompter(new StringReader("t m\nbad code;x\nA1;B2\n"), output)).Run();

        Assert.Contains("'bad code' is not a valid code", output.ToString());
        Assert.Contains("A1;B2", output.ToString());
    }

    [Fact]
    public void AnAssemblyPath_IsOfferedFromLoadedAssemblies_ByItsEncodingAlone()
    {
        var output = new StringWriter();
        var session = new Session(new PlainPrompter(new StringReader("workbench reflect\n\n\n\n"), output));
        session.Load(typeof(Workbench).Assembly.Location);

        session.Run();

        var text = output.ToString();
        Assert.Contains($"1) {typeof(Workbench).Assembly.Location}", text);
        Assert.Contains("TypeGraph(8 nodes)", text);
    }
}
