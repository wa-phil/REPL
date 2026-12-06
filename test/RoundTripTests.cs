using REPL.Core;

namespace REPL.Tests;

/// <summary>
/// The extract-then-diff guarantee, as a property over real C#: for each implementation, the grammar extracted by
/// reflection must diff clean against that implementation, round-trip to the same graph, and pass the rules.
/// </summary>
public sealed class RoundTripTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("repl-rt").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private const string Header = "using System; using System.Collections.Generic; using System.IO; using System.Net.Http; using System.Threading; using System.Threading.Tasks; using REPL.Attributes;\n#nullable enable\n";

    public static TheoryData<string, string> Implementations() => new()
    {
        { "OutBeforeInput", Header + "namespace RT1; [Node] public sealed class P { [Verb] public bool TryParse(out int value, string text) { value = 0; return true; } [Verb] public void Mixed(int a, out string b, int c) { b = \"\"; } }" },
        { "ExternalsAndLibraries", Header + "namespace RT2; [Node] public sealed class C { [Command] public Task<Stream> Fetch(HttpClient client, CancellationToken ct, string? note) => default!; }" },
        { "NullableAndGenerics", Header + "namespace RT3; [Node] public enum E { A, B } [Node] public sealed record R { public int? N { get; init; } public E? Kind { get; init; } public string? Text { get; init; } public Dictionary<string, List<int>> Map { get; init; } = default!; } [Node] public sealed class S { [Verb] public R[] Many(IReadOnlyList<R> input, E? kind, int? n) => default!; }" },
        { "StaticAndOverloads", Header + "namespace RT4; [Node] public sealed class T { [Verb] public static T Make() => new(); [Verb] public int F(int x) => x; [Verb] public int F(string x) => 0; [Verb(\"Go\")] public void G() { } }" },
    };

    [Theory]
    [MemberData(nameof(Implementations))]
    public void ExtractedGrammar_DiffsCleanAndRoundTrips(string name, string source)
    {
        var dll = TestCompiler.Compile(_dir, name, source);
        var reflected = TestCompiler.Reflect(dll);

        var spec = GrammarFromGraphBuilder.Build(reflected);
        var specGraph = GrammarGraphBuilder.Build(GrammaticalFile.Deserialize(spec.Serialize()));

        Assert.Empty(GrammarValidator.Validate(spec));
        Assert.Empty(GraphDiff.Compare(specGraph, reflected));
        Assert.Equal(reflected, specGraph);
        Assert.Equal(spec.Serialize(), GrammarFromGraphBuilder.Build(specGraph).Serialize());
    }

    [Theory]
    [MemberData(nameof(Implementations))]
    public void ReflectedImplementation_PassesRulesWithoutASpec(string name, string source)
    {
        var reflected = TestCompiler.Reflect(TestCompiler.Compile(_dir, name + "R", source));

        Assert.Empty(RuleEngine.Run(reflected, disabled: BuiltInRules.PolicyCodes).Select(v => v.ToString()));
    }

    [Theory]
    [InlineData("OutBeforeInput")]
    [InlineData("NullableAndGenerics")]
    [InlineData("StaticAndOverloads")]
    public void ExtractedGrammar_GeneratesCodeThatReflectsBack(string name)
    {
        var source = Implementations().Select(d => ((string)d[0], (string)d[1])).Single(x => x.Item1 == name).Item2;
        var reflected = TestCompiler.Reflect(TestCompiler.Compile(_dir, name + "G", source));
        var ns = "Regen" + name;

        var regenerated = TestCompiler.Compile(_dir, ns, CodeGenerator.Generate(GrammarFromGraphBuilder.Build(reflected), ns).Select(f => (f.Name, f.Content)));

        Assert.Empty(GraphDiff.Compare(reflected, TestCompiler.Reflect(regenerated, ns)));
    }

    [Fact]
    public void ExternalTypes_AreRecordedNotFlagged()
    {
        var reflected = TestCompiler.Reflect(TestCompiler.Compile(_dir, "Ext", Implementations().Select(d => ((string)d[0], (string)d[1])).Single(x => x.Item1 == "ExternalsAndLibraries").Item2));

        Assert.Equal(new[] { "HttpClient" }, reflected.Externals);
        Assert.Equal("Task<Stream>", reflected.NodeByName("C")!.Verbs.Single().ReturnType);
    }

    [Fact]
    public void OutBeforeInput_KeepsDeclaredParameterOrder() =>
        Assert.Equal(
            new[] { "TryParse(out int,string)", "Mixed(int,out string,int)" }.OrderBy(x => x, StringComparer.Ordinal),
            TestCompiler.Reflect(TestCompiler.Compile(_dir, "Ord", Implementations().Select(d => ((string)d[0], (string)d[1])).Single(x => x.Item1 == "OutBeforeInput").Item2))
                .NodeByName("P")!.Verbs.Select(v => v.Signature));

    [Fact]
    public void SameNodeNameInTwoNamespaces_IsRejected()
    {
        var dll = TestCompiler.Compile(_dir, "Dup", Header + "namespace A { [Node] public sealed class Thing {} } namespace B { [Node] public sealed class Thing {} }");

        var ex = Assert.Throws<GraphBuildException>(() => TestCompiler.Reflect(dll));

        var message = ex.Errors.Single();
        Assert.Contains("node name 'Thing' is used by", message);
        Assert.Contains("A.Thing", message);
        Assert.Contains("B.Thing", message);
        Assert.Single(TestCompiler.Reflect(dll, "A").Nodes);
    }

    [Fact]
    public void FlowAttributeWithoutVerb_IsRejected()
    {
        var dll = TestCompiler.Compile(_dir, "Orphan", Header + "namespace O; [Node] public sealed class X { [FlowStart(\"f\")] public int M() => 0; }");

        Assert.Contains("X.M: has [FlowStart]/[FlowTail] but is not a [Verb] or [Command]",
            Assert.Throws<GraphBuildException>(() => TestCompiler.Reflect(dll)).Errors.Single());
    }
}
