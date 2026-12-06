namespace REPL.Core;

/// <summary>Aligned columns that fit the terminal: every column but the last is padded to its widest cell, and the last wraps with a hanging indent.</summary>
public static class TextTable
{
    private const int Gap = 2;
    private const int MinLast = 24;

    public static IReadOnlyList<string> Format(IReadOnlyList<string[]> rows, int width, string indent = "")
    {
        if (rows.Count == 0) return [];
        var fixedColumns = rows.Max(r => r.Length) - 1;
        var widths = Enumerable.Range(0, fixedColumns).Select(c => rows.Max(r => c < r.Length ? r[c].Length : 0)).ToArray();
        var lead = indent.Length + widths.Sum(w => w + Gap);
        var wrapAt = Math.Max(MinLast, width - lead);
        // Too narrow for columns: give each row its first cell, then every other cell on its own indented, wrapped lines.
        if (lead + MinLast > width) return rows.SelectMany(r => Stack(r, indent, width)).ToArray();
        return rows.SelectMany(r => Row(r, widths, indent, lead, wrapAt)).ToArray();
    }

    private static IEnumerable<string> Stack(string[] cells, string indent, int width) =>
        cells.Skip(1).SelectMany(c => Wrap(c, Math.Max(8, width - indent.Length - 4)).Select(l => indent + "    " + l)).Prepend(indent + cells[0]);

    private static IEnumerable<string> Row(string[] cells, int[] widths, string indent, int lead, int wrapAt)
    {
        var head = indent + string.Concat(widths.Select((w, c) => (c < cells.Length ? cells[c] : "").PadRight(w + Gap)));
        var last = cells.Length > widths.Length ? cells[^1] : "";
        var wrapped = Wrap(last, wrapAt).ToArray();
        return wrapped.Select((l, i) => (i == 0 ? head : new string(' ', lead)) + l).DefaultIfEmpty(head.TrimEnd());
    }

    /// <summary>Greedy word wrap; a word longer than the width is kept whole on its own line.</summary>
    public static IEnumerable<string> Wrap(string text, int width) =>
        text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Aggregate(new List<string>(), (lines, word) =>
        {
            if (lines.Count > 0 && lines[^1].Length + 1 + word.Length <= width) lines[^1] += " " + word;
            else lines.Add(word);
            return lines;
        });
}
