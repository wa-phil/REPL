namespace CommandsMD;

public sealed partial record CommandCatalog
{
    /// <summary>The whole catalog as a man page in markdown: name, synopsis, description, modes, options, exit status, examples. Deterministic.</summary>
    public partial string RenderMarkdown() => string.Join("\n\n", Sections()) + "\n";

    private static readonly System.Text.Json.JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>The catalog as commands.json, in exactly the shape and order the describer writes it (no trailing newline).</summary>
    public partial string ToJson() => System.Text.Json.JsonSerializer.Serialize(this, JsonOptions);

    private IEnumerable<string> Sections() =>
        new[] { $"# {Markdown.Text(Program)}(1)", Section("NAME", $"{Markdown.Span(Program)} — {Markdown.Text(Summary)}" + (string.IsNullOrWhiteSpace(Version) ? "" : $" (version {Markdown.Text(Version)})")),
                Section("SYNOPSIS", Markdown.Block(Modes.Select(m => m.Synopsis).Where(s => s.Length > 0).DefaultIfEmpty(Program))),
                Section("DESCRIPTION", Markdown.Text(Description)) }
            .Concat(Modes.Count == 0 ? [] : ["## MODES", .. Modes.Select(ModeSection)])
            .Concat(["## OPTIONS", AllOptions(), "## EXIT STATUS", ExitStatus()])
            .Concat(Examples.Count == 0 ? [] : ["## EXAMPLES", Markdown.Block(Examples)]);

    private static string Section(string title, string body) => $"## {title}\n\n{body}";

    private string ModeSection(ModeDoc mode)
    {
        var options = mode.Options.Select(s => Options.FirstOrDefault(o => o.Switches.Contains(s))).OfType<OptionDoc>().ToArray();
        var parts = new List<string> { $"### {Markdown.Span(mode.Name)}{(mode.IsDefault ? " (default)" : "")}", Markdown.Text(mode.Summary) };
        if (mode.Synopsis.Length > 0) parts.Add(Markdown.Block([mode.Synopsis]));
        parts.Add(options.Length == 0 ? "_No options._" : Table(["Switches", "Value", "Meaning"], options.Select(o => new[] { Switches(o), Value(o), Meaning(o, mode.Name) })));
        if (mode.Examples.Count > 0) parts.AddRange(["**Examples**", Markdown.Block(mode.Examples)]);
        return string.Join("\n\n", parts);
    }

    private string AllOptions() =>
        Options.Count == 0 ? "_This program takes no options._"
        : Table(["Switches", "Value", "Modes", "Meaning"], Options.Select(o => new[] { Switches(o), Value(o), o.Modes.Count == 0 ? "all" : string.Join(", ", o.Modes.Select(m => Markdown.Span(m, true))), Meaning(o, null) }));

    private string ExitStatus() =>
        ExitCodes.Count == 0 ? "_Not documented._" : Table(["Code", "Meaning"], ExitCodes.Select(e => new[] { Markdown.Span(e.Code.ToString(), true), Markdown.Text(e.Meaning, true) }));

    private static string Switches(OptionDoc o) => string.Join(", ", o.Switches.Select(s => Markdown.Span(s, true)));

    private static string Value(OptionDoc o) =>
        o.TakesValue == "none" || o.ValueName is null ? "" : Markdown.Span(o.TakesValue == "optional" ? $"[<{o.ValueName}>]" : $"<{o.ValueName}>", true);

    private static string Meaning(OptionDoc o, string? mode) =>
        Markdown.Text(o.Description, true)
        + (o.Encoding is null ? "" : $" Value: {Markdown.Span(o.Encoding, true)}.")
        + (mode is null ? (o.RepeatableIn.Count > 0 ? $" Repeatable in {string.Join(", ", o.RepeatableIn.Select(m => Markdown.Span(m, true)))}." : "")
            : o.RepeatableIn.Contains(mode) ? " Repeatable." : "");

    private static string Table(IReadOnlyList<string> header, IEnumerable<string[]> rows) =>
        string.Join("\n", new[] { "| " + string.Join(" | ", header) + " |", "|" + string.Concat(header.Select(_ => " --- |")) }
            .Concat(rows.Select(r => "| " + string.Join(" | ", r.Select(c => c.Length == 0 ? " " : c)) + " |")));
}
