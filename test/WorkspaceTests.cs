using REPL.Core;

namespace REPL.Tests;

public sealed class WorkspaceTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("repl-ws").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static string Domain(string verb, string result) =>
        $"using REPL.Attributes; namespace Shared; [Node, StateSingleton] public sealed class Desk {{ [Verb] public string {verb}(string name) => $\"{result} {{name}}\"; }}";

    private string Build(string subdirectory, string assemblyName, string source)
    {
        var dir = Directory.CreateDirectory(Path.Combine(_root, subdirectory)).FullName;
        return TestCompiler.Compile(dir, assemblyName, source);
    }

    private (Session Session, StringWriter Output) Start(string input)
    {
        var output = new StringWriter();
        return (new Session(new PlainPrompter(new StringReader(input), output)), output);
    }

    // ---- loading ----

    [Fact]
    public void TwoAssembliesWithTheSameSimpleName_LoadSideBySide()
    {
        var one = Build("one", "Same", Domain("Greet", "one:"));
        var two = Build("two", "Same", Domain("Salute", "two:"));
        var (session, output) = Start("");

        Assert.True(session.Load(one));
        Assert.True(session.Load(two));

        Assert.Equal(new[] { "Same", "Same#2" }, session.Programs.Select(p => p.Name));
        Assert.Contains("loaded Same#2", output.ToString());
        Assert.NotSame(session.Programs[0].Model.Assembly, session.Programs[1].Model.Assembly);
    }

    [Fact]
    public void ARebuiltAssembly_CanBeUnloadedAndReloaded_AtTheSamePath()
    {
        var path = Build("proj", "Rebuilt", Domain("Greet", "v1:"));
        var (session, output) = Start("unload Rebuilt\n");

        Assert.True(session.Load(path));
        session.Execute("unload Rebuilt");
        TestCompiler.Compile(Path.GetDirectoryName(path)!, "Rebuilt", Domain("Salute", "v2:"));
        Assert.True(session.Load(path));

        Assert.Equal(new[] { "Salute" }, session.Programs.Single().Model.Graph.NodeByName("Desk")!.Verbs.Select(v => v.Name));
        Assert.Contains("unloaded Rebuilt", output.ToString());
    }

    [Fact]
    public void RebuildingALoadedAssembly_DoesNotCrashTheTool_TheOldProgramKeepsWorking_AndAReloadSeesTheNewOne()
    {
        var path = Build("live", "Live", Domain("Greet", "v1:"));
        var output = new StringWriter();
        var session = new Session(new PlainPrompter(new StringReader("greet\nAnn\n"), output));
        session.Load(path);

        TestCompiler.Compile(Path.GetDirectoryName(path)!, "Live", Domain("Salute", "v2:"));
        session.Run();

        Assert.Contains("v1: Ann", output.ToString());
        Assert.True(session.Load(path));
        Assert.Equal(new[] { "Salute" }, session.Programs[1].Model.Graph.NodeByName("Desk")!.Verbs.Select(v => v.Name));
    }

    [Fact]
    public void TheToolsOwnAssembly_LoadsInsideItsOwnSession()
    {
        var (session, output) = Start("");

        Assert.True(session.Load(typeof(Session).Assembly.Location));

        Assert.Contains("loaded REPL:", output.ToString());
    }

    [Fact]
    public void AGeneratedDispatcher_IsAssignableInsideTheCollectibleContext()
    {
        var grammar = GrammaticalFile.Deserialize("""{ "nouns": ["Desk"], "verbs": [ { "name": "Hello", "on": "Desk", "outputs": [ { "name": "r", "type": "string", "returns": true } ] } ] }""");
        var dll = TestCompiler.Compile(Directory.CreateDirectory(Path.Combine(_root, "gen")).FullName, "Gen", CodeGenerator.Generate(grammar, "Gen").Select(f => (f.Name, f.Content)));
        var (session, _) = Start("");

        Assert.True(session.Load(dll));

        Assert.Equal("ReplDispatcher", session.Programs.Single().Dispatcher.GetType().Name);
    }

    [Fact]
    public void LoadFailures_AreReportedNotThrown()
    {
        var notAssembly = Path.Combine(_root, "junk.dll");
        File.WriteAllText(notAssembly, "not an assembly");
        var (session, output) = Start("");

        Assert.False(session.Load(notAssembly));
        Assert.False(session.Load(Path.Combine(_root, "missing.dll")));

        Assert.Contains("cannot load", output.ToString());
        Assert.Contains("not found", output.ToString());
        Assert.Empty(session.Programs);
    }

    [Fact]
    public void AnAssemblyWithoutNodes_LoadsWithAWarning()
    {
        var dll = Build("plain", "Plain", "namespace Pl; public sealed class X { }");
        var (session, output) = Start("");

        Assert.True(session.Load(dll));

        Assert.Contains("(no [Node] types found)", output.ToString());
    }

    // ---- commands across programs ----

    [Fact]
    public void BuiltIns_LoadListUnload_AndWordsRouteToTheRightProgram()
    {
        var one = Build("a", "AsmA", Domain("Greet", "A says"));
        var two = Build("b", "AsmB", Domain("Salute", "B says"));
        var (session, output) = Start($"load {one}\nload {two}\nassemblies\ngreet\nAnn\nsalute\nBob\nunload AsmA\nassemblies\ngreet\n");

        session.Run();

        var text = output.ToString();
        Assert.Contains("A says Ann", text);
        Assert.Contains("B says Bob", text);
        Assert.Contains("  AsmA  1 node(s)", text);
        Assert.Contains("unloaded AsmA", text);
        Assert.Contains("unknown command 'greet'", text);
    }

    [Fact]
    public void AWordOfferedByTwoPrograms_AsksWhichOne()
    {
        var one = Build("a", "AsmA", Domain("Hello", "A says"));
        var two = Build("b", "AsmB", Domain("Hello", "B says"));
        var (session, output) = Start($"load {one}\nload {two}\nhello\nDesk Hello(string) [AsmB]\nZed\n");

        session.Run();

        var text = output.ToString();
        Assert.Contains("1) Desk Hello(string) [AsmA]", text);
        Assert.Contains("2) Desk Hello(string) [AsmB]", text);
        Assert.Contains("B says Zed", text);
    }

    [Fact]
    public void ProgramsKeepSeparateState()
    {
        var one = Build("a", "AsmA", Domain("Hello", "A says"));
        var two = Build("b", "AsmB", Domain("Hello", "B says"));
        var (session, _) = Start("");
        session.Load(one);
        session.Load(two);

        Assert.NotSame(session.Programs[0].State, session.Programs[1].State);
    }

    [Fact]
    public void AnEmptySession_ExplainsItself()
    {
        var (session, output) = Start("types\nflows\nstate\nhello\nassemblies\nrules\npwd\nunload x\n");

        session.Run();

        var text = output.ToString();
        Assert.Contains("(no assemblies loaded; use `load`)", text);
        Assert.Contains("nothing is loaded; use `load`", text);
        Assert.Contains("(none loaded; use `load`)", text);
        Assert.Contains("commands", text);
        Assert.Contains("no loaded assembly 'x'", text);
    }

    // ---- the file system as a menu ----

    private string Tree()
    {
        Build(".", "Good", Domain("Hello", "ok"));
        Build("sub", "Deep", Domain("Deeper", "deep"));
        Build("sub", "PlainLib", "namespace Pl; public sealed class X { }");
        TestCompiler.Compile(Directory.CreateDirectory(Path.Combine(_root, "sub", "ref")).FullName, "Facade",
            "[assembly: System.Runtime.CompilerServices.ReferenceAssembly] namespace R; [REPL.Attributes.Node] public sealed class Y { }");
        File.WriteAllText(Path.Combine(_root, "native.dll"), "MZ-not-really-a-dll");
        Directory.CreateDirectory(Path.Combine(_root, ".hidden"));
        return _root;
    }

    [Fact]
    public void Listing_ShowsDirectoriesAndRealCandidatesOnly()
    {
        var entries = FileSystemMenu.List(Tree());

        Assert.Equal(new[] { "../", "ref/", "sub/", "Good.dll" }.Where(l => l != "ref/"), entries.Select(e => e.Label));
        Assert.Equal(new[] { "../", "Deep.dll" }.Concat(["ref/"]).OrderBy(x => x), FileSystemMenu.List(Path.Combine(Tree(), "sub")).Select(e => e.Label).OrderBy(x => x));
        Assert.DoesNotContain(FileSystemMenu.List(Path.Combine(Tree(), "sub", "ref")), e => e.Kind == FileEntryKind.Assembly);
    }

    [Fact]
    public void Candidates_ExcludeReferenceNativeAndAttributeFreeAssemblies()
    {
        var tree = Tree();

        Assert.True(FileSystemMenu.IsCandidate(Path.Combine(tree, "Good.dll")));
        Assert.False(FileSystemMenu.IsCandidate(Path.Combine(tree, "sub", "ref", "Facade.dll")));
        Assert.False(FileSystemMenu.IsCandidate(Path.Combine(tree, "sub", "PlainLib.dll")));
        Assert.False(FileSystemMenu.IsCandidate(Path.Combine(tree, "native.dll")));
        Assert.False(FileSystemMenu.IsCandidate(Path.Combine(tree, "missing.dll")));
    }

    [Fact]
    public void TheFileSystemRoot_HasNoParentEntry()
    {
        var root = Path.GetPathRoot(Path.GetFullPath(_root))!;

        Assert.DoesNotContain(FileSystemMenu.List(root), e => e.Kind == FileEntryKind.Up);
    }

    [Fact]
    public void Pick_WalksDirectoriesWithScriptedKeys_AndReturnsTheChosenAssembly()
    {
        var tree = Tree();
        var term = new ScriptedTerminal(Keys.Script("sub", Keys.Enter, "deep", Keys.Enter));

        Assert.Equal(Path.Combine(tree, "sub", "Deep.dll"), FileSystemMenu.Pick(new TerminalPrompter(term), tree));
    }

    [Fact]
    public void Pick_CanGoUp_AndEscapeCancels()
    {
        var tree = Tree();
        var sub = Path.Combine(tree, "sub");

        Assert.Equal(Path.Combine(tree, "Good.dll"), FileSystemMenu.Pick(new TerminalPrompter(new ScriptedTerminal(Keys.Script("..", Keys.Enter, "good", Keys.Enter))), sub));
        Assert.Null(FileSystemMenu.Pick(new TerminalPrompter(new ScriptedTerminal(Keys.Script("sub", Keys.Enter, Keys.Esc))), tree));
    }

    [Fact]
    public void Pick_WorksWithNumberedChoicesToo()
    {
        var tree = Tree();
        var output = new StringWriter();

        var picked = FileSystemMenu.Pick(new PlainPrompter(new StringReader("sub/\nDeep.dll\n"), output), tree);

        Assert.Equal(Path.Combine(tree, "sub", "Deep.dll"), picked);
        Assert.Contains("Load from", output.ToString());
    }

    [Fact]
    public void AnUnreadableDirectory_IsReported_AndBrowsingContinuesFromTheParent()
    {
        if (OperatingSystem.IsWindows()) return;
        var tree = Tree();
        var locked = Directory.CreateDirectory(Path.Combine(tree, "locked")).FullName;
        File.SetUnixFileMode(locked, UnixFileMode.None);
        try
        {
            if (CanList(locked)) return; // running as root: permissions do not apply
            var output = new StringWriter();

            var picked = FileSystemMenu.Pick(new PlainPrompter(new StringReader("locked/\nGood.dll\n"), output), tree);

            Assert.Equal(Path.Combine(tree, "Good.dll"), picked);
            Assert.Contains("cannot read", output.ToString());
        }
        finally { File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); }
    }

    private static bool CanList(string dir)
    {
        try { _ = Directory.GetFiles(dir); return true; }
        catch (UnauthorizedAccessException) { return false; }
    }

    [Fact]
    public void LoadCommand_UsesTheMenu_FromTheWorkingDirectory_AndCdMovesIt()
    {
        var tree = Tree();
        var (session, output) = Start($"cd {tree}\npwd\nload\nsub/\nDeep.dll\ndeeper\nAnn\n");

        session.Run();

        var text = output.ToString();
        Assert.Contains(tree, text);
        Assert.Contains("loaded Deep: 1 node(s), 1 command(s)", text);
        Assert.Contains("deep Ann", text);
    }

    [Fact]
    public void PathsWithSpaces_WorkForCdAndLoad_QuotedOrNot()
    {
        var dir = Directory.CreateDirectory(Path.Combine(_root, "My Project")).FullName;
        TestCompiler.Compile(dir, "Spaced", Domain("Hello", "ok"));
        var (session, output) = Start($"cd {_root}\ncd My Project\npwd\nload Spaced.dll\nunload Spaced\nload \"{Path.Combine(dir, "Spaced.dll")}\"\nassemblies\n");

        session.Run();

        var text = output.ToString();
        Assert.Contains(dir, text);
        Assert.Equal(2, text.Split("loaded Spaced:").Length - 1);
        Assert.DoesNotContain("no such directory", text);
    }

    [Fact]
    public void Tilde_ExpandsToTheHomeDirectory()
    {
        Assert.Equal(Path.Combine("/home/ann", "proj"), Session.ExpandHome("~/proj", "/home/ann"));
        Assert.Equal("/home/ann", Session.ExpandHome("~", "/home/ann").TrimEnd('/'));
        Assert.Equal("~other/x", Session.ExpandHome("~other/x", "/home/ann"));
        Assert.Equal("/abs/path", Session.ExpandHome("/abs/path", "/home/ann"));
    }

    [Fact]
    public void AnInspectorHoldingASubject_SurvivesTheSubjectBeingRebuilt()
    {
        var dll = Build("inspected", "Held", Domain("Greet", "v1:"));
        using var inspector = AssemblyInspector.Open(dll);
        var before = ReflectionGraphBuilder.Build(inspector.Assembly);

        TestCompiler.Compile(Path.GetDirectoryName(dll)!, "Held", Domain("Salute", "v2:"));
        var after = ReflectionGraphBuilder.Build(inspector.Assembly);

        Assert.Equal(before, after);
        Assert.Equal(new[] { "Salute" }, TestCompiler.Reflect(dll).NodeByName("Desk")!.Verbs.Select(v => v.Name));
    }

    [Fact]
    public void LoadCommand_Cancelled_LoadsNothing()
    {
        var (session, output) = Start($"cd {Tree()}\nload\n\n");

        session.Run();

        Assert.Empty(session.Programs);
        Assert.Contains("cancelled", output.ToString());
    }

    [Fact]
    public void RichTerminal_LoadsThroughTheMenuAndRunsACommand()
    {
        var tree = Tree();
        var term = new ScriptedTerminal(Keys.Script("load", Keys.Enter, "good", Keys.Enter, "hello", Keys.Enter, "Zed", Keys.Enter, Keys.Ctrl(ConsoleKey.D)), 80, 24);
        var session = new Session(new TerminalPrompter(term));
        session.Execute($"cd {tree}");

        session.Run();

        Assert.Contains("loaded Good", term.Output.ToString());
        Assert.Contains("ok Zed", term.Output.ToString());
    }
}
