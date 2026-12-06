using System.Text.Json;
using System.Text.RegularExpressions;

namespace REPL.Core;

public abstract record EncodedValue
{
    public sealed record Scalar(string Text) : EncodedValue;
    public sealed record Items(IReadOnlyList<EncodedValue> Values) : EncodedValue;
    public sealed record Pairs(IReadOnlyList<(EncodedValue Key, EncodedValue Value)> Entries) : EncodedValue;
}

/// <summary>
/// The codec for <see cref="EncodingSpec"/>: decode a string into values, encode values back with the right escaping, and validate. The escape
/// character protects the separator, the pair character and itself inside an element; a dangling escape is an error.
/// </summary>
public static class Encodings
{
    private static readonly Regex CodeShape = new(@"^[A-Za-z][A-Za-z0-9]*$", RegexOptions.Compiled);

    public static EncodedValue Decode(EncodingSpec spec, string text) => spec switch
    {
        EncodingSpec.List l => text.Length == 0 ? new EncodedValue.Items([]) : new EncodedValue.Items(SplitRaw(text, l.Separator, l.Escape).Select(s => Decode(l.Item, Unescape(s, l.Escape))).ToArray()),
        EncodingSpec.Map m => text.Length == 0 ? new EncodedValue.Pairs([]) : new EncodedValue.Pairs(SplitRaw(text, m.Separator, m.Escape).Select(s => DecodePair(m, s)).ToArray()),
        _ => new EncodedValue.Scalar(text),
    };

    private static (EncodedValue, EncodedValue) DecodePair(EncodingSpec.Map map, string segment)
    {
        var parts = SplitRaw(segment, map.Pair, map.Escape, limit: 2);
        if (parts.Count != 2) throw new EncodingException($"'{segment}' is not a key{map.Pair}value pair");
        return (Decode(map.Key, Unescape(parts[0], map.Escape)), Decode(map.Value, Unescape(parts[1], map.Escape)));
    }

    public static string Encode(EncodingSpec spec, EncodedValue value) => (spec, value) switch
    {
        (EncodingSpec.List l, EncodedValue.Items i) => string.Join(l.Separator, i.Values.Select(v => Escape(Encode(l.Item, v), l.Escape, l.Separator))),
        (EncodingSpec.Map m, EncodedValue.Pairs p) => string.Join(m.Separator, p.Entries.Select(e =>
            Escape(Encode(m.Key, e.Key), m.Escape, m.Separator, m.Pair) + m.Pair + Escape(Encode(m.Value, e.Value), m.Escape, m.Separator, m.Pair))),
        (_, EncodedValue.Scalar s) => s.Text,
        _ => throw new EncodingException($"a value of that shape cannot be encoded as {spec}"),
    };

    /// <summary>Encodes text items as a list spec such as <c>list(path(file,*.json))</c>.</summary>
    public static string EncodeList(string spec, IEnumerable<string> items) =>
        Encode(ListOf(spec), new EncodedValue.Items(items.Select(i => (EncodedValue)new EncodedValue.Scalar(i)).ToArray()));

    /// <summary>Decodes a list spec's string into its text items; an empty or missing string is an empty list.</summary>
    public static IReadOnlyList<string> DecodeList(string spec, string? text) =>
        ((EncodedValue.Items)Decode(ListOf(spec), text ?? "")).Values.OfType<EncodedValue.Scalar>().Select(s => s.Text).ToArray();

    private static EncodingSpec.List ListOf(string spec) =>
        EncodingSpec.Parse(spec) as EncodingSpec.List ?? throw new EncodingException($"'{spec}' is not a list encoding");

    /// <summary>Everything wrong with <paramref name="text"/> as <paramref name="spec"/>; empty when it is fine. <paramref name="enumMembers"/> may name an enum's members.</summary>
    public static IReadOnlyList<string> Validate(EncodingSpec spec, string text, Func<string, IReadOnlyList<string>?>? enumMembers = null)
    {
        try { return Check(spec, Decode(spec, text), enumMembers); }
        catch (EncodingException ex) { return [ex.Message]; }
    }

