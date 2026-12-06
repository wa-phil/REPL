using System.Reflection;

namespace REPL.Core;

/// <summary>
/// Builds a <see cref="TypeGraph"/> by reflecting over a compiled consumer assembly. Discovery is
/// attribute-driven: <c>[Node]</c> types are nodes, <c>[Verb]</c>/<c>[Command]</c> methods are verbs, and
/// the flow/state/constraint attributes become annotations. Attributes are matched by full name via
/// <see cref="CustomAttributeData"/>, so the builder works in any load context.
/// </summary>
public static class ReflectionGraphBuilder
{
    private const string AttributeNamespace = "REPL.Attributes.";

    /// <param name="includeNamespace">When set, only <c>[Node]</c> types in exactly this namespace are included.</param>
    public static TypeGraph Build(Assembly assembly, string? includeNamespace = null) =>
        SafeGetTypes(assembly)
            .Where(t => IsNode(t, includeNamespace))
            .Aggregate(new TypeGraphBuilder(), AddType)
            .Build();

    private static TypeGraphBuilder AddType(TypeGraphBuilder builder, Type type)
    {
        var withNode = Annotations(type.GetCustomAttributesData())
            .Aggregate(builder.AddNode(type.Name, KindOf(type)), (b, a) => b.AddAnnotation(type.Name, a));
        var withMembers = type.IsEnum
            ? EnumValues(type).Aggregate(withNode, (b, v) => b.AddValue(type.Name, v))
            : Fields(type).Aggregate(withNode, (b, f) => b.AddField(type.Name, f));
        return Verbs(type).Aggregate(withMembers, (b, m) => b.AddVerb(type.Name, ToVerb(m)));
    }

    private static bool IsNode(Type type, string? ns) =>
        type.IsPublic && type.DeclaringType is null &&
        (ns is null || type.Namespace == ns) &&
        Named(type.GetCustomAttributesData(), "Node").Any();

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
            : type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Select(ToField);

    private static TypeGraphField ToField(PropertyInfo property)
    {
        var attrs = property.GetCustomAttributesData();
        return new TypeGraphField(
            property.Name,
            TypeNames.NameOf(property.PropertyType),
            Named(attrs, "RegexConstraint").Select(a => (string?)a.ConstructorArguments[0].Value).FirstOrDefault(),
            Named(attrs, "SemanticValidation")
                .Select(a => $"{TypeNames.NameOf((Type)a.ConstructorArguments[0].Value!)}.{a.ConstructorArguments[1].Value}")
                .FirstOrDefault(),
            IsMutable(property));
    }

    // A public setter that is not init-only (no IsExternalInit modifier) lets an instance change after construction.
    private static bool IsMutable(PropertyInfo property) =>
        property.SetMethod is { IsPublic: true } setter &&
        !setter.ReturnParameter.GetRequiredCustomModifiers().Any(m => m.FullName == "System.Runtime.CompilerServices.IsExternalInit");

    private static IEnumerable<MethodInfo> Verbs(Type type) =>
        type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName && IsVerb(m));

    private static bool IsVerb(MethodInfo method) =>
        method.GetCustomAttributesData() is var attrs && (Named(attrs, "Verb").Any() || Named(attrs, "Command").Any());

    private static TypeGraphVerb ToVerb(MethodInfo method)
    {
        var attrs = method.GetCustomAttributesData();
        return new TypeGraphVerb(
            method.Name,
            method.GetParameters().Select(p => new TypeGraphParam(
                p.Name ?? "",
                TypeNames.NameOf(p.ParameterType),
                p.IsOut ? TypeGraphRole.Out : TypeGraphRole.Input)),
            method.ReturnType.FullName == "System.Void" ? null : TypeNames.NameOf(method.ReturnType),
            Named(attrs, "Verb").SelectMany(StringArgs),
            Annotations(attrs).Concat(method.IsStatic ? ["static"] : []));
    }

    private static IEnumerable<CustomAttributeData> Named(IEnumerable<CustomAttributeData> attrs, string name) =>
        attrs.Where(a => a.AttributeType.FullName == $"{AttributeNamespace}{name}Attribute");

    // String constructor arguments, flattening a trailing params array.
    private static IEnumerable<string> StringArgs(CustomAttributeData data) =>
        data.ConstructorArguments.SelectMany(a =>
            a.Value is IEnumerable<CustomAttributeTypedArgument> list ? list.Select(x => (string)x.Value!) : [(string)a.Value!]);

    private static IEnumerable<string> Annotations(IEnumerable<CustomAttributeData> attrs)
    {
        var all = attrs.ToArray();
        return Named(all, "Command").Select(_ => "command")
            .Concat(Named(all, "FlowStart").SelectMany(StringArgs).Select(f => $"flow-start:{f}"))
            .Concat(Named(all, "FlowTail").SelectMany(StringArgs).Select(f => $"flow-tail:{f}"))
            .Concat(Named(all, "StateSingleton").Select(_ => "state:singleton"))
            .Concat(Named(all, "StateFlowContext").SelectMany(StringArgs).Select(f => $"state:flow:{f}"));
    }

    private static IReadOnlyList<Type> SafeGetTypes(Assembly assembly)
    {
        try { return assembly.GetTypes(); }
        catch (ReflectionTypeLoadException ex) { return ex.Types.OfType<Type>().ToList(); }
    }
}
