namespace REPL.Core;

public enum EditOutcome { Continue, Submitted, Cancelled, EndOfInput, Escaped }

public sealed record EditStep(LineEditor Editor, EditOutcome Outcome);

/// <summary>A tab-completion in progress: successive Tab presses cycle <see cref="Index"/> through <see cref="Candidates"/>.</summary>
public sealed record PendingCompletion(int WordStart, IReadOnlyList<string> Candidates, int Index);

/// <summary>
/// A single-line editor as an immutable state machine: insertion, deletion, cursor movement, Up/Down history,
/// and Tab completion (common prefix first, then cycling).
/// </summary>
public sealed record LineEditor(string Buffer, int Cursor, int? HistoryIndex, string Draft, PendingCompletion? Pending)
{
    public static readonly LineEditor Empty = new("", 0, null, "", null);

    public EditStep Apply(ConsoleKeyInfo key, IReadOnlyList<string> history, Completer? completer)
    {
        var ctrl = key.Modifiers.HasFlag(ConsoleModifiers.Control);
        var next = key.Key switch
        {
            ConsoleKey.Enter => new EditStep(this, EditOutcome.Submitted),
            ConsoleKey.Escape => new EditStep(this, EditOutcome.Escaped),
            ConsoleKey.C when ctrl => new EditStep(Empty, EditOutcome.Cancelled),
            ConsoleKey.D when ctrl => Buffer.Length == 0 ? new EditStep(this, EditOutcome.EndOfInput) : Plain(Delete()),
            ConsoleKey.Backspace => Plain(Cursor == 0 ? this : Set(Buffer.Remove(Cursor - 1, 1), Cursor - 1)),
            ConsoleKey.Delete => Plain(Delete()),
            ConsoleKey.LeftArrow => Plain(this with { Cursor = Math.Max(0, Cursor - 1) }),
            ConsoleKey.RightArrow => Plain(this with { Cursor = Math.Min(Buffer.Length, Cursor + 1) }),
            ConsoleKey.Home or ConsoleKey.A when key.Key == ConsoleKey.Home || ctrl => Plain(this with { Cursor = 0 }),
            ConsoleKey.End or ConsoleKey.E when key.Key == ConsoleKey.End || ctrl => Plain(this with { Cursor = Buffer.Length }),
            ConsoleKey.U when ctrl => Plain(Set(Buffer[Cursor..], 0)),
            ConsoleKey.K when ctrl => Plain(Set(Buffer[..Cursor], Cursor)),
            ConsoleKey.W when ctrl => Plain(DeleteWord()),
            ConsoleKey.UpArrow => Plain(Older(history)),
            ConsoleKey.DownArrow => Plain(Newer(history)),
            ConsoleKey.Tab => Plain(Complete(completer)),
            _ when !char.IsControl(key.KeyChar) => Plain(Set(Buffer.Insert(Cursor, key.KeyChar.ToString()), Cursor + 1)),
            _ => Plain(this),
        };
        return key.Key == ConsoleKey.Tab ? next : next with { Editor = next.Editor with { Pending = null } };
    }

    private static EditStep Plain(LineEditor editor) => new(editor, EditOutcome.Continue);

    private LineEditor Set(string buffer, int cursor) => this with { Buffer = buffer, Cursor = cursor, HistoryIndex = null };

    private LineEditor Delete() => Cursor >= Buffer.Length ? this : Set(Buffer.Remove(Cursor, 1), Cursor);

    private LineEditor DeleteWord()
    {
        var start = Buffer[..Cursor].TrimEnd().LastIndexOf(' ') + 1;
        return Set(Buffer.Remove(start, Cursor - start), start);
    }

    private LineEditor Recall(int index, IReadOnlyList<string> history) =>
        this with { Buffer = history[index], Cursor = history[index].Length, HistoryIndex = index };

    private LineEditor Older(IReadOnlyList<string> history) =>
        history.Count == 0 ? this
        : HistoryIndex is null ? Recall(history.Count - 1, history) with { Draft = Buffer }
        : Recall(Math.Max(0, HistoryIndex.Value - 1), history);

    private LineEditor Newer(IReadOnlyList<string> history) =>
        HistoryIndex is null ? this
        : HistoryIndex.Value + 1 < history.Count ? Recall(HistoryIndex.Value + 1, history)
        : this with { Buffer = Draft, Cursor = Draft.Length, HistoryIndex = null };

    private LineEditor Complete(Completer? completer)
    {
        if (completer is null) return this;
        if (Pending is { } p) return Cycle(p with { Index = (p.Index + 1) % p.Candidates.Count });
        var set = completer.Complete(Buffer[..Cursor]);
        var word = Buffer[set.WordStart..Cursor];
        return set.Candidates.Count switch
        {
            0 => this,
            1 => Replace(set.WordStart, set.Candidates[0] + " ", null),
            _ when Completer.CommonPrefix(set.Candidates).Length > word.Length =>
                Replace(set.WordStart, Completer.CommonPrefix(set.Candidates), null),
            _ => Cycle(new PendingCompletion(set.WordStart, set.Candidates, 0)),
        };
    }

    private LineEditor Cycle(PendingCompletion pending) =>
        Replace(pending.WordStart, pending.Candidates[pending.Index], pending);

    private LineEditor Replace(int wordStart, string text, PendingCompletion? pending) =>
        this with { Buffer = Buffer[..wordStart] + text + Buffer[Cursor..], Cursor = wordStart + text.Length, Pending = pending, HistoryIndex = null };

    /// <summary>Redraws the prompt line in place: carriage return, clear, text, then relative cursor movement.</summary>
    public string Render(string prompt) =>
        $"\r\u001b[2K{prompt}{Buffer}" + (Buffer.Length - Cursor > 0 ? $"\u001b[{Buffer.Length - Cursor}D" : "");
}
