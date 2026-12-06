using System.Reflection;
using System.Runtime.CompilerServices;

namespace REPL.Core;

/// <summary>
/// Builds a <see cref="TypeGraph"/> by reflecting over a compiled consumer assembly, producing the
/// same canonical graph the grammar builder produces for the same subject.
/// </summary>
public static class ReflectionGraphBuilder
{
    // System.Object overrides: always present, never verbs.
    private static readonly HashSet<string> NonVerbNames =
        new(StringComparer.Ordinal) { "ToString", "GetHashCode", "Equals", "Finalize", "MemberwiseClone" };

    /// <summary>Reflects over the assembly's public top-level types in <paramref name="includeNamespace"/>.</summary>
    public static TypeGraph Build(Assembly assembly, string includeNamespace)
    {
        var types = SafeGetTypes(assembly).Where(IsNodeCandidate(includeNamespace)).ToArray();
        return types.Aggregate(new TypeGraphBuilder(), AddType).Build();
    }

    private static TypeGraphBuilder AddType(TypeGraphBuilder builder, Type type)
    {
        var node = builder.AddNode(type.Name, KindOf(type));
        var withMembers = type.IsEnum
            ? EnumValues(type).Aggregate(node, (b, v) => b.AddValue(type.Name, v))
            : Fields(type).Aggregate(node, (b, f) => b.AddField(type.Name, f));
        return Verbs(type).Aggregate(withMembers, (b, m) => b.AddVerb(type.Name, ToVerb(m)));
    }

    // Records are recognised by the compiler-synthesized clone method.
    private static TypeGraphKind KindOf(Type type) =>
        type.IsEnum ? TypeGraphKind.Enum
        : type.GetMethod("<Clone>$", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) is not null
            ? TypeGraphKind.Record
            : TypeGraphKind.Noun;

    private static IEnumerable<string> EnumValues(Type type) =>
        type.GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => f.Name);

    private static IEnumerable<TypeGraphField> Fields(Type type) =>
        KindOf(type) != TypeGraphKind.Record
            ? []
            : type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Select(p => new TypeGraphField(p.Name, TypeNames.NameOf(p.PropertyType)));

    private static IEnumerable<MethodInfo> Verbs(Type type) =>
        type.IsEnum
            ? []
            : type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => !IsNonVerb(m));

    // Excludes object overrides, property accessors, and compiler-synthesized members (record Clone/Deconstruct).
    private static bool IsNonVerb(MethodInfo method) =>
        NonVerbNames.Contains(method.Name) ||
        method.IsSpecialName ||
        method.CustomAttributes.Any(a => a.AttributeType == typeof(CompilerGeneratedAttribute));

    private static TypeGraphVerb ToVerb(MethodInfo method) =>
        new(method.Name,
            method.GetParameters().Select(p => new TypeGraphParam(
                p.Name ?? "",
                TypeNames.NameOf(p.ParameterType),
                p.IsOut ? TypeGraphRole.Out : TypeGraphRole.Input)),
            method.ReturnType == typeof(void) ? null : TypeNames.NameOf(method.ReturnType));

    private static Func<Type, bool> IsNodeCandidate(string includeNamespace) => type =>
        type.DeclaringType is null &&
        type.IsPublic &&
        type.Namespace == includeNamespace &&
        !IsBuiltIn(type);

    // Primitives, string, decimal and object carry edges but are not nodes.
    private static bool IsBuiltIn(Type type) =>
        type.IsPrimitive || type == typeof(string) || type == typeof(decimal) || type == typeof(object);

    private static IReadOnlyList<Type> SafeGetTypes(Assembly assembly)
    {
        try { return assembly.GetTypes(); }
        catch (ReflectionTypeLoadException ex) { return ex.Types.OfType<Type>().ToList(); }
    }
}
