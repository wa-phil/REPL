namespace REPL.Core;

/// <summary>How the session talks to the user: a rich terminal, or plain lines when input is piped.</summary>
public interface IPrompter
{
    /// <summary>Reads a command line with editing, history and completion; null at end of input.</summary>
    string? Command(string prompt, IReadOnlyList<string> history, Completer? completer);

    /// <summary>Reads a plain line (form fields); null cancels.</summary>
    string? Line(string prompt);

    /// <summary>Chooses one or more of <paramref name="items"/>; null cancels.</summary>
    IReadOnlyList<string>? Choose(string title, IReadOnlyList<string> items, bool multi);

    void Print(string line);

    /// <summary>Columns available for tables; plain (piped) output assumes a roomy 100.</summary>
    int Width => 100;
}

public sealed class TerminalPrompter(ITerminal terminal) : IPrompter
{
    public int Width => terminal.Width;

    public string? Command(string prompt, IReadOnlyList<string> history, Completer? completer) =>
        LineReader.Read(terminal, prompt, history, completer);

    public string? Line(string prompt) => LineReader.Read(terminal, prompt, [], null);

    public IReadOnlyList<string>? Choose(string title, IReadOnlyList<string> items, bool multi)
    {
        Print(title);
        var result = MenuView.Run(terminal, items, multi);
        return result.Outcome == MenuOutcome.Accepted && result.Chosen.Count > 0 ? result.Chosen : null;
    }

    public void Print(string line) => terminal.Write(line + "\n");
}

/// <summary>Line-oriented fallback for redirected input: choices are numbered and answered by number or name.</summary>
public sealed class PlainPrompter(TextReader input, TextWriter output) : IPrompter
{
    public string? Command(string prompt, IReadOnlyList<string> history, Completer? completer) => Line(prompt);

    public string? Line(string prompt)
    {
        output.Write(prompt);
        output.Flush();
        return input.ReadLine();
    }

    public IReadOnlyList<string>? Choose(string title, IReadOnlyList<string> items, bool multi)
    {
        Print(title);
        items.Select((item, i) => $"  {i + 1}) {item}").ToList().ForEach(Print);
        var answer = Line(multi ? "choose (comma separated): " : "choose: ");
        var picked = (answer ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(a => int.TryParse(a, out var n) && n >= 1 && n <= items.Count ? items[n - 1] : items.FirstOrDefault(i => i.Equals(a, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
        return picked.Length == 0 || picked.Any(p => p is null) ? null : picked.Take(multi ? picked.Length : 1).Select(p => p!).ToArray();
    }

    public void Print(string line)
    {
        output.WriteLine(line);
        output.Flush();
    }
}
