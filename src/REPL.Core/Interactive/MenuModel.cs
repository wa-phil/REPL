using System.Collections.Immutable;

namespace REPL.Core;

public enum MenuOutcome { Continue, Accepted, Cancelled, Action }

public sealed record MenuStep(MenuModel Model, MenuOutcome Outcome);

/// <summary>
/// A filterable single- or multi-select menu as an immutable state machine. Typing narrows the list, Backspace widens it,
/// Up/Down move (wrapping), Enter accepts, Esc cancels, and Space either toggles (multi) or raises an action (when enabled).
/// </summary>
public sealed record MenuModel(
    IReadOnlyList<string> Items, string Filter, int Selected, int Top, int Rows,
    bool Multi, bool HasAction, ImmutableHashSet<string> Checked)
{
    public static MenuModel Create(IEnumerable<string> items, int rows, bool multi = false, bool hasAction = false) =>
        new(items.ToArray(), "", 0, 0, Math.Max(1, rows), multi, hasAction, ImmutableHashSet<string>.Empty);

    public IReadOnlyList<string> Visible =>
        Items.Where(i => i.Contains(Filter, StringComparison.OrdinalIgnoreCase)).ToArray();

    public string? Current => Visible.Count == 0 ? null : Visible[Selected];

    /// <summary>Items chosen by Enter: the checked ones in item order for multi menus (else the highlighted one).</summary>
    public IReadOnlyList<string> Chosen =>
        Multi && Checked.Count > 0 ? Items.Where(Checked.Contains).ToArray()
        : Current is { } c ? [c] : [];

    public MenuStep Apply(ConsoleKeyInfo key) => key.Key switch
    {
        ConsoleKey.Enter => new(this, MenuOutcome.Accepted),
        ConsoleKey.Escape => new(this, MenuOutcome.Cancelled),
        ConsoleKey.UpArrow => new(Move(-1), MenuOutcome.Continue),
        ConsoleKey.DownArrow => new(Move(1), MenuOutcome.Continue),
        ConsoleKey.Home => new(MoveTo(0), MenuOutcome.Continue),
        ConsoleKey.End => new(MoveTo(Visible.Count - 1), MenuOutcome.Continue),
        ConsoleKey.PageUp => new(MoveTo(Math.Max(0, Selected - Rows)), MenuOutcome.Continue),
        ConsoleKey.PageDown => new(MoveTo(Math.Min(Visible.Count - 1, Selected + Rows)), MenuOutcome.Continue),
        ConsoleKey.Backspace => new(Filtered(Filter.Length == 0 ? "" : Filter[..^1]), MenuOutcome.Continue),
        _ when key.KeyChar == ' ' && Multi => new(Toggle(), MenuOutcome.Continue),
        _ when key.KeyChar == ' ' && HasAction => new(this, MenuOutcome.Action),
        _ when !char.IsControl(key.KeyChar) => new(Filtered(Filter + key.KeyChar), MenuOutcome.Continue),
        _ => new(this, MenuOutcome.Continue),
    };

    private MenuModel Filtered(string filter) => (this with { Filter = filter, Selected = 0, Top = 0 });

    private MenuModel Move(int delta) =>
        Visible.Count == 0 ? this : MoveTo((Selected + delta + Visible.Count) % Visible.Count);

    // Keeps the selection inside the window of Rows items.
    private MenuModel MoveTo(int index) =>
        Visible.Count == 0 ? this
        : this with { Selected = index, Top = Math.Clamp(Top, Math.Max(0, index - Rows + 1), index) };

    private MenuModel Toggle() =>
        Current is not { } c ? this
        : this with { Checked = Checked.Contains(c) ? Checked.Remove(c) : Checked.Add(c) };
}
