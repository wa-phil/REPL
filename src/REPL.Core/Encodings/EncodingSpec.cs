using System.Text.RegularExpressions;

namespace REPL.Core;

public enum PathKind { File, Dir, Assembly, Any }

/// <summary>A malformed encoding spec or an encoded string that does not follow its spec.</summary>
public sealed class EncodingException(string message) : Exception(message);

/// <summary>
/// A way a string encodes data. <see cref="object.ToString"/> is the canonical spec text (defaults omitted, one spelling per meaning), so equal
/// encodings compare equal however they were written.
/// </summary>
public abstract record EncodingSpec
{
    public sealed record Text : EncodingSpec { public override string ToString() => "text"; }
    public sealed record Code : EncodingSpec { public override string ToString() => "code"; }
    public sealed record Int : EncodingSpec { public override string ToString() => "int"; }
    public sealed record Bool : EncodingSpec { public override string ToString() => "bool"; }
    public sealed record Json : EncodingSpec { public override string ToString() => "json"; }
    public sealed record Enum(string Name) : EncodingSpec { public override string ToString() => $"enum({Name})"; }

    /// <summary>Opaque bytes: only meaningful as the payload of a transport (`base64` is `base64(bytes)`).</summary>
    public sealed record Bytes : EncodingSpec { public override string ToString() => "bytes"; }

    /// <summary>Bytes written as text (base64, base64url, hex, percent). <see cref="Inner"/> describes the decoded payload text, read with <see cref="Charset"/>.</summary>
    public sealed record Transported(Transport Kind, EncodingSpec Inner, Charset Charset = Charset.Utf8) : EncodingSpec
    {
        public override string ToString() =>
            Inner is Bytes && Charset == Charset.Utf8 ? Transports.Name(Kind) : $"{Transports.Name(Kind)}({Inner}{(Charset == Charset.Utf8 ? "" : $",charset={Transports.Name(Charset)}")})";
    }

    public sealed record Path(PathKind Kind, string? Glob = null) : EncodingSpec
    {
        public override string ToString() => $"path({Kind.ToString().ToLowerInvariant()}{(Glob is null ? "" : "," + Glob)})";
    }

    public sealed record List(EncodingSpec Item, char Separator = ';', char? Escape = '\\') : EncodingSpec
    {
        public override string ToString() => $"list({Item}{Part("sep", Separator, ';')}{Part("esc", Escape, DefaultEscape(Item))})";
    }

    public sealed record Map(EncodingSpec Key, EncodingSpec Value, char Separator = ';', char Pair = '=', char? Escape = '\\') : EncodingSpec
    {
        public override string ToString() =>
            $"map({Key},{Value}{Part("sep", Separator, ';')}{Part("pair", Pair, '=')}{Part("esc", Escape, DefaultEscape(Key, Value))})";
    }

    /// <summary>Paths carry no escape by default: a backslash escape would eat the separators of a Windows path.</summary>
    public static char? DefaultEscape(params EncodingSpec[] parts) => parts.All(p => p is Path) ? null : '\\';

    private static string Part(string name, char? value, char? @default) =>
        value == @default ? "" : $",{name}={(value is null ? "none" : $"'{value}'")}";

    /// <summary>Parses a spec; the canonical text of the result is <c>ToString()</c>.</summary>
    /// <exception cref="EncodingException">The text is not a valid spec.</exception>
    public static EncodingSpec Parse(string text)
    {
        var m = Shape.Match(text.Trim());
        if (!m.Success) throw new EncodingException($"'{text}' is not an encoding spec");
        var args = m.Groups[2].Success ? SplitTopLevel(m.Groups[2].Value) : [];
        var positional = args.Where(a => !Named.IsMatch(a)).Select(a => a.Trim()).ToArray();
        var named = args.Where(a => Named.IsMatch(a)).Select(a => Named.Match(a)).ToDictionary(x => x.Groups[1].Value, x => x.Groups[2].Value.Trim());
        return m.Groups[1].Value switch
        {
            "text" => NoArgs(args, new Text()), "code" => NoArgs(args, new Code()), "int" => NoArgs(args, new Int()),
            "bool" => NoArgs(args, new Bool()), "json" => NoArgs(args, new Json()),
            "enum" => positional.Length == 1 && positional[0].Length > 0 && named.Count == 0 ? new Enum(positional[0]) : throw new EncodingException("enum needs one type name: enum(Name)"),
            "path" => ParsePath(positional, named),
            "list" => ParseList(positional, named),
            "map" => ParseMap(positional, named),
            "base64" => ParseTransport(Transport.Base64, positional, named),
            "base64url" => ParseTransport(Transport.Base64Url, positional, named),
            "hex" => ParseTransport(Transport.Hex, positional, named),
            "percent" => ParseTransport(Transport.Percent, positional, named),
            "bytes" => throw new EncodingException("bytes is only valid inside a transport, e.g. base64(bytes) or just base64"),
            var other => throw new EncodingException($"unknown encoding '{other}'; use text, code, int, bool, json, enum, path, list or map"),
        };
    }

    public static bool TryParse(string text, out EncodingSpec? spec, out string error)
    {
        try { spec = Parse(text); error = ""; return true; }
        catch (EncodingException ex) { spec = null; error = ex.Message; return false; }
    }

