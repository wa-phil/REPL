using System.Text;
using System.Text.RegularExpressions;

namespace REPL.Core;

public enum Transport { Base64, Base64Url, Hex, Percent }

public enum Charset { Utf8, Utf16, Utf16Be, Ascii, Latin1 }

/// <summary>The bytes-to-text layer of the encoding language: transports (base64, base64url, hex, percent) and strict charsets.</summary>
public static class Transports
{
    private static readonly Regex Base64Shape = new(@"^[A-Za-z0-9+/]*={0,2}\z", RegexOptions.Compiled);
    private static readonly Regex Base64UrlShape = new(@"^[A-Za-z0-9_-]*\z", RegexOptions.Compiled);
    private static readonly Regex HexShape = new(@"^([0-9A-Fa-f]{2})*\z", RegexOptions.Compiled);
    private static readonly Regex PercentToken = new(@"%[0-9A-Fa-f]{2}|[^%]", RegexOptions.Compiled);

    public static string Name(Transport t) => t switch { Transport.Base64 => "base64", Transport.Base64Url => "base64url", Transport.Hex => "hex", _ => "percent" };

    public static string Name(Charset c) => c switch { Charset.Utf8 => "utf8", Charset.Utf16 => "utf16", Charset.Utf16Be => "utf16be", Charset.Ascii => "ascii", _ => "latin1" };

    /// <summary>A charset that throws on malformed or unmappable data instead of substituting replacement characters.</summary>
    public static Encoding Strict(Charset c) => c switch
    {
        Charset.Utf8 => new UTF8Encoding(false, true),
        Charset.Utf16 => new UnicodeEncoding(false, false, true),
        Charset.Utf16Be => new UnicodeEncoding(true, false, true),
        Charset.Ascii => Encoding.GetEncoding("us-ascii", EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback),
        _ => Encoding.GetEncoding("iso-8859-1", EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback),
    };

    public static string Encode(Transport kind, byte[] data) => kind switch
    {
        Transport.Base64 => Convert.ToBase64String(data),
        Transport.Base64Url => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_'),
        Transport.Hex => Convert.ToHexString(data).ToLowerInvariant(),
        _ => string.Concat(data.Select(b => b < 128 && (char.IsAsciiLetterOrDigit((char)b) || "-._~".Contains((char)b)) ? ((char)b).ToString() : $"%{b:X2}")),
    };

    /// <exception cref="EncodingException">The text is not well-formed in that transport (the error says how).</exception>
    public static byte[] Decode(Transport kind, string text) => kind switch
    {
        Transport.Base64 => Base64Shape.IsMatch(text) && text.Length % 4 == 0 ? Convert.FromBase64String(text)
            : throw Bad(kind, text, "use the standard alphabet A-Z a-z 0-9 + / with = padding to a multiple of 4"),
        Transport.Base64Url => Base64UrlShape.IsMatch(text) && text.Length % 4 != 1
            ? Convert.FromBase64String(text.Replace('-', '+').Replace('_', '/').PadRight(text.Length + (4 - text.Length % 4) % 4, '='))
            : throw Bad(kind, text, "use A-Z a-z 0-9 - _ with no padding"),
        Transport.Hex => HexShape.IsMatch(text) ? Convert.FromHexString(text) : throw Bad(kind, text, "use pairs of hex digits"),
        _ => DecodePercent(text),
    };

    private static byte[] DecodePercent(string text)
    {
        var tokens = PercentToken.Matches(text).Select(m => m.Value).ToArray();
        if (tokens.Sum(t => t.Length) != text.Length) throw Bad(Transport.Percent, text, "a '%' must be followed by two hex digits");
        return tokens.Select(t => t.Length == 3 ? Convert.ToByte(t[1..], 16) : t[0] < 128 ? (byte)t[0] : throw Bad(Transport.Percent, text, $"'{t}' is not ASCII; percent-encode it")).ToArray();
    }

    private static EncodingException Bad(Transport kind, string text, string how) =>
        new($"'{Shorten(text)}' is not valid {Name(kind)}: {how}");

    private static string Shorten(string text) => text.Length <= 24 ? text : text[..21] + "...";

    /// <exception cref="EncodingException">The bytes are not valid in the charset.</exception>
    public static string Text(Charset charset, byte[] data)
    {
        try { return Strict(charset).GetString(data); }
        catch (DecoderFallbackException) { throw new EncodingException($"the bytes are not valid {Name(charset)} text"); }
    }

    /// <exception cref="EncodingException">The text has characters the charset cannot represent.</exception>
    public static byte[] Bytes(Charset charset, string text)
    {
        try { return Strict(charset).GetBytes(text); }
        catch (EncoderFallbackException) { throw new EncodingException($"the text cannot be represented in {Name(charset)}"); }
    }
}
