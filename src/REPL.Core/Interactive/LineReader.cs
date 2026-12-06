namespace REPL.Core;

/// <summary>Reads one edited line from a terminal; null means end of input.</summary>
public static class LineReader
{
    private sealed record State(LineEditor Editor, EditOutcome Outcome);

    /// <param name="escapeCancels">Esc abandons the line (null), as in a form field; the main command prompt ignores Esc so it cannot end a session.</param>
    public static string? Read(ITerminal terminal, string prompt, IReadOnlyList<string> history, Completer? completer, bool escapeCancels = false)
    {
        terminal.Write(LineEditor.Empty.Render(prompt));
        var end = Loop.Until(new State(LineEditor.Empty, EditOutcome.Continue), s =>
        {
            var step = s.Editor.Apply(terminal.ReadKey(), history, completer);
            terminal.Write(step.Outcome == EditOutcome.Cancelled ? "^C\n" + step.Editor.Render(prompt) : step.Editor.Render(prompt));
            return new State(step.Editor, step.Outcome == EditOutcome.Escaped && !escapeCancels ? EditOutcome.Continue : step.Outcome);
        }, s => s.Outcome is EditOutcome.Submitted or EditOutcome.EndOfInput or EditOutcome.Escaped);
        terminal.Write("\n");
        return end.Outcome is EditOutcome.EndOfInput or EditOutcome.Escaped ? null : end.Editor.Buffer;
    }
}
