using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace REPL.Core;

/// <summary>
/// M3: builds a <see cref="TypeGraph"/> by reflecting over a compiled consumer assembly,
/// matching the grammar-built graph (M2).
/// </summary>
public static class ReflectionGraphBuilder
{
    // Non-verbs: System.Object overrides (always present) and language-emitted members.
    private static readonly HashSet<string> NonVerbNames =
        new(StringComparer.Ordinal) { "ToString", "GetHashCode", "Equals", "Finalize", "MemberwiseClone" };

    /// <summary>Reflects over the assembly's types in <paramref name="includeNamespace"/> as nodes.</summary>
    public static TypeGraph Build(Assembly assembly, string includeNamespace)
    {
        var types = SafeGetTypes(assembly)
            .Where(IsNodeCandidate(includeNamespace))
            .ToArray();
        var builder = types
            .Aggregate(new TypeGraphBuilder(), (acc, type) => acc.AddNode(type.Name));
        builder = types.Aggregate(builder, (acc, type) => AddVerbs(acc, type));
        return builder.Build();
    }

    private static TypeGraphBuilder AddVerbs(TypeGraphBuilder builder, Type type) =>
        type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => !IsNonVerb(m))
            .Aggregate(builder, (acc, method) => AddVerb(acc, method));

    // Excludes System.Object overrides and language-emitted members (accessors, record Clone/Deconstruct).
    private static bool IsNonVerb(MethodInfo method) =>
        NonVerbNames.Contains(method.Name) ||
        method.CustomAttributes.Any(a => a.AttributeType == typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute));

    private static TypeGraphBuilder AddVerb(TypeGraphBuilder builder, MethodInfo method)
    {
        var receiver = method.DeclaringType!.Name;
        var builderWithReturn = method.ReturnType != typeof(void)
            ? builder.AddReturn(receiver, NameOf(method.ReturnType), method.Name)
            : builder;
        return method.GetParameters()
            .Aggregate(builderWithReturn, (acc, parameter) =>
                parameter.IsOut
                    ? acc.AddOut(receiver, NameOf(parameter.ParameterType), method.Name)
                    : acc.AddInput(receiver, NameOf(parameter.ParameterType), method.Name));
    }

    private static Func<Type, bool> IsNodeCandidate(string includeNamespace) => type =>
        type.DeclaringType is null &&
        type.IsPublic &&
        type.Namespace == includeNamespace &&
        !IsBuiltIn(type);

    // C# keyword names ("bool"), not reflection's "Boolean": keeps the graph byte-identical.
    private static readonly Dictionary<Type, string> Keywords = new()
    {
        [typeof(bool)] = "bool",
        [typeof(byte)] = "byte",
        [typeof(sbyte)] = "sbyte",
        [typeof(char)] = "char",
        [typeof(short)] = "short",
        [typeof(ushort)] = "ushort",
        [typeof(int)] = "int",
        [typeof(uint)] = "uint",
        [typeof(long)] = "long",
        [typeof(ulong)] = "ulong",
        [typeof(float)] = "float",
        [typeof(double)] = "double",
        [typeof(decimal)] = "decimal",
        [typeof(string)] = "string",
        [typeof(object)] = "object",
    };

    // Primitives, string, decimal, and object are built-ins: they carry an edge but are not nodes.
    private static bool IsBuiltIn(Type type) =>
        type.IsPrimitive ||
        type == typeof(string) ||
        type == typeof(decimal) ||
        type == typeof(object);

    // out/ref parameters report as byref types ("Boolean&"); use the element type as the node name.
    private static string NameOf(Type type)
    {
        type = type.IsByRef ? type.GetElementType()! : type;
        return Keywords.TryGetValue(type, out var keyword) ? keyword : type.Name;
    }

    private static IReadOnlyList<Type> SafeGetTypes(Assembly assembly)
    {
        try { return assembly.GetTypes().ToList(); }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.Where(t => t is not null).Cast<Type>().ToList();
        }
    }
}
