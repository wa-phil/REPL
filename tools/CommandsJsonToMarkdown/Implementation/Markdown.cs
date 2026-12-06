using System.Text.RegularExpressions;

namespace CommandsJsonToMarkdown;

/// <summary>Markdown escaping that keeps tables intact: pipes, angle brackets, asterisks and backticks in descriptions must not change the structure.</summary>
public static class Markdown
{
    /// <summary>Text with code spans kept as code and everything else escaped; with <paramref name="inTable"/>, pipes are escaped everywhere.</summary>
    public static string Text(string text, bool inTable = false)
    {
        var parts = Regex.Replace(text, @"\s*\r?\n\s*", " ").Split('`');
        // Even indexes are outside code spans, odd ones inside. An odd segment that is last has no closing backtick: it is escaped so it cannot pair with a later one.
        return string.Concat(parts.Select((part, i) =>
            i % 2 == 0 ? Plain(part, inTable)
            : i < parts.Length - 1 ? "`" + Code(part, inTable) + "`"
            : "\\`" + Plain(part, inTable)));
    }

    private static string Plain(string text, bool inTable) =>
        Regex.Replace(text, @"[\\*_<>\[\]|]", m => m.Value switch
        {
            "<" => "&lt;",
            ">" => "&gt;",
            "|" => inTable ? "\\|" : "|",
            _ => "\\" + m.Value,
        });

    private static string Code(string text, bool inTable) => inTable ? text.Replace("|", "\\|") : text;

    /// <summary>A code span that survives backticks inside the text.</summary>
    public static string Span(string text, bool inTable = false)
    {
        var body = inTable ? text.Replace("|", "\\|") : text;
        var longest = Regex.Matches(body, "`+").Select(m => m.Length).DefaultIfEmpty(0).Max();
        var fence = new string('`', longest + 1);
        return longest == 0 ? $"{fence}{body}{fence}" : $"{fence} {body} {fence}";
    }

    /// <summary>A fenced block whose fence is longer than any backtick run inside.</summary>
    public static string Block(IEnumerable<string> lines, string language = "text")
    {
        var body = lines.ToArray();
        var longest = body.SelectMany(l => Regex.Matches(l, "`+").Select(m => m.Length)).DefaultIfEmpty(0).Max();
        var fence = new string('`', Math.Max(3, longest + 1));
        return string.Join("\n", body.Prepend(fence + language).Append(fence));
    }
}
