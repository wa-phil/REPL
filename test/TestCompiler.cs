using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using REPL.Attributes;
using REPL.Core;

namespace REPL.Tests;

/// <summary>Compiles C# sources with Roslyn against the runtime and REPL.Attributes, then reflects them like `REPL validate` does.</summary>
public static class TestCompiler
{
    public static string AttributesDll => typeof(NodeAttribute).Assembly.Location;

    public static string ToolDll => typeof(REPL.Core.RuleSet).Assembly.Location;

    public static string Compile(string directory, string assemblyName, IEnumerable<(string Name, string Content)> files, params string[] extraReferences) =>
        Compile(directory, assemblyName, files, OptimizationLevel.Debug, extraReferences);

    public static string Compile(string directory, string assemblyName, IEnumerable<(string Name, string Content)> files, OptimizationLevel level, params string[] extraReferences)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Append(AttributesDll).Concat(extraReferences)
            .Select(p => MetadataReference.CreateFromFile(p));
        var compilation = CSharpCompilation.Create(
            assemblyName,
            files.Select(f => CSharpSyntaxTree.ParseText(f.Content, path: f.Name)),
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: level));
        var dll = Path.Combine(directory, $"{assemblyName}.dll");
        var result = compilation.Emit(dll);
        Assert.True(result.Success, string.Join("\n", result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        return dll;
    }

    public static string Compile(string directory, string assemblyName, string source) =>
        Compile(directory, assemblyName, [("Source.cs", source)]);

    public static TypeGraph Reflect(string dll, string? ns = null)
    {
        using var inspector = AssemblyInspector.Open(dll, [AttributesDll]);
        return ReflectionGraphBuilder.Build(inspector.Assembly, ns);
    }
}
