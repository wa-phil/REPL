namespace REPL.Core;

/// <summary>Pure rendering of a <see cref="MenuModel"/>: always <c>Rows + 3</c> lines (header, up marker, rows, down marker).</summary>
public static class MenuRenderer
{
    private const string Invert = "\u001b[7m";
    private const string Reset = "\u001b[27m";

    public static int Height(MenuModel model) => model.Rows + 3;

    public static IReadOnlyList<string> Lines(MenuModel model, int width)
    {
        var visible = model.Visible;
        var rows = visible.Skip(model.Top).Take(model.Rows).Select((item, i) => Row(model, item, model.Top + i == model.Selected, width));
        var padding = Enumerable.Repeat("", Math.Max(0, model.Rows - Math.Min(model.Rows, Math.Max(0, visible.Count - model.Top))));
        var below = Math.Max(0, visible.Count - model.Top - model.Rows);
        return new[] { Fit(Header(model, visible.Count), width), model.Top > 0 ? $"↑ {model.Top} more" : "" }
            .Concat(rows).Concat(padding)
            .Append(below > 0 ? $"↓ {below} more" : "").ToArray();
    }

    // "# available" always; "(# filtered)" counts the items the typed filter hides.
    private static string Header(MenuModel model, int available) =>
        $"filter: {model.Filter}   {available} available" + (model.Filter.Length > 0 ? $" ({model.Items.Count - available} filtered)" : "");

    private static string Row(MenuModel model, string item, bool selected, int width)
    {
        var mark = model.Multi ? (model.Checked.Contains(item) ? "[x] " : "[ ] ") : "";
        var text = Fit($"{(selected ? "> " : "  ")}{mark}{item}", width);
        return selected ? $"{Invert}{text}{Reset}" : text;
    }

    /// <summary>Truncates to <paramref name="width"/> with an ellipsis ("..." as in the README).</summary>
    public static string Fit(string text, int width) =>
        text.Length <= width ? text : text[..Math.Max(0, width - 3)] + "...";

    /// <summary>Draws the block, first moving up over the previously drawn one; relative moves only.</summary>
    public static string Frame(IReadOnlyList<string> lines, int previousHeight) =>
        (previousHeight > 0 ? $"\u001b[{previousHeight}A" : "") + "\r" +
        string.Concat(lines.Select(l => $"\u001b[2K{l}\n"));

    public static string Clear(int height) => height > 0 ? $"\u001b[{height}A\r\u001b[J" : "";
}
