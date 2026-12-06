using REPL.Core;

namespace REPL.Tests;

public sealed class TextTableTests
{
    private static readonly string[][] Rows =
    [
        ["commands", "REPL0001,REPL0002", "Verb and field types must be nodes, built-ins or library types; aliases must be unambiguous."],
        ["state", "REPL0200,REPL0201,REPL0202,REPL0203,REPL0204", "State is singleton or flow context."],
    ];

    [Theory]
    [InlineData(60)]
    [InlineData(80)]
    [InlineData(120)]
    [InlineData(200)]
    public void EveryLine_FitsTheWidth_AndNothingIsLost(int width)
    {
        var lines = TextTable.Format(Rows, width);

        Assert.All(lines, l => Assert.True(l.Length <= width, $"{l.Length} > {width}: {l}"));
        var text = string.Join(" ", lines).Replace("  ", " ");
        Assert.Contains("REPL0204", text);
        Assert.Contains("aliases must be unambiguous.", string.Join(" ", lines.Select(l => l.Trim())));
    }

    [Fact]
    public void Columns_AlignAcrossRows_AndTheLastWrapsWithAHangingIndent()
    {
        var lines = TextTable.Format(Rows, 100);

        Assert.Equal(lines[0].IndexOf("Verb"), lines.Single(l => l.StartsWith("state")).IndexOf("State is"));
        var wrapped = lines.Skip(1).First(l => !l.StartsWith("state") && l.Trim().Length > 0);
        Assert.Equal(lines[0].IndexOf("Verb"), wrapped.Length - wrapped.TrimStart().Length);
    }

    [Fact]
    public void WhenThereIsNoRoomBesideTheFixedColumns_TheLastColumnStacksBelow()
    {
        var lines = TextTable.Format(Rows, 50);

        Assert.StartsWith("commands", lines[0]);
        Assert.StartsWith("    ", lines[1]);
        Assert.All(lines, l => Assert.True(l.Length <= 50, l));
    }

    [Fact]
    public void ShortRows_AndEmptyInput_AreFine()
    {
        Assert.Empty(TextTable.Format([], 80));
        Assert.Equal(new[] { "a  b" }, TextTable.Format([["a", "b"]], 80));
        Assert.Equal(new[] { "solo" }, TextTable.Format([["solo"]], 80));
    }

    [Fact]
    public void RulesBuiltin_FitsATerminalOfAnyReasonableWidth()
    {
        var term = new ScriptedTerminal(Keys.Script("rules", Keys.Enter, Keys.Ctrl(ConsoleKey.D)), 72, 24);

        new Session(new TerminalPrompter(term)).Run();

        var printed = term.Output.ToString().Split('\n').Select(l => System.Text.RegularExpressions.Regex.Replace(l, "\u001b\\[[0-9;]*[A-Za-z]", "").TrimEnd('\r'));
        var table = printed.SkipWhile(l => !l.StartsWith("commands")).TakeWhile(l => !l.StartsWith("repl>")).ToArray();
        Assert.NotEmpty(table);
        Assert.All(table, l => Assert.True(l.Length <= 72, $"{l.Length}: {l}"));
    }

    [Fact]
    public void MissingReceiver_NamesTheCommandsThatProduceOne()
    {
        var asm = typeof(Workbench).Assembly;
        var model = new RuntimeModel(asm, ReflectionGraphBuilder.Build(asm));
        var output = new StringWriter();

        new Session(model, RuntimeLoader.Dispatcher(model), new PlainPrompter(new StringReader("typegraph inspect\ntypegraph validate\n"), output)).Run();

        var text = output.ToString();
        Assert.Contains("no TypeGraph to run this on yet; run one of: GrammaticalFile ToGraph(), Workbench Reflect(string,string,string)", text);
    }
}
