using System.Globalization;

namespace REPL.Core;

/// <summary>Parses user text into runtime values: strings, booleans, enums, nullables, and anything with a static TryParse.</summary>
public static class ValueParser
{
    public static bool TryParse(Type type, string text, out object? value, out string error)
    {
        error = $"'{text}' is not a valid {TypeNames.NameOf(type)}";
        value = null;
        var underlying = Nullable.GetUnderlyingType(type);
        if (underlying is not null) return text.Length == 0 || TryParse(underlying, text, out value, out error);
        if (type == typeof(string)) return (value = text) is not null;
        if (type == typeof(bool)) return bool.TryParse(text, out var b) && (value = b) is not null;
        if (type == typeof(char)) return text.Length == 1 && (value = text[0]) is not null;
        if (type.IsEnum) return TryParseEnum(type, text, out value, out error);
        if (type == typeof(Uri)) return Uri.TryCreate(text, UriKind.Absolute, out var uri) && (value = uri) is not null;
        return TryParseWithStatic(type, text, out value);
    }

    private static bool TryParseEnum(Type type, string text, out object? value, out string error)
    {
        var names = text.Split([',', '|', ' '], StringSplitOptions.RemoveEmptyEntries);
        var known = Enum.GetNames(type);
        var bad = names.FirstOrDefault(n => !known.Contains(n, StringComparer.OrdinalIgnoreCase));
        error = bad is null ? $"'{text}' is not a valid {type.Name}" : $"'{bad}' is not a {type.Name}; choose from {string.Join(", ", known)}";
        value = bad is null && names.Length > 0 && (names.Length == 1 || type.IsDefined(typeof(FlagsAttribute), false))
            ? Enum.Parse(type, string.Join(",", names), ignoreCase: true) : null;
        return value is not null;
    }

    private static bool TryParseWithStatic(Type type, string text, out object? value)
    {
        var withProvider = type.GetMethod("TryParse", [typeof(string), typeof(IFormatProvider), type.MakeByRefType()]);
        var simple = type.GetMethod("TryParse", [typeof(string), type.MakeByRefType()]);
        var args = withProvider is not null ? new object?[] { text, CultureInfo.InvariantCulture, null } : new object?[] { text, null };
        var ok = (withProvider ?? simple)?.Invoke(null, args) is true;
        value = ok ? args[^1] : null;
        return ok;
    }
}
