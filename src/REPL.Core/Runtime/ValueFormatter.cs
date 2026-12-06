using System.Collections;
using System.Globalization;

namespace REPL.Core;

/// <summary>Renders runtime values as indented text lines: records as `Name: value`, collections numbered, enums by name.</summary>
public static class ValueFormatter
{
    public static IEnumerable<string> Lines(object? value, string indent = "") =>
        value switch
        {
            null => [indent + "(none)"],
            string s => [indent + s],
            Enum e => [indent + e],
            IFormattable f when IsLeaf(value.GetType()) => [indent + f.ToString(null, CultureInfo.InvariantCulture)],
            IEnumerable items when value is not string => Items(items, indent),
            _ when HasOwnToString(value.GetType()) => [indent + value],
            _ when IsLeaf(value.GetType()) => [indent + value],
            _ => Properties(value, indent),
        };

    // A type that defines its own ToString (a graph prints as `TypeGraph(12 nodes)`) is shown that way, not dumped property by property.
    private static bool HasOwnToString(Type type) =>
        type.GetMethod("ToString", Type.EmptyTypes) is { } m && m.DeclaringType != typeof(object) && m.DeclaringType != typeof(ValueType) &&
        !m.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), false);

    private static bool IsLeaf(Type t) => t.IsPrimitive || t.IsEnum || t == typeof(decimal) || t == typeof(DateTime) || t == typeof(DateTimeOffset)
        || t == typeof(TimeSpan) || t == typeof(Guid) || t == typeof(Uri) || t == typeof(DateOnly) || t == typeof(TimeOnly);

    private static IEnumerable<string> Items(IEnumerable items, string indent) =>
        items.Cast<object?>().Select((item, i) => (item, i)).SelectMany(x =>
            Lines(x.item, indent + "  ").Select((l, n) => n == 0 ? $"{indent}[{x.i}] {l.TrimStart()}" : l))
            .DefaultIfEmpty(indent + "(empty)");

    private static IEnumerable<string> Properties(object value, string indent)
    {
        var properties = value.GetType().GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
            .Where(p => p.GetIndexParameters().Length == 0 && p.Name != "EqualityContract").ToArray();
        return properties.Length == 0 ? [indent + value.GetType().Name] : properties.SelectMany(p => Field(p.Name, p.GetValue(value), indent));
    }

    private static IEnumerable<string> Field(string name, object? value, string indent)
    {
        var lines = Lines(value, indent + "  ").ToArray();
        return IsInline(value) ? [$"{indent}{name}: {lines[0].TrimStart()}"] : lines.Prepend($"{indent}{name}:");
    }

    private static bool IsInline(object? v) => v is null or string or Enum || (v is not null && IsLeaf(v.GetType()));
}
