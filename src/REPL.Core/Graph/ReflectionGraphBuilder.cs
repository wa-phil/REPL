using System.Reflection;

namespace REPL.Core;

/// <summary>
/// Reflects a consumer assembly into a <see cref="TypeGraph"/>: [Node] types are nodes, [Verb]/[Command]
/// methods are verbs, flow/state/constraint attributes become annotations. Attributes match by full name,
/// so any load context works.
/// </summary>
public static class ReflectionGraphBuilder
{
    private const string AttributeNamespace = "REPL.Attributes.";

    /// <param name="includeNamespace">When set, only <c>[Node]</c> types in exactly this namespace are included.</param>
    /// <exception cref="GraphBuildException">Node names collide, or flow attributes sit on a method that is not a verb.</exception>
    public static TypeGraph Build(Assembly assembly, string? includeNamespace = null)
    {
        var types = SafeGetTypes(assembly).Where(t => IsNode(t, includeNamespace)).ToArray();
        var errors = Collisions(types).Concat(types.SelectMany(OrphanFlowMethods)).Concat(types.SelectMany(FlagsErrors)).Concat(types.SelectMany(StructAndOverloadErrors)).ToArray();
        if (errors.Length > 0) throw new GraphBuildException(errors);
        var subject = assembly.GetName().Name;
        return types.Aggregate(new TypeGraphBuilder(), (b, t) => AddType(b, t, subject)).Build();
    }

    private static IEnumerable<string> StructAndOverloadErrors(Type type) =>
        (type.IsValueType && !type.IsEnum ? [$"{type.Name}: a [Node] must be a class, record or enum, not a struct"] : Array.Empty<string>())
            .Concat(Verbs(type).SelectMany(m => m.GetParameters().Where(p => p.ParameterType.IsByRef && !p.IsOut)
                .Select(p => $"{type.Name}.{m.Name}({p.Name}): ref and in parameters are not supported; use an out parameter or a return value")))
            .Concat(NullableStructs(type).Select(t => $"{type.Name}: nullable external value type '{t}' is not supported; wrap it or use a library value type"));

    // Nullable<T> of a struct the graph cannot classify (not a builtin, library value type or enum) would be indistinguishable from an annotated reference.
    private static IEnumerable<string> NullableStructs(Type type) =>
        SignatureTypes(type).Where(t => t.IsGenericType && t.GetGenericTypeDefinition().FullName == "System.Nullable`1")
            .Select(t => t.GetGenericArguments()[0])
            .Where(a => !a.IsEnum && !TypeNames.IsBuiltIn(a) && !TypeNames.LibraryValueTypes.Contains(a.Name))
            .Select(a => a.Name).Distinct();

    private static bool IsFlags(Type type) => type.IsEnum && type.GetCustomAttributesData().Any(a => a.AttributeType.FullName == "System.FlagsAttribute");

    // The graph keeps member names only, so a [Flags] enum must be None = 0 plus consecutive single bits (1, 2, 4, ...).
    private static IEnumerable<string> FlagsErrors(Type type) =>
        !IsFlags(type) ? []
            : type.GetFields(BindingFlags.Public | BindingFlags.Static)
                .Select(f => (f.Name, Value: Convert.ToInt64(f.GetRawConstantValue())))
                .Where(m => !(m.Name == "None" && m.Value == 0)).Select((m, i) => (m, Expected: 1L << i))
                .Where(x => x.m.Value != x.Expected)
                .Select(x => $"{type.Name}.{x.m.Name}: [Flags] members must be consecutive single bits (expected {x.Expected}, found {x.m.Value}); composite and skipped values cannot be represented");

    private static IEnumerable<string> Collisions(Type[] types) =>
        types.GroupBy(t => t.Name).Where(g => g.Count() > 1)
            .Select(g => $"node name '{g.Key}' is used by {string.Join(" and ", g.Select(t => t.FullName))}; node names must be unique (select one with --namespace)");

