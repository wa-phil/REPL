using System.Reflection;

namespace REPL.Core;

/// <summary>A loaded assembly paired with its graph: maps graph names and signatures back to runtime types and methods.</summary>
public sealed class RuntimeModel(Assembly assembly, TypeGraph graph)
{
    public Assembly Assembly { get; } = assembly;
    public TypeGraph Graph { get; } = graph;

    public Type? TypeOf(string nodeName) =>
        Graph.NodeByName(nodeName) is null ? null
        : Types().FirstOrDefault(t => t.IsPublic && t.DeclaringType is null && t.Name == nodeName);

    public MethodInfo? Method(string nodeName, string signature) =>
        TypeOf(nodeName)?.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .FirstOrDefault(m => !m.IsSpecialName && Signature(m) == signature);

    /// <summary>Exact for the runtime: plain type names carry `?` only for Nullable&lt;T&gt;, matching the graph's identity.</summary>
    public static string Signature(MethodInfo method) =>
        $"{method.Name}({string.Join(",", method.GetParameters().Select(p => (p.IsOut ? "out " : "") + TypeNames.NameOf(p.ParameterType)))})";

    private IEnumerable<Type> Types()
    {
        try { return Assembly.GetTypes(); }
        catch (ReflectionTypeLoadException ex) { return ex.Types.OfType<Type>(); }
    }
}
