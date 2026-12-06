using System.Reflection;

namespace REPL.Core;

/// <summary>
/// Canonical type names with nullable-reference annotations (<c>string?</c>, <c>List&lt;string?&gt;?</c>), read from compiler metadata.
/// Value-type nullables (<c>int?</c>) are named from the type itself: NullabilityInfoContext does not recognise
/// Nullable&lt;T&gt; across load contexts, but agrees with the runtime for every reference type.
/// </summary>
public static class NullableNames
{
    public static string OfParameter(ParameterInfo parameter)
    {
        var info = new NullabilityInfoContext().Create(parameter);
        return Name(parameter.ParameterType, info, parameter.IsOut ? info.ReadState : info.WriteState);
    }

    public static string OfReturn(MethodInfo method) =>
        Name(method.ReturnType, new NullabilityInfoContext().Create(method.ReturnParameter), null);

    public static string OfProperty(PropertyInfo property) =>
        Name(property.PropertyType, new NullabilityInfoContext().Create(property), null);

    private static string Name(Type type, NullabilityInfo info, NullabilityState? top) =>
        type.IsByRef ? Name(type.GetElementType()!, info.ElementType ?? info, top)
        : type.IsGenericType && type.GetGenericTypeDefinition().FullName == "System.Nullable`1" ? TypeNames.NameOf(type)
        : type.IsArray ? Name(type.GetElementType()!, info.ElementType!, null) + "[]" + Mark(type, top ?? info.ReadState)
        : type.IsGenericType
            ? $"{type.Name.Split('`')[0]}<{string.Join(",", type.GetGenericArguments().Zip(info.GenericTypeArguments, (t, i) => Name(t, i, null)))}>{Mark(type, top ?? info.ReadState)}"
        : TypeNames.NameOf(type) + Mark(type, top ?? info.ReadState);

    private static string Mark(Type type, NullabilityState state) => !type.IsValueType && state == NullabilityState.Nullable ? "?" : "";
}