    private static IEnumerable<string> OrphanFlowMethods(Type type) =>
        type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName && !IsVerb(m) &&
                        m.GetCustomAttributesData().Any(a => Named([a], "FlowStart").Any() || Named([a], "FlowTail").Any()))
            .Select(m => $"{type.Name}.{m.Name}: has [FlowStart]/[FlowTail] but is not a [Verb] or [Command]");

    // Library types are known by name; any other type from outside the subject assembly is recorded as an external.
    private static IEnumerable<string> ExternalNames(Type t, string? subject) =>
        t.IsByRef || t.IsArray ? ExternalNames(t.GetElementType()!, subject)
        : t.IsGenericParameter || t.FullName == "System.Void" ? []
        : t.IsGenericType && t.GetGenericTypeDefinition().FullName == "System.Nullable`1" ? ExternalNames(t.GetGenericArguments()[0], subject)
        : (t.IsGenericType ? t.GetGenericArguments().SelectMany(a => ExternalNames(a, subject)) : [])
            .Concat(!TypeNames.IsBuiltIn(t) && t.Assembly.GetName().Name != subject && !TypeNames.LibraryTypes.Contains(t.Name.Split('`')[0])
                ? [t.Name.Split('`')[0]] : []);

    private static IEnumerable<Type> SignatureTypes(Type type) =>
        (KindOf(type) == TypeGraphKind.Record
            ? type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Select(p => p.PropertyType)
            : [])
        .Concat(Verbs(type).SelectMany(m => m.GetParameters().Select(p => p.ParameterType).Append(m.ReturnType)));

    private static TypeGraphBuilder AddType(TypeGraphBuilder builder, Type type, string? subject)
    {
        builder = SignatureTypes(type).SelectMany(t => ExternalNames(t, subject)).Aggregate(builder, (b, e) => b.AddExternal(e));
        var withNode = Annotations(type.GetCustomAttributesData()).Concat(IsFlags(type) ? ["flags"] : []).Concat(FieldSuggestions(type))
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

    private static TypeGraphKind KindOf(Type type) =>
        type.IsEnum ? TypeGraphKind.Enum
        : type.GetMethod("<Clone>$", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) is not null
            ? TypeGraphKind.Record
            : TypeGraphKind.Noun;

    private static IEnumerable<string> EnumValues(Type type) =>
        type.GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => f.Name);

    private static IEnumerable<string> FieldSuggestions(Type type) =>
        KindOf(type) != TypeGraphKind.Record ? []
            : type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .SelectMany(p => InputAnnotations(p.GetCustomAttributesData(), p.Name));

    // [Suggest] and [Encoding] on a parameter or property become `suggest:Name=...` / `encoding:Name=...` annotations on the verb or record.
    private static IEnumerable<string> InputAnnotations(IEnumerable<CustomAttributeData> attributes, string name)
    {
        var all = attributes.ToArray();
        return Named(all, "Suggest").SelectMany(StringArgs).Select(s => $"suggest:{name}={s}")
            .Concat(Named(all, "Encoding").SelectMany(StringArgs).Select(s => $"encoding:{name}={s}"));
    }

    private static IEnumerable<TypeGraphField> Fields(Type type) =>
        KindOf(type) != TypeGraphKind.Record
            ? []
            : type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Select(ToField);

    private static TypeGraphField ToField(PropertyInfo property)
    {
        var attrs = property.GetCustomAttributesData();
        return new TypeGraphField(
            property.Name,
            NullableNames.OfProperty(property),
            Named(attrs, "RegexConstraint").Select(a => (string?)a.ConstructorArguments[0].Value).FirstOrDefault(),
            Named(attrs, "SemanticValidation")
                .Select(a => $"{TypeNames.NameOf((Type)a.ConstructorArguments[0].Value!)}.{a.ConstructorArguments[1].Value}")
                .FirstOrDefault(),
            IsMutable(property));
    }

    // Mutable = public setter without the IsExternalInit modifier.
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
                NullableNames.OfParameter(p),
                p.IsOut ? TypeGraphRole.Out : TypeGraphRole.Input)),
            method.ReturnType.FullName == "System.Void" ? null : NullableNames.OfReturn(method),
            Named(attrs, "Verb").SelectMany(StringArgs),
            Annotations(attrs).Concat(method.IsStatic ? ["static"] : [])
                .Concat(method.GetParameters().SelectMany(p => InputAnnotations(p.GetCustomAttributesData(), p.Name ?? ""))));
    }

    private static IEnumerable<CustomAttributeData> Named(IEnumerable<CustomAttributeData> attrs, string name) =>
        attrs.Where(a => a.AttributeType.FullName == $"{AttributeNamespace}{name}Attribute");

    private static IEnumerable<string> StringArgs(CustomAttributeData data) =>
        data.ConstructorArguments.SelectMany(a =>
            a.Value is IEnumerable<CustomAttributeTypedArgument> list ? list.Select(x => (string)x.Value!) : [(string)a.Value!]);

    private static IEnumerable<string> Annotations(IEnumerable<CustomAttributeData> attrs)
    {
        var all = attrs.ToArray();
        return Named(all, "Command").Select(_ => "command")
            .Concat(Named(all, "FlowStart").SelectMany(StringArgs).Select(f => $"flow-start:{f}"))
            .Concat(Named(all, "FlowTail").SelectMany(StringArgs).Select(f => $"flow-tail:{f}"))
            .Concat(Named(all, "Tag").SelectMany(StringArgs).Select(t => $"tag:{t}"))
            .Concat(Named(all, "StateSingleton").Select(_ => "state:singleton"))
            .Concat(Named(all, "StateFlowContext").SelectMany(StringArgs).Select(f => $"state:flow:{f}"));
    }

    private static IReadOnlyList<Type> SafeGetTypes(Assembly assembly)
    {
        try { return assembly.GetTypes(); }
        catch (ReflectionTypeLoadException ex) { return ex.Types.OfType<Type>().ToList(); }
    }
}
