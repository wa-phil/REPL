using REPL.Core;

namespace REPL.Tests;

public sealed class LineEditorTests
{
    private static readonly TypeGraph Graph = GrammarGraphBuilder.Build(GrammaticalFile.Deserialize("""
    { "nouns": ["User", "Session", "Settings"],
      "enums": [ { "name": "Role", "values": ["Admin"] } ],
      "verbs": [
        { "name": "Login", "aliases": ["SignIn"], "on": "User" },
        { "name": "Logout", "on": "User" },
        { "name": "Save", "on": "Session" },
        { "name": "Show", "on": "Settings" } ] }
    """));

    private static readonly Completer Completer = new(new CommandIndex(Graph), ["help", "quit", "history"]);

    private static LineEditor Type(IEnumerable<object> keys, IReadOnlyList<string>? history = null) =>
        Keys.Script(keys.ToArray()).Aggregate(LineEditor.Empty, (e, k) => e.Apply(k, history ?? [], Completer).Editor);

    [Fact]
    public void Typing_InsertsAtTheCursor_AndArrowsMoveIt()
    {
        var e = Type(["helo", Keys.Left, "l"]);

        Assert.Equal("hello", e.Buffer);
        Assert.Equal(4, e.Cursor);
    }

    [Fact]
    public void Backspace_Delete_AndKillKeys()
    {
        Assert.Equal("ac", Type(["abc", Keys.Left, Keys.Back]).Buffer);
        Assert.Equal("ab", Type(["abc", Keys.Left, Keys.Of(ConsoleKey.Delete)]).Buffer);
        Assert.Equal("bc", Type(["abc", Keys.Left, Keys.Left, Keys.Left, Keys.Of(ConsoleKey.Delete)]).Buffer);
        Assert.Equal("c", Type(["abc", Keys.Left, Keys.Ctrl(ConsoleKey.U)]).Buffer);
        Assert.Equal("a", Type(["abc", Keys.Left, Keys.Left, Keys.Ctrl(ConsoleKey.K)]).Buffer);
        Assert.Equal("user ", Type(["user login", Keys.Ctrl(ConsoleKey.W)]).Buffer);
    }

    [Fact]
    public void HomeEnd_AndCtrlAE()
    {
        Assert.Equal(0, Type(["abc", Keys.Of(ConsoleKey.Home)]).Cursor);
        Assert.Equal(3, Type(["abc", Keys.Ctrl(ConsoleKey.A), Keys.Ctrl(ConsoleKey.E)]).Cursor);
    }

    [Fact]
    public void Enter_Submits_CtrlC_Cancels_CtrlD_EndsInputOnlyWhenEmpty()
    {
        Assert.Equal(EditOutcome.Submitted, LineEditor.Empty.Apply(Keys.Enter, [], null).Outcome);
        Assert.Equal("", Type(["abc"]).Apply(Keys.Ctrl(ConsoleKey.C), [], null).Editor.Buffer);
        Assert.Equal(EditOutcome.EndOfInput, LineEditor.Empty.Apply(Keys.Ctrl(ConsoleKey.D), [], null).Outcome);
        Assert.Equal(EditOutcome.Continue, Type(["a"]).Apply(Keys.Ctrl(ConsoleKey.D), [], null).Outcome);
    }

    [Fact]
    public void UpDown_WalkHistory_AndRestoreTheDraft()
    {
        var history = new[] { "first", "second" };

        Assert.Equal("second", Type(["dra", Keys.Up], history).Buffer);
        Assert.Equal("first", Type(["dra", Keys.Up, Keys.Up, Keys.Up], history).Buffer);
        Assert.Equal("second", Type(["dra", Keys.Up, Keys.Up, Keys.Down], history).Buffer);
        Assert.Equal("dra", Type(["dra", Keys.Up, Keys.Down], history).Buffer);
        Assert.Equal("dra", Type(["dra", Keys.Down], history).Buffer);
    }

    [Fact]
    public void RecalledHistory_CanBeEdited()
    {
        var e = Type([Keys.Up, Keys.Back, "!"], ["user login"]);

        Assert.Equal("user logi!", e.Buffer);
        Assert.Null(e.HistoryIndex);
    }

    [Fact]
    public void Tab_CompletesAUniqueWordAndAddsASpace() =>
        Assert.Equal("Session ", Type(["sess", Keys.Tab]).Buffer);

