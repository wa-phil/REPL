using System.Text.RegularExpressions;

namespace REPL.Core;

/// <summary>
/// The one canonical type-name function shared by the grammar and reflection builders, so the same
/// type always yields the same string: C# keywords for built-ins, <c>T[]</c>, <c>T?</c>, <c>G&lt;A,B&gt;</c>.
/// </summary>
public static class TypeNames
{
    private static readonly Dictionary<string, string> Keywords = new()
    {
        ["System.Boolean"] = "bool", ["System.Byte"] = "byte", ["System.SByte"] = "sbyte",
        ["System.Char"] = "char", ["System.Int16"] = "short", ["System.UInt16"] = "ushort",
        ["System.Int32"] = "int", ["System.UInt32"] = "uint", ["System.Int64"] = "long",
        ["System.UInt64"] = "ulong", ["System.Single"] = "float", ["System.Double"] = "double",
        ["System.Decimal"] = "decimal", ["System.String"] = "string", ["System.Object"] = "object",
    };

    /// <summary>Built-in keyword types: an edge target, never a node.</summary>
    public static readonly IReadOnlySet<string> BuiltIns = Keywords.Values.ToHashSet();

    /// <summary>Library types a grammar may reference without declaring them.</summary>
    public static readonly IReadOnlySet<string> LibraryTypes = new HashSet<string>
    {
        "List", "IList", "IReadOnlyList", "IEnumerable", "ICollection", "IReadOnlyCollection",
        "Dictionary", "IReadOnlyDictionary", "HashSet", "ISet", "Task", "ValueTask",
        "DateTime", "DateTimeOffset", "TimeSpan", "DateOnly", "TimeOnly", "Guid", "Uri",
        "CancellationToken", "Stream", "IProgress", "IAsyncEnumerable", "IDisposable", "Exception", "Version",
    };

    /// <summary>Library value types, for which a trailing <c>?</c> is a real <c>Nullable&lt;T&gt;</c>.</summary>
    public static readonly IReadOnlySet<string> LibraryValueTypes = new HashSet<string>
    {
        "DateTime", "DateTimeOffset", "TimeSpan", "DateOnly", "TimeOnly", "Guid", "CancellationToken",
    };

    private static readonly IReadOnlySet<string> ValueKeywords = BuiltIns.Except(["string", "object"]).ToHashSet();

    /// <summary>
    /// The type with reference-type nullability annotations removed: `string?` and `List&lt;int&gt;?` lose the `?`, while value-type
    /// nullables (`int?`, and any name in <paramref name="valueTypes"/>, i.e. the graph's enums) keep it, being different C# types.
    /// Verb signatures use this so annotations never change a verb's identity.
    /// </summary>
    public static string Identity(string typeName, IReadOnlySet<string>? valueTypes = null) =>
        Regex.Replace(typeName, @"([A-Za-z_]\w*|[>\]])\?", m => IsValue(m.Groups[1].Value, valueTypes) ? m.Value : m.Groups[1].Value);

    private static bool IsValue(string identifier, IReadOnlySet<string>? valueTypes) =>
        ValueKeywords.Contains(identifier) || LibraryValueTypes.Contains(identifier) || (valueTypes?.Contains(identifier) ?? false);

    /// <summary>Removes insignificant whitespace so equal types compare equal (<c>Dictionary&lt;string, int&gt;</c>).</summary>
    public static string Normalize(string typeName) => Regex.Replace(typeName, @"\s+", "");

    private static readonly Regex Identifier = new(@"[A-Za-z_][A-Za-z0-9_]*", RegexOptions.Compiled);

    /// <summary>Whether the type is a built-in keyword type (matched by name, so it works across load contexts).</summary>
    public static bool IsBuiltIn(Type type) => type.FullName is { } n && Keywords.ContainsKey(n);

    public static string NameOf(Type type) =>
        type.IsByRef ? NameOf(type.GetElementType()!)
        : type.IsArray ? NameOf(type.GetElementType()!) + "[]"
        : type.IsGenericType && type.GetGenericTypeDefinition().FullName == "System.Nullable`1"
            ? NameOf(type.GetGenericArguments()[0]) + "?"
        : type.FullName is { } full && Keywords.TryGetValue(full, out var keyword) ? keyword
        : type.IsGenericType
            ? $"{type.Name.Split('`')[0]}<{string.Join(",", type.GetGenericArguments().Select(NameOf))}>"
        : type.Name;

    /// <summary>Every identifier inside a type string (<c>List&lt;Token&gt;</c> yields List, Token).</summary>
    public static IEnumerable<string> Identifiers(string typeName) =>
        Identifier.Matches(typeName).Select(m => m.Value);
}
