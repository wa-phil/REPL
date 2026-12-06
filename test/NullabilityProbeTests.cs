using System.Reflection;
using REPL.Core;

namespace REPL.Tests;

/// <summary>
/// Verifies the assumption Step 13 rests on: NullabilityInfoContext agrees on runtime and MetadataLoadContext types for reference
/// types. (It does not for Nullable&lt;T&gt;, where MLC reports NotNull, so value nullables are named from the type, never from this.)
/// </summary>
public sealed class NullabilityProbeTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("repl-null").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private const string Source = """
    #nullable enable
    using System.Collections.Generic; using REPL.Attributes;
    namespace N;
    public sealed class Foo { }
    [Node] public sealed class C
    {
        [Verb] public string? M(string? a, string b, List<string?> c, Foo?[] d, Dictionary<string, List<int>?>? e, out string? f) { f = null; return null; }
    }
    """;

    private static string Describe(MethodInfo m)
    {
        var ctx = new NullabilityInfoContext();
        return string.Join(" | ", m.GetParameters().Select(p => $"{p.Name}:{ctx.Create(p).ReadState}/{ctx.Create(p).WriteState}/{string.Join(",", ctx.Create(p).GenericTypeArguments.Select(a => a.ReadState))}/{ctx.Create(p).ElementType?.ReadState}"))
            + $" | ret:{ctx.Create(m.ReturnParameter).ReadState}";
    }

    [Fact]
    public void RuntimeAndMetadataLoadContext_ReportTheSameNullability()
    {
        var dll = TestCompiler.Compile(_dir, "NullProbe", Source);
        var runtime = Describe(Assembly.LoadFrom(dll).GetType("N.C")!.GetMethod("M")!);
        using var inspector = AssemblyInspector.Open(dll);
        var metadata = Describe(inspector.Assembly.GetType("N.C")!.GetMethod("M")!);

        Assert.Equal(runtime, metadata);
        Assert.Contains("a:Nullable", runtime);
        Assert.Contains("b:NotNull", runtime);
        Assert.Contains("f:Nullable", runtime);
    }
}