    [Fact]
    public void Tab_ExtendsToTheCommonPrefix_ThenCycles()
    {
        Assert.Equal("log", Type(["l", Keys.Tab]).Buffer.ToLowerInvariant().Substring(0, 3));
        var first = Type(["user log", Keys.Tab]);
        Assert.Equal("user Login", first.Buffer);
        Assert.Equal("user Logout", first.Apply(Keys.Tab, [], Completer).Editor.Buffer);
        Assert.Equal("user Login", first.Apply(Keys.Tab, [], Completer).Editor.Apply(Keys.Tab, [], Completer).Editor.Buffer);
    }

    [Fact]
    public void Tab_CompletionState_ClearsOnOtherKeys()
    {
        var e = Type(["user log", Keys.Tab, "x"]);

        Assert.Null(e.Pending);
        Assert.Equal("user Loginx", e.Buffer);
    }

    [Fact]
    public void Completion_FirstWord_OffersTypesVerbsAliasesAndBuiltins()
    {
        var all = Completer.Complete("").Candidates;

        Assert.Contains("User", all);
        Assert.Contains("SignIn", all);
        Assert.Contains("help", all);
        Assert.DoesNotContain("Role", all);
        Assert.Equal(new[] { "Settings", "Show", "SignIn", "Save", "Session" }.OrderBy(x => x, StringComparer.OrdinalIgnoreCase), Completer.Complete("s").Candidates);
    }

    [Fact]
    public void Completion_SecondWord_IsLimitedToThatTypesVerbs()
    {
        Assert.Equal(new[] { "Login", "Logout", "SignIn" }, Completer.Complete("user ").Candidates);
        Assert.Equal(new[] { "Save" }, Completer.Complete("SESSION s").Candidates);
        Assert.Empty(Completer.Complete("help x").Candidates);
        Assert.Empty(Completer.Complete("user login ").Candidates);
    }

    [Fact]
    public void CommonPrefix_IsCaseInsensitive() =>
        Assert.Equal("Log", Completer.CommonPrefix(["Login", "logout"]));

    [Fact]
    public void CommandIndex_ResolvesAliasesAndTypes()
    {
        var index = new CommandIndex(Graph);

        Assert.Single(index.Find("user", "signin"));
        Assert.Single(index.Find(null, "SAVE"));
        Assert.Empty(index.Find("session", "login"));
        Assert.True(index.IsType("settings"));
    }

    [Fact]
    public void Render_ClearsTheLine_AndPlacesTheCursorRelatively() =>
        Assert.Equal("\r\u001b[2K> abc\u001b[2D", Type(["abc", Keys.Left, Keys.Left]).Render("> "));

    [Fact]
    public void Reader_ReturnsTheSubmittedLine_AndNullOnEndOfInput()
    {
        var term = new ScriptedTerminal(Keys.Script("hi", Keys.Enter, Keys.Ctrl(ConsoleKey.D)));

        Assert.Equal("hi", LineReader.Read(term, "> ", [], null));
        Assert.Null(LineReader.Read(term, "> ", [], null));
    }

    [Fact]
    public void History_SkipsBlanksAndRepeats_AndPersists()
    {
        var path = Path.Combine(Path.GetTempPath(), $"repl-history-{Guid.NewGuid():N}");
        try
        {
            var h = History.Load(path);
            new[] { "a", "a", "  ", "b", "a" }.ToList().ForEach(h.Add);

            Assert.Equal(new[] { "a", "b", "a" }, h.Entries);
            Assert.Equal(new[] { "a", "b", "a" }, History.Load(path).Entries);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Escape_IsAnOutcomeOfTheEditor_ButOnlyAFormFieldActsOnIt()
    {
        Assert.Equal(EditOutcome.Escaped, LineEditor.Empty.Apply(Keys.Esc, [], null).Outcome);

        var field = new ScriptedTerminal(Keys.Script("abc", Keys.Esc));
        Assert.Null(LineReader.Read(field, "> ", [], null, escapeCancels: true));

        var command = new ScriptedTerminal(Keys.Script("ab", Keys.Esc, "c", Keys.Enter));
        Assert.Equal("abc", LineReader.Read(command, "> ", [], null));
    }

    [Fact]
    public void ARequiredFormField_CanBeLeftWithEscape_AndTheRetryMessageSaysSo()
    {
        var term = new ScriptedTerminal(Keys.Script(Keys.Enter, Keys.Esc));
        var forms = new FormRunner(new TerminalPrompter(term), new FormContext(new TypeGraphBuilder().Build(), typeof(int).Assembly));

        var result = forms.Read(typeof(int), "count");

        Assert.False(result.Ok);
        Assert.Contains("is not a valid int (Esc or Ctrl-D cancels)", term.Output.ToString());
    }
}
