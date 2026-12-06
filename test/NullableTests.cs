using System.Reflection;
using REPL.Attributes;
using REPL.Core;

namespace REPL.Tests;

/// <summary>Step 13: nullable-reference annotations in the graph, signatures that ignore them, and the migration switch.</summary>
public sealed class NullableTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("repl-nullable").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private const string Source = """
    #nullable enable
    using System.Collections.Generic; using REPL.Attributes;
    namespace N;
    [Node] public enum Color { Red, Blue }
    [Node] public sealed record Rec
    {
        public string? Title { get; init; }
        public string Plain { get; init; } = "";
        public List<string?> Tags { get; init; } = new();
        public int? Count { get; init; }
        public Color? Tint { get; init; }
    }
    [Node] public sealed class C
    {
        [Verb] public string? M(string? a, string b, List<string?> c, Rec?[] d, Dictionary<string, List<int>?>? e, out string? f, int? g) { f = null; return null; }
        [Verb] public int Over(string s) => 0;
        [Verb] public Rec Begin(Rec? r) => r ?? new Rec();
    }
    """;

    private string Compile(string source = Source, string? name = null) => TestCompiler.Compile(_dir, name ?? $"Nul{Guid.NewGuid():N}", source);

    [Fact]
    public void Reflection_NamesReferenceAnnotations_AndLeavesValueNullablesAlone()
    {
        var graph = TestCompiler.Reflect(Compile(), "N");
        var m = graph.NodeByName("C")!.Verbs.Single(v => v.Name == "M");

        Assert.Equal(new[] { "string?", "string", "List<string?>", "Rec?[]", "Dictionary<string,List<int>?>?", "string?", "int?" }, m.Params.Select(p => p.Type));
        Assert.Equal("string?", m.ReturnType);
        var fields = graph.NodeByName("Rec")!.Fields.ToDictionary(f => f.Name, f => f.Type);
        Assert.Equal(new[] { "string?", "string", "List<string?>", "int?", "Color?" }, new[] { fields["Title"], fields["Plain"], fields["Tags"], fields["Count"], fields["Tint"] });
    }

    [Fact]
    public void RuntimeReflectionAndMetadataLoadContext_ProduceTheSameGraph()
    {
        var dll = Compile();

        Assert.Equal(
            TypeGraphSerializer.Serialize(ReflectionGraphBuilder.Build(Assembly.LoadFrom(dll), "N")),
            TypeGraphSerializer.Serialize(TestCompiler.Reflect(dll, "N")));
    }

    [Fact]
    public void Signatures_IgnoreReferenceNullability_ButKeepValueNullables()
    {
        var dll = Compile();
        var graph = TestCompiler.Reflect(dll, "N");
        var expected = "M(string,string,List<string>,Rec[],Dictionary<string,List<int>>,out string,int?)";

        Assert.Equal(expected, graph.NodeByName("C")!.Verbs.Single(v => v.Name == "M").Signature);
        Assert.Equal(expected, RuntimeModel.Signature(Assembly.LoadFrom(dll).GetType("N.C")!.GetMethod("M")!));
        Assert.Equal("Begin(Rec)", graph.NodeByName("C")!.Verbs.Single(v => v.Name == "Begin").Signature);
        Assert.NotEqual(TypeNames.Identity("int?"), TypeNames.Identity("int"));
        Assert.Equal("List<int?>", TypeNames.Identity("List<int?>?"));
    }

    private static GrammaticalFile WithoutAnnotations(GrammaticalFile g)
    {
        var enums = g.Enums.Select(e => e.Name).ToHashSet();
        g.Records.SelectMany(r => r.Fields).ToList().ForEach(f => f.Type = TypeNames.Identity(f.Type, enums));
        g.Verbs.SelectMany(v => v.Inputs.Concat(v.Outputs)).ToList().ForEach(p => p.Type = TypeNames.Identity(p.Type, enums));
        return g;
    }

    [Fact]
    public void AnnotatedImplementation_DiffsAgainstAnUnannotatedSpec_UnlessToldToIgnore()
    {
        var reflected = TestCompiler.Reflect(Compile(), "N");
        var spec = GrammarGraphBuilder.Build(WithoutAnnotations(GrammarFromGraphBuilder.Build(reflected)));

        var diff = GraphDiff.Compare(spec, reflected);

        Assert.Contains(diff, e => e.Path == "Rec.Title" && e.Message.Contains("type: spec string, implementation string?"));
        Assert.Contains(diff, e => e.Path == "C.M(string,string,List<string>,Rec[],Dictionary<string,List<int>>,out string,int?)" && e.Message.Contains("parameter types"));
        Assert.Empty(GraphDiff.Compare(spec, reflected, ignoreNullability: true));
    }

    [Fact]
    public void FlowsAndValidators_DoNotRaiseFalseViolations_AcrossAnnotationDifferences()
    {
        var actual = TestCompiler.Reflect(Compile(), "N");
        var spec = GrammarGraphBuilder.Build(GrammaticalFile.Deserialize("""
        { "nouns": ["C"], "records": [ { "name": "Rec", "fields": [] } ],
          "annotations": { "C": ["flow-start:f"], "Rec": ["flow-tail:f"] },
          "verbs": [ { "name": "Begin", "on": "C", "inputs": [ { "name": "r", "type": "Rec" } ], "outputs": [ { "name": "result", "type": "Rec", "returns": true } ] } ] }
        """));

        Assert.Empty(FlowValidator.Validate(actual, spec));
    }

    [Fact]
    public void SemanticValidators_AcceptAnnotatedFieldAndParameterTypes()
    {
        var dll = Compile("""
        #nullable enable
        using REPL.Attributes;
        namespace V;
        public static class R { public static bool Ok(string? s) => s is not null; }
        [Node] public sealed record P { [SemanticValidation(typeof(R), "Ok")] public string? Name { get; init; } }
        """);
        var asm = Assembly.LoadFrom(dll);

        Assert.Empty(RuleEngine.Run(TestCompiler.Reflect(dll, "V"), null, asm));
    }

    [Fact]
    public void ExtractedGrammar_RoundTripsAndRegeneratesTheSameAnnotations()
    {
        var reflected = TestCompiler.Reflect(Compile(), "N");
        var grammar = GrammarFromGraphBuilder.Build(reflected);

        Assert.Equal(reflected, GrammarGraphBuilder.Build(GrammaticalFile.Deserialize(grammar.Serialize())));
        var regenerated = TestCompiler.Compile(_dir, $"Regen{Guid.NewGuid():N}", CodeGenerator.Generate(grammar, "N").Select(f => (f.Name, f.Content)));
        Assert.Empty(GraphDiff.Compare(reflected, TestCompiler.Reflect(regenerated, "N")));
    }

    [Fact]
    public void NullableEnumOverloads_AreDistinctVerbs_AndTheIgnoreSwitchKeepsThemApart()
    {
        var dll = Compile("""
        #nullable enable
        using REPL.Attributes;
        namespace O;
        [Node] public enum E { A }
        [Node] public sealed class C { [Verb] public int M(E e) => 0; [Verb] public int M(E? e) => 1; }
        """);
        var graph = TestCompiler.Reflect(dll, "O");

        Assert.Equal(new[] { "M(E)", "M(E?)" }, graph.NodeByName("C")!.Verbs.Select(v => v.Signature));
        Assert.Equal(new[] { "M(E)", "M(E?)" }, Assembly.LoadFrom(dll).GetType("O.C")!.GetMethods().Where(m => m.Name == "M").Select(RuntimeModel.Signature).OrderBy(x => x, StringComparer.Ordinal));
        var spec = GrammarGraphBuilder.Build(GrammaticalFile.Deserialize("""{ "enums": [ { "name": "E", "values": ["A"] } ], "nouns": ["C"], "verbs": [ { "name": "M", "on": "C", "inputs": [ { "name": "e", "type": "E" } ], "outputs": [ { "name": "r", "type": "int", "returns": true } ] } ] }"""));
        Assert.Contains(GraphDiff.Compare(spec, graph, ignoreNullability: true), e => e.Message.Contains("not in spec") && e.Path.Contains("M(E?)"));
    }

    [Fact]
    public void ValidateDoesNotAcceptAPlainEnumAsImplementingANullableEnumSpec()
    {
        var spec = GrammarGraphBuilder.Build(GrammaticalFile.Deserialize("""
        { "enums": [ { "name": "E", "values": ["A"] } ], "nouns": ["C"],
          "annotations": { "C": ["flow-start:f"], "E": ["flow-tail:f"] },
          "verbs": [ { "name": "M", "on": "C", "inputs": [ { "name": "e", "type": "E?" } ], "outputs": [ { "name": "r", "type": "E", "returns": true } ] } ] }
        """));
        var impl = TestCompiler.Reflect(Compile("""
        using REPL.Attributes;
        namespace P;
        [Node] public enum E { A }
        [Node] public sealed class C { [Verb] public E M(E e) => e; }
        """), "P");

        Assert.Contains(FlowValidator.Validate(impl, spec), v => v.Message.Contains("method C.M(E?)"));
    }

    [Fact]
    public void OutArrays_AndAnnotatedElements_AreNamedWithoutCrashing_ParityWithTheRuntime()
    {
        var dll = Compile("""
        #nullable enable
        using System.Collections.Generic; using REPL.Attributes;
        namespace A;
        [Node] public sealed class Rec { }
        [Node] public sealed class C { [Verb] public void M(out string[] a, out string?[] b, out Rec?[]? c, out List<string?> d, out int[] e) { a = []; b = []; c = null; d = new(); e = []; } }
        """);
        var graph = TestCompiler.Reflect(dll, "A");

        Assert.Equal(new[] { "string[]", "string?[]", "Rec?[]?", "List<string?>", "int[]" }, graph.NodeByName("C")!.Verbs.Single().Params.Select(p => p.Type));
        Assert.Equal(TypeGraphSerializer.Serialize(ReflectionGraphBuilder.Build(Assembly.LoadFrom(dll), "A")), TypeGraphSerializer.Serialize(graph));
    }

    [Fact]
    public void RefAndInParameters_AreRejectedWithAClearError()
    {
        var dll = Compile("using System.Collections.Generic; using REPL.Attributes; namespace R; [Node] public sealed class C { [Verb] public void M(ref List<string> a, in int b) { } }");

        var errors = Assert.Throws<GraphBuildException>(() => TestCompiler.Reflect(dll)).Errors;

        Assert.Equal(2, errors.Count);
        Assert.Contains("C.M(a): ref and in parameters are not supported", errors[0]);
    }

    [Fact]
    public void NullableExternalStructs_AreRejected()
    {
        var dll = Compile("using System; using System.Drawing; using REPL.Attributes; namespace X; [Node] public sealed class C { [Verb] public void M(Guid? ok, TimeSpan? fine, ConsoleKey? e) { } [Verb] public void N(Point? p) { } }");

        Assert.Contains("nullable external value type 'Point' is not supported", Assert.Throws<GraphBuildException>(() => TestCompiler.Reflect(dll)).Errors.Single());
    }

    [Fact]
    public void NodeStructs_AreRejected()
    {
        var dll = Compile("using REPL.Attributes; namespace S; [Node] public struct P { public int X; }");

        Assert.Contains("P: a [Node] must be a class, record or enum, not a struct", Assert.Throws<GraphBuildException>(() => TestCompiler.Reflect(dll)).Errors.Single());
    }

    [Fact]
    public void ObliviousCode_IsNotAnnotated()
    {
        var dll = Compile("using REPL.Attributes; namespace Ob; [Node] public sealed class C { [Verb] public string M(string s) => s; }");

        Assert.Equal("string", TestCompiler.Reflect(dll, "Ob").NodeByName("C")!.Verbs.Single().Params.Single().Type);
    }

    private const string Dispatch = """
    #nullable enable
    using REPL.Attributes;
    namespace D;
    [Node] public enum Mode { On, Off }
    [Node] public sealed class Greeter
    {
        [Verb] public string Greet(string? name, int? times, Mode? mode) => $"{name ?? "nobody"}x{times ?? 1}{(mode is null ? "" : "-" + mode)}";
        [Verb] public bool Look(string? key, out string? found) { found = key; return key is not null; }
    }
    """;

    [Fact]
    public void Dispatchers_RouteAnnotatedVerbsBySignature()
    {
        var graph = TestCompiler.Reflect(Compile(Dispatch), "D");
        var files = CodeGenerator.Generate(GrammarFromGraphBuilder.Build(graph), "D", GenerateParts.Dispatcher).Select(f => (f.Name, f.Content)).Append(("Src.cs", Dispatch));
        var asm = Assembly.LoadFrom(TestCompiler.Compile(_dir, $"Disp{Guid.NewGuid():N}", files));
        var greeter = Activator.CreateInstance(asm.GetType("D.Greeter")!);
        var mode = Enum.Parse(asm.GetType("D.Mode")!, "Off");
        var generated = (IReplDispatcher)Activator.CreateInstance(asm.GetType("D.ReplDispatcher")!)!;
        var reflection = new ReflectionDispatcher(new RuntimeModel(asm, graph));

        new[] { generated, reflection }.ToList().ForEach(d =>
        {
            Assert.Equal("Bobx2-Off", d.Invoke("Greeter", "Greet(string,int?,Mode?)", greeter, ["Bob", 2, mode]).Value);
            Assert.Equal("nobodyx1", d.Invoke("Greeter", "Greet(string,int?,Mode?)", greeter, [null, null, null]).Value);
            var look = d.Invoke("Greeter", "Look(string,out string)", greeter, [null]);
            Assert.Equal(false, look.Value);
            Assert.Null(look.Outs[0]);
        });
    }

    [Fact]
    public void Forms_TreatBlankAsNone_ForNullableText_AndAsEmptyOtherwise()
    {
        var dll = Compile("""
        #nullable enable
        using REPL.Attributes;
        namespace F;
        [Node] public sealed class Desk
        {
            [Verb] public string Show(string? note) => note ?? "none";
            [Verb] public string Need(string note) => $"[{note}]";
        }
        """);
        var asm = Assembly.LoadFrom(dll);
        var model = new RuntimeModel(asm, ReflectionGraphBuilder.Build(asm, "F"));
        var output = new StringWriter();
        new Session(model, RuntimeLoader.Dispatcher(model), new PlainPrompter(new StringReader("show\n\nneed\n\nshow\nhi\n"), output)).Run();

        var text = output.ToString();
        Assert.Contains("note (string?): none", text);
        Assert.Contains("note (string): []", text);
        Assert.Contains("note (string?): hi", text);
    }

    [Fact]
    public void Cli_DiffIgnoreNullability_AcceptsAnUnannotatedSpec()
    {
        var dll = Compile();
        var repl = Path.Combine(AppContext.BaseDirectory, "REPL.dll");
        var spec = Path.Combine(_dir, "spec.json");
        Assert.Equal(0, ProcessRunner.Dotnet([repl, "grammar", "--assembly", dll, "--namespace", "N", "--out", spec]).Code);
        Assert.Equal(0, ProcessRunner.Dotnet([repl, "diff", "--grammar", spec, "--assembly", dll, "--namespace", "N"]).Code);
        File.WriteAllText(spec, System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(spec), @"(string|Rec|List<string>|Dictionary<string,List<int>>|Rec\[\])\?", "$1"));

        var strict = ProcessRunner.Dotnet([repl, "diff", "--grammar", spec, "--assembly", dll, "--namespace", "N"]);
        var lenient = ProcessRunner.Dotnet([repl, "diff", "--grammar", spec, "--assembly", dll, "--namespace", "N", "--ignore-nullability"]);

        Assert.Equal(1, strict.Code);
        Assert.Contains("string?", strict.Err);
        Assert.True(lenient.Code == 0, lenient.Err + lenient.Out);
    }
}
