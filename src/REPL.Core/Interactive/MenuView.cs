namespace REPL.Core;

public sealed record MenuResult(MenuOutcome Outcome, IReadOnlyList<string> Chosen);

/// <summary>Runs a menu on a terminal; returns the accepted items, or a cancelled result.</summary>
public static class MenuView
{
    private sealed record State(MenuModel Model, MenuOutcome Outcome);

    /// <param name="onAction">Invoked with the highlighted item when Space is pressed (single-select menus only).</param>
    /// <param name="freeText">When no item matches the typed filter, Enter accepts the typed text itself as the choice.</param>
    public static MenuResult Run(ITerminal terminal, IEnumerable<string> items, bool multi = false, Action<string>? onAction = null, bool freeText = false)
    {
        var rows = Math.Clamp(terminal.Height - 6, 1, 12);
        var model = MenuModel.Create(items, rows, multi, onAction is not null);
        var height = MenuRenderer.Height(model);
        Draw(terminal, model, 0);
        var end = Loop.Until(new State(model, MenuOutcome.Continue), s => Step(terminal, s, height, onAction), s => s.Outcome is MenuOutcome.Accepted or MenuOutcome.Cancelled);
        terminal.Write(MenuRenderer.Clear(height));
        var chosen = end.Model.Chosen.Count == 0 && freeText && end.Model.Filter.Length > 0 ? [end.Model.Filter] : end.Model.Chosen;
        return new MenuResult(end.Outcome, end.Outcome == MenuOutcome.Accepted ? chosen : []);
    }

    private static State Step(ITerminal terminal, State state, int height, Action<string>? onAction)
    {
        var step = state.Model.Apply(terminal.ReadKey());
        if (step.Outcome == MenuOutcome.Action && step.Model.Current is { } item) onAction?.Invoke(item);
        Draw(terminal, step.Model, height);
        return new State(step.Model, step.Outcome == MenuOutcome.Action ? MenuOutcome.Continue : step.Outcome);
    }

    private static void Draw(ITerminal terminal, MenuModel model, int previousHeight) =>
        terminal.Write(MenuRenderer.Frame(MenuRenderer.Lines(model, terminal.Width), previousHeight));
}
