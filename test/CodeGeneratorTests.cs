using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using REPL.Attributes;
using REPL.Core;

namespace REPL.Tests;

/// <summary>
/// Step 5 oracle: grammar → generate → compile (Roslyn) → reflect → graph equals the grammar's graph,
/// over a corpus of grammars. Generated code must also satisfy every validator.
/// </summary>
public sealed class CodeGeneratorTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("repl-gen").FullName;
    private static readonly string Samples = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "samples"));

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static IEnumerable<string> CorpusFiles() =>
        Directory.GetFiles(Samples, "*.json", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(Samples, f)).OrderBy(f => f, StringComparer.Ordinal);

    public static TheoryData<string> Corpus() => new(CorpusFiles());

    private (string Dll, string Ns) Compile(IEnumerable<GeneratedFile> files, string ns)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Append(typeof(NodeAttribute).Assembly.Location)
            .Select(p => MetadataReference.CreateFromFile(p));
        var compilation = CSharpCompilation.Create(
            $"Gen_{ns}",
            files.Select(f => CSharpSyntaxTree.ParseText(f.Content, path: f.Name)),
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var dll = Path.Combine(_dir, $"{ns}.dll");
        var result = compilation.Emit(dll);
        Assert.True(result.Success, string.Join("\n", result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        return (dll, ns);
    }

    private static TypeGraph Reflect(string dll, string ns)
    {
        using var inspector = AssemblyInspector.Open(dll, [typeof(NodeAttribute).Assembly.Location]);
        return ReflectionGraphBuilder.Build(inspector.Assembly, ns);
    }

    [Theory]
    [MemberData(nameof(Corpus))]
    public void GeneratedCode_CompilesAndReflectsBackToTheSameGraph(string file)
    {
        var grammar = GrammaticalFile.Deserialize(File.ReadAllText(Path.Combine(Samples, file)));
        var expected = GrammarGraphBuilder.Build(grammar);
        var ns = "G" + Path.GetFileNameWithoutExtension(file);

        var (dll, _) = Compile(CodeGenerator.Generate(grammar, ns), ns);
        var actual = Reflect(dll, ns);

        Assert.Empty(GraphDiff.Compare(expected, actual));
        Assert.Equal(expected, actual);
        Assert.Equal(TypeGraphSerializer.Serialize(expected), TypeGraphSerializer.Serialize(actual));
    }

    // samples/stress holds reflection-stress grammars that are not meant to be rule-valid specs.
    public static TheoryData<string> ValidSpecs() =>
        new(CorpusFiles().Where(f => !f.StartsWith("stress")));

    [Theory]
    [MemberData(nameof(ValidSpecs))]
    public void GeneratedCode_PassesEveryValidator(string file)
    {
        var grammar = GrammaticalFile.Deserialize(File.ReadAllText(Path.Combine(Samples, file)));
        var ns = "V" + Path.GetFileNameWithoutExtension(file);
        var (dll, _) = Compile(CodeGenerator.Generate(grammar, ns), ns);
        using var inspector = AssemblyInspector.Open(dll, [typeof(NodeAttribute).Assembly.Location]);

        var violations = RuleEngine.Run(ReflectionGraphBuilder.Build(inspector.Assembly, ns), GrammarGraphBuilder.Build(grammar), inspector.Assembly);

        Assert.Empty(violations.Select(v => v.ToString()));
    }

    [Fact]
    public void Generation_IsDeterministic()
    {
        var grammar = GrammaticalFile.Deserialize(File.ReadAllText(Path.Combine(Samples, "stress", "attributed.json")));

        Assert.Equal(
            CodeGenerator.Generate(grammar, "X").Select(f => (f.Name, f.Content)),
            CodeGenerator.Generate(grammar, "X").Select(f => (f.Name, f.Content)));
    }

    [Theory]
    [InlineData("""{ "nouns": ["A"], "annotations": { "A": ["state:weird"] } }""", "cannot generate code for annotation 'state:weird'")]
    [InlineData("""{ "records": [ { "name": "R", "fields": [ { "name": "F", "type": "int", "validator": "R.Check" } ] } ] }""", "clashes with a declared type")]
    [InlineData("""{ "records": [ { "name": "R", "fields": [ { "name": "F", "type": "int", "validator": "Check" } ] } ] }""", "must be written Type.Method")]
    [InlineData("""{ "enums": [ { "name": "E", "values": ["a"] } ], "verbs": [ { "name": "V", "on": "E" } ] }""", "an enum cannot be a verb receiver")]
    public void Unsupported_IsReportedNotEmitted(string json, string expected)
    {
        var ex = Assert.Throws<GrammarException>(() => CodeGenerator.Generate(GrammaticalFile.Deserialize(json), "N"));

        Assert.Contains(ex.Errors, e => e.Contains(expected));
    }

    [Fact]
    public void GeneratedCatalog_CompletesNounsVerbsAndAliases()
    {
        var grammar = GrammaticalFile.Deserialize(File.ReadAllText(Path.Combine(Samples, "login.json")));
        var (dll, _) = Compile(CodeGenerator.Generate(grammar, "Cat"), "Cat");
        var catalog = Assembly.LoadFrom(dll).GetType("Cat.ReplCatalog")!;

        string[] Complete(string prefix) => (string[])catalog.GetMethod("Complete")!.Invoke(null, [prefix])!;

        Assert.Equal(new[] { "Login" }, Complete("Lo"));
        Assert.Equal(new[] { "SignIn" }, Complete("sign"));
        Assert.Equal(new[] { "Session" }, Complete("Se"));
        Assert.Equal(new[] { "Save", "Session" }, Complete("S").Where(n => n.StartsWith("Sa") || n.StartsWith("Se")));
        Assert.Empty(Complete("zzz"));
    }

    [Fact]
    public void CatalogName_IsReserved() =>
        Assert.Contains(
            Assert.Throws<GrammarException>(() => CodeGenerator.Generate(GrammaticalFile.Deserialize("""{ "nouns": ["ReplCatalog"] }"""), "N")).Errors,
            e => e.Contains("reserved"));
}