    private static IReadOnlyList<string> Check(EncodingSpec spec, EncodedValue value, Func<string, IReadOnlyList<string>?>? members) => (spec, value) switch
    {
        (EncodingSpec.List l, EncodedValue.Items i) => i.Values.SelectMany(v => Check(l.Item, v, members)).ToArray(),
        (EncodingSpec.Map m, EncodedValue.Pairs p) => p.Entries.SelectMany(e => Check(m.Key, e.Key, members).Concat(Check(m.Value, e.Value, members))).ToArray(),
        (_, EncodedValue.Scalar s) => CheckScalar(spec, s.Text, members),
        _ => [],
    };

    private static IReadOnlyList<string> CheckScalar(EncodingSpec spec, string text, Func<string, IReadOnlyList<string>?>? members)
    {
        var ok = spec switch
        {
            EncodingSpec.Code => CodeShape.IsMatch(text),
            EncodingSpec.Int => int.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out _),
            EncodingSpec.Bool => text is "true" or "false" or "True" or "False",
            EncodingSpec.Json => IsJson(text),
            EncodingSpec.Path => text.Trim().Length > 0 && !text.Contains('\0'),
            EncodingSpec.Enum e => members?.Invoke(e.Name) is not { } names || names.Contains(text, StringComparer.OrdinalIgnoreCase),
            _ => true,
        };
        return ok ? [] : [$"'{text}' is not a valid {Describe(spec)}"];
    }

    private static string Describe(EncodingSpec spec) => spec switch
    {
        EncodingSpec.Path p => p.Kind.ToString().ToLowerInvariant() + " path",
        EncodingSpec.Enum e => e.Name,
        _ => spec.ToString(),
    };

    private static bool IsJson(string text)
    {
        try { using var _ = JsonDocument.Parse(text); return true; }
        catch (JsonException) { return false; }
    }

    /// <summary>The suggestion source implied by an encoding: loaded assemblies, or files matching a glob; elements of a list suggest like their item.</summary>
    public static string? SuggestionFor(EncodingSpec spec) => spec switch
    {
        EncodingSpec.Path { Kind: PathKind.Assembly } => "assemblies",
        EncodingSpec.Path { Kind: PathKind.File, Glob: var g } => $"files:{g ?? "*"}",
        EncodingSpec.List l => SuggestionFor(l.Item),
        _ => null,
    };

    // ---- escaping ----

    private sealed record Scan(List<string> Parts, string Current, bool Escaping);

    /// <summary>Splits on unescaped <paramref name="separator"/>, keeping escapes in the pieces; at most <paramref name="limit"/> pieces (the last keeps the rest).</summary>
    private static IReadOnlyList<string> SplitRaw(string text, char separator, char? escape, int limit = int.MaxValue)
    {
        var end = text.Aggregate(new Scan([], "", false), (s, c) =>
            s.Escaping ? s with { Current = s.Current + c, Escaping = false }
            : c == escape ? s with { Current = s.Current + c, Escaping = true }
            : c == separator && s.Parts.Count + 1 < limit ? new Scan([.. s.Parts, s.Current], "", false)
            : s with { Current = s.Current + c });
        return end.Escaping ? throw new EncodingException($"'{text}' ends with a dangling escape character '{escape}'") : [.. end.Parts, end.Current];
    }

    private static string Unescape(string raw, char? escape) =>
        escape is null ? raw : raw.Aggregate(new Scan([], "", false), (s, c) =>
            s.Escaping ? s with { Current = s.Current + c, Escaping = false }
            : c == escape ? s with { Escaping = true }
            : s with { Current = s.Current + c }).Current;

    private static string Escape(string element, char? escape, params char[] special) =>
        escape is null
            ? special.Any(element.Contains) ? throw new EncodingException($"'{element}' contains a separator and this encoding defines no escape character") : element
            : element.Aggregate("", (acc, c) => acc + (c == escape || special.Contains(c) ? $"{escape}{c}" : c.ToString()));
}