    private static readonly Regex Shape = new(@"^([a-z][a-z0-9]*)(?:\((.*)\))?$", RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex Named = new(@"^\s*(sep|pair|esc|charset)\s*=\s*(.+?)\s*$", RegexOptions.Singleline | RegexOptions.Compiled);

    private static EncodingSpec NoArgs(IReadOnlyList<string> args, EncodingSpec spec) =>
        args.Count == 0 ? spec : throw new EncodingException($"{spec} takes no arguments");

    private static EncodingSpec ParseTransport(Transport kind, string[] positional, Dictionary<string, string> named)
    {
        var name = Transports.Name(kind);
        if (positional.Length > 1 || named.Keys.Any(k => k != "charset")) throw new EncodingException($"{name} takes an optional payload spec and charset: {name}(inner[,charset=utf8])");
        var inner = positional.Length == 0 || positional[0] == "bytes" ? new Bytes() : Parse(positional[0]);
        var charset = !named.TryGetValue("charset", out var raw) ? Charset.Utf8
            : System.Enum.GetValues<Charset>().Cast<Charset?>().FirstOrDefault(c => Transports.Name(c!.Value) == raw) ?? throw new EncodingException($"charset '{raw}' must be utf8, utf16, utf16be, ascii or latin1");
        return inner is Bytes && charset != Charset.Utf8 ? throw new EncodingException("a charset applies only to a text payload; give the payload a spec, e.g. base64(text,charset=utf16)")
            : new Transported(kind, inner, charset);
    }

    private static EncodingSpec ParsePath(string[] positional, Dictionary<string, string> named)
    {
        if (named.Count > 0 || positional.Length is < 1 or > 2) throw new EncodingException("path needs a kind and an optional glob: path(file|dir|assembly|any[,glob])");
        return Enum_.TryParse<PathKind>(positional[0], true, out var kind) && Enum_.IsDefined(kind)
            ? new Path(kind, positional.Length == 2 ? positional[1] : null)
            : throw new EncodingException($"path kind '{positional[0]}' must be file, dir, assembly or any");
    }

    private static EncodingSpec ParseList(string[] positional, Dictionary<string, string> named)
    {
        if (positional.Length != 1 || named.ContainsKey("pair") || named.ContainsKey("charset")) throw new EncodingException("list needs one item spec: list(item[,sep=';'][,esc='\\\\'])");
        var item = Parse(positional[0]);
        return new List(item, CharArg(named, "sep", ';'), EscapeArg(named, DefaultEscape(item)));
    }

    private static EncodingSpec ParseMap(string[] positional, Dictionary<string, string> named)
    {
        if (positional.Length != 2 || named.ContainsKey("charset")) throw new EncodingException("map needs a key spec and a value spec: map(key,value[,sep=..][,pair=..][,esc=..])");
        var (key, value) = (Parse(positional[0]), Parse(positional[1]));
        return new Map(key, value, CharArg(named, "sep", ';'), CharArg(named, "pair", '='), EscapeArg(named, DefaultEscape(key, value)));
    }

    private static char CharArg(Dictionary<string, string> named, string name, char @default) =>
        !named.TryGetValue(name, out var raw) ? @default : Single(raw, name) ?? throw new EncodingException($"{name} must be one character");

    private static char? EscapeArg(Dictionary<string, string> named, char? @default) =>
        !named.TryGetValue("esc", out var raw) ? @default : raw == "none" ? null : Single(raw, "esc") ?? throw new EncodingException("esc must be one character or none");

    // A single character, bare (`;`) or quoted (`';'`); characters that break the syntax (comma, parenthesis, quote) must be quoted.
    private static char? Single(string raw, string name) =>
        raw.Length == 3 && raw[0] == '\'' && raw[2] == '\'' && raw[1] != '\'' ? raw[1]
        : raw.Length == 1 && !",()'".Contains(raw[0]) ? raw[0]
        : null;

    private sealed record Scan(List<string> Parts, string Current, int Depth, bool Quoted);

    private static List<string> SplitTopLevel(string text)
    {
        var end = text.Aggregate(new Scan([], "", 0, false), (s, c) => c switch
        {
            '\'' => s with { Current = s.Current + c, Quoted = !s.Quoted },
            '(' when !s.Quoted => s with { Current = s.Current + c, Depth = s.Depth + 1 },
            ')' when !s.Quoted => s with { Current = s.Current + c, Depth = s.Depth - 1 },
            ',' when !s.Quoted && s.Depth == 0 => new Scan([.. s.Parts, s.Current], "", 0, false),
            _ => s with { Current = s.Current + c },
        });
        return end.Depth != 0 || end.Quoted ? throw new EncodingException("unbalanced parentheses or quotes in encoding spec") : [.. end.Parts, end.Current];
    }

    // `Enum` is shadowed by the nested record, so the framework type is aliased here.
    private static class Enum_
    {
        public static bool TryParse<T>(string text, bool ignoreCase, out T value) where T : struct, System.Enum => System.Enum.TryParse(text, ignoreCase, out value);
        public static bool IsDefined<T>(T value) where T : struct, System.Enum => System.Enum.IsDefined(value);
    }
}
