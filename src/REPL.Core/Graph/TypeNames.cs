using System.Text.RegularExpressions;

namespace REPL.Core;

/// <summary>
/// The one canonical type-name function shared by the grammar and reflection builders, so the same
/// type always yields the same string: C# keywords for built-ins, <c>T[]</c>, <c>T?</c>, <c>G&lt;A,B&gt;</c>.
/// </summary>
public static class TypeNames
{
    private static readonly Dictionary<Type, string> Keywords = new()
    {
        [typeof(bool)] = "bool", [typeof(byte)] = "byte", [typeof(sbyte)] = "sbyte",
        [typeof(char)] = "char", [typeof(short)] = "short", [typeof(ushort)] = "ushort",
        [typeof(int)] = "int", [typeof(uint)] = "uint", [typeof(long)] = "long",
        [typeof(ulong)] = "ulong", [typeof(float)] = "float", [typeof(double)] = "double",
        [typeof(decimal)] = "decimal", [typeof(string)] = "string", [typeof(object)] = "object",
    };

    /// <summary>Built-in keyword types: an edge target, never a node.</summary>
    public static readonly IReadOnlySet<string> BuiltIns = Keywords.Values.ToHashSet();

    /// <summary>Library types a grammar may reference without declaring them.</summary>
    public static readonly IReadOnlySet<string> LibraryTypes = new HashSet<string>
    {
        "List", "IList", "IReadOnlyList", "IEnumerable", "ICollection", "IReadOnlyCollection",
        "Dictionary", "IReadOnlyDictionary", "HashSet", "ISet", "Task", "ValueTask",
        "DateTime", "DateTimeOffset", "TimeSpan", "DateOnly", "TimeOnly", "Guid", "Uri",
    };

    private static readonly Regex Identifier = new(@"[A-Za-z_][A-Za-z0-9_]*", RegexOptions.Compiled);

    public static string NameOf(Type type) =>
        type.IsByRef ? NameOf(type.GetElementType()!)
        : type.IsArray ? NameOf(type.GetElementType()!) + "[]"
        : Nullable.GetUnderlyingType(type) is { } inner ? NameOf(inner) + "?"
        : Keywords.TryGetValue(type, out var keyword) ? keyword
        : type.IsGenericType
            ? $"{type.Name.Split('`')[0]}<{string.Join(",", type.GetGenericArguments().Select(NameOf))}>"
        : type.Name;

    /// <summary>Every identifier inside a type string (<c>List&lt;Token&gt;</c> yields List, Token).</summary>
    public static IEnumerable<string> Identifiers(string typeName) =>
        Identifier.Matches(typeName).Select(m => m.Value);
}
