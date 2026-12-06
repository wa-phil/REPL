using REPL.Core;

namespace REPL.Tests;

public sealed class MenuTests
{
    private static readonly string[] Fruit = ["apple", "apricot", "banana", "blueberry", "cherry"];

    private static MenuModel Press(MenuModel m, params object[] keys) =>
        Keys.Script(keys).Aggregate(m, (acc, k) => acc.Apply(k).Model);

    [Fact]
    public void Typing_NarrowsAndBackspace_Widens()
    {
        var m = Press(MenuModel.Create(Fruit, 5), "ap");
        Assert.Equal(new[] { "apple", "apricot" }, m.Visible);

        m = Press(m, Keys.Back);
        Assert.Equal(new[] { "apple", "apricot", "banana", "blueberry" }.Where(i => i.Contains('a')), m.Visible);

        Assert.Equal(Fruit, Press(m, Keys.Back).Visible);
    }

    [Fact]
    public void Filter_IsCaseInsensitive_AndResetsSelection()
    {
        var m = Press(MenuModel.Create(Fruit, 5), Keys.Down, Keys.Down, "BA");

        Assert.Equal(new[] { "banana" }, m.Visible);
        Assert.Equal(0, m.Selected);
    }

    [Fact]
    public void UpDown_Wrap()
    {
        var m = MenuModel.Create(Fruit, 5);

        Assert.Equal("cherry", Press(m, Keys.Up).Current);
        Assert.Equal("apple", Press(m, Keys.Up, Keys.Down).Current);
    }

    [Fact]
    public void Window_FollowsTheSelection_AndShowsMoreMarkers()
    {
        var m = Press(MenuModel.Create(Fruit, 2), Keys.Down, Keys.Down, Keys.Down);

        Assert.Equal("blueberry", m.Current);
        Assert.Equal(2, m.Top);
        var lines = MenuRenderer.Lines(m, 40);
        Assert.Equal("↑ 2 more", lines[1]);
        Assert.Equal("↓ 1 more", lines[^1]);
        Assert.Equal(MenuRenderer.Height(m), lines.Count);
    }

    [Fact]
    public void WrappingToTheEnd_ScrollsTheWindow()
    {
        var m = Press(MenuModel.Create(Fruit, 2), Keys.Up);

        Assert.Equal("cherry", m.Current);
        Assert.Equal(3, m.Top);
    }

    [Fact]
    public void Header_ShowsAvailableAndFilteredCounts()
    {
        Assert.StartsWith("filter:    5 available", MenuRenderer.Lines(MenuModel.Create(Fruit, 5), 60)[0]);
        Assert.Equal("filter: ap   2 available (3 filtered)", MenuRenderer.Lines(Press(MenuModel.Create(Fruit, 5), "ap"), 60)[0]);
    }

    [Fact]
    public void SelectedRow_IsInverted_AndLongRowsAreTruncatedWithEllipsis()
    {
        var m = MenuModel.Create(["a very long menu entry indeed", "short"], 3);
        var lines = MenuRenderer.Lines(m, 16);

        Assert.Equal("\u001b[7m> a very long...\u001b[27m", lines[2]);
        Assert.Equal("  short", lines[3]);
        Assert.All(lines, l => Assert.True(l.Replace("\u001b[7m", "").Replace("\u001b[27m", "").Length <= 16));
    }

    [Fact]
    public void Enter_Accepts_Escape_Cancels()
    {
        Assert.Equal(MenuOutcome.Accepted, MenuModel.Create(Fruit, 3).Apply(Keys.Enter).Outcome);
        Assert.Equal(MenuOutcome.Cancelled, MenuModel.Create(Fruit, 3).Apply(Keys.Esc).Outcome);
    }

    [Fact]
    public void Space_RaisesActionWhenEnabled_AndIsFilterTextOtherwise()
    {
        Assert.Equal(MenuOutcome.Action, MenuModel.Create(Fruit, 3, hasAction: true).Apply(Keys.Space).Outcome);
        Assert.Equal(" ", Press(MenuModel.Create(["a b", "ab"], 3), Keys.Space).Filter);
    }

    [Fact]
    public void MultiSelect_TogglesWithSpace_AndAcceptsCheckedInItemOrder()
    {
        var m = Press(MenuModel.Create(Fruit, 5, multi: true), Keys.Down, Keys.Down, Keys.Space, Keys.Up, Keys.Up, Keys.Space);

        Assert.Equal(new[] { "apple", "banana" }, m.Chosen);
        Assert.Contains("[x] apple", MenuRenderer.Lines(m, 40)[2]);
    }

    [Fact]
    public void View_RunsToAcceptance_AndClearsItsBlock()
    {
        var term = new ScriptedTerminal(Keys.Script("ch", Keys.Enter));

        var result = MenuView.Run(term, Fruit);

        Assert.Equal(MenuOutcome.Accepted, result.Outcome);
        Assert.Equal(new[] { "cherry" }, result.Chosen);
        Assert.EndsWith("\u001b[15A\r\u001b[J", term.Output.ToString());
        Assert.DoesNotContain("\u001b[H", term.Output.ToString());
    }

    [Fact]
    public void View_Escape_ReturnsNothing() =>
        Assert.Empty(MenuView.Run(new ScriptedTerminal(Keys.Script(Keys.Esc)), Fruit).Chosen);

    [Fact]
    public void View_ActionCallback_SeesTheHighlightedItem_WithoutClosing()
    {
        var seen = new List<string>();
        var term = new ScriptedTerminal(Keys.Script(Keys.Down, Keys.Space, Keys.Enter));

        var result = MenuView.Run(term, Fruit, onAction: seen.Add);

        Assert.Equal(new[] { "apricot" }, seen);
        Assert.Equal(new[] { "apricot" }, result.Chosen);
    }

    [Fact]
    public void View_RedrawsMoveUpRelatively()
    {
        var term = new ScriptedTerminal(Keys.Script(Keys.Down, Keys.Enter));

        MenuView.Run(term, Fruit);

        Assert.Contains("\u001b[15A", term.Output.ToString());
    }
}
