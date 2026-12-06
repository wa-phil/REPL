using System.Reflection;
using REPL.Core;

namespace REPL.Tests;

public sealed class SessionTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("repl-session").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private const string Source = """
    using System; using System.Collections.Generic; using System.Linq; using System.Threading.Tasks; using REPL.Attributes;
    namespace Shop;
    [Node] public enum Size { Small, Large }
    [Node, StateSingleton] public sealed class Desk
    {
        private int _n;
        [Command, FlowStart("order")] public Cart Open(string customer) => new(customer, 0);
        [Verb("Tick")] public int Count() => ++_n;
        [Verb] public static string Hello(string name) => $"hello {name}";
        [Verb] public Task<string> Later(string x) => Task.FromResult(x + "!");
        [Verb] public Task Pause() => Task.CompletedTask;
        [Verb] public bool TryDiv(int a, int b, out int q) { q = b == 0 ? 0 : a / b; return b != 0; }
        [Verb] public Size Pick(Size s) => s;
        [Verb] public int Boom() => throw new InvalidOperationException("boom");
        [Verb] public int Total(List<int> xs) => xs.Sum();
    }
    [Node, StateFlowContext("order")] public sealed record Cart(string Customer, int Items)
    {
        [Command] public Cart Add(int count) => this with { Items = Items + count };
        [Command, FlowTail("order")] public Receipt Checkout() => new($"{Customer}:{Items}");
    }
    [Node, StateFlowContext("order")] public sealed record Receipt(string Id);
    [Node] public sealed class Cashier { [Verb("Tick")] public int Tick() => 100; }
    """;

    private RuntimeModel Model()
    {
        var asm = Assembly.LoadFrom(TestCompiler.Compile(_dir, $"Shop{Guid.NewGuid():N}", Source));
        return new RuntimeModel(asm, ReflectionGraphBuilder.Build(asm, "Shop"));
    }

    private string Plain(string input, out Session session)
    {
        var model = Model();
        var output = new StringWriter();
        session = new Session(model, RuntimeLoader.Dispatcher(model), new PlainPrompter(new StringReader(input), output));
        session.Run();
        return output.ToString();
    }

    private string Plain(string input) => Plain(input, out _);

    [Fact]
    public void FullFlow_CarriesImmutableStateAcrossCommands()
    {
        var output = Plain("desk open\nAnn\ncart add\n2\nCart Add\n3\ncart checkout\nstate\nquit\n");

        Assert.Contains("(flow: order)", output);
        Assert.Contains("repl[order]> ", output);
        Assert.Contains("Items: 5", output);
        Assert.Contains("Id: Ann:5", output);
        Assert.Contains("Cart [order]:", output);
    }

    [Fact]
    public void Verbs_ResolveByAliasAndCase()
    {
        Assert.Contains("hello Bob", Plain("DESK hello\nBob\n"));
        Assert.Contains("hello Bob", Plain("hello\nBob\n"));
        Assert.Contains("Pick", Plain("desk\n"));
    }

    [Fact]
    public void AmbiguousBareVerbs_AskWhichOne()
    {
        var output = Plain("tick\n2\n");

        Assert.Contains("1) Cashier Tick()", output);
        Assert.Contains("2) Desk Count()", output);
        Assert.Contains("choose: 1", output);
        Assert.DoesNotContain("100", output);
    }

    [Fact]
    public void TasksOutsEnumsAndCollections_AreEnteredAndPrinted()
    {
        var output = Plain("later\nhey\npause\ntrydiv\n7\n2\npick\n2\ntotal\n1\n2\n\n");

        Assert.DoesNotContain("(flow:", output);
        Assert.Contains("hey!", output);
        Assert.Contains("ok", output);
        Assert.Contains("True", output);
        Assert.Contains("q: 3", output);
        Assert.Contains("Large", output);
        Assert.True(System.Text.RegularExpressions.Regex.IsMatch(output, @"(?m)(^|: |> )3\r?$"), output);
    }

    [Fact]
    public void VerbExceptions_AreReported_AndTheSessionContinues()
    {
        var output = Plain("desk boom\ndesk hello\nZed\n");

        Assert.Contains("error: InvalidOperationException: boom", output);
        Assert.Contains("hello Zed", output);
    }

    [Fact]
    public void ReceiverlessCommands_AndUnknownInput_AreExplained()
    {
        var output = Plain("cart add\nnonsense\ndesk nothing\ncart\n");

        Assert.Contains("no Cart to run this on yet", output);
        Assert.Contains("unknown command 'nonsense'", output);
        Assert.Contains("desk has no verb 'nothing'", output);
        Assert.Contains("cart verbs: Add, Checkout", output);
    }

    [Fact]
    public void Singletons_PersistAcrossCommands()
    {
        var output = Plain("desk tick\ndesk tick\n");

        Assert.Contains("1", output);
        Assert.Contains("2", output);
    }

    [Fact]
    public void Builtins_ListTypesFlowsStateAndHistory()
    {
        var output = Plain("types\nflows\nflow order\nflow\nflow nope\nstate\nhistory\nhelp\n");

        Assert.Contains("enum    Size: Small, Large", output);
        Assert.Contains("order: heads Desk.Open(string); tails Cart.Checkout()", output);
        Assert.Contains("active flow: order", output);
        Assert.Contains("unknown flow 'nope'; known: order", output);
        Assert.Contains("(empty)", output);
        Assert.Contains("   5  flow nope", output);
        Assert.Contains("Cart Add(int)", output);
        Assert.Contains("(aliases: Tick)", output);
    }

    [Fact]
    public void MenuBuiltin_RunsThePickedCommand()
    {
        var output = Plain("menu\nDesk Hello(string)\nAmy\n");

        Assert.Contains("Run which command?", output);
        Assert.Contains("hello Amy", output);
    }

    [Fact]
    public void EndOfInputMidForm_Cancels_AndEnds()
    {
        var output = Plain("desk hello\n");

        Assert.Contains("cancelled", output);
    }

    [Fact]
    public void RichTerminal_TabCompletesAndUpRecallsHistory()
    {
        var model = Model();
        var term = new ScriptedTerminal(Keys.Script(
            "des", Keys.Tab, "ope", Keys.Tab, Keys.Enter, "Zed", Keys.Enter,
            Keys.Up, Keys.Enter, "Q", Keys.Enter,
            Keys.Ctrl(ConsoleKey.D)), 80, 24);
        var session = new Session(model, RuntimeLoader.Dispatcher(model), new TerminalPrompter(term));

        session.Run();

        var screen = term.Output.ToString();
        Assert.Contains("Customer: Zed", screen);
        Assert.Contains("Customer: Q", screen);
        Assert.Contains("Desk Open", screen);
    }

    [Fact]
    public void UserTypesNamedLikeBuiltins_AreStillReachable()
    {
        var asm = Assembly.LoadFrom(TestCompiler.Compile(_dir, $"Shadow{Guid.NewGuid():N}",
            "using REPL.Attributes; namespace Sh; [Node] public sealed class State { [Verb] public string Open() => \"opened\"; } [Node] public sealed class History { [Verb] public string Clear() => \"cleared\"; }"));
        var model = new RuntimeModel(asm, ReflectionGraphBuilder.Build(asm, "Sh"));
        var output = new StringWriter();

        new Session(model, RuntimeLoader.Dispatcher(model), new PlainPrompter(new StringReader("state open\nhistory clear\nhistory\nstate\n"), output)).Run();

        var text = output.ToString();
        Assert.Contains("opened", text);
        Assert.Contains("cleared", text);
        Assert.Contains("   3  history", text);
        Assert.DoesNotContain("unknown command", text);
    }

    [Fact]
    public void ADispatcherFromAnotherCopyOfTheAttributesAssembly_FailsLoudly()
    {
        var asm = Assembly.LoadFrom(TestCompiler.Compile(_dir, $"Fake{Guid.NewGuid():N}", """
        using REPL.Attributes;
        namespace REPL.Attributes { public sealed record DispatchResult(object? Value, object?[] Outs); public interface IReplDispatcher { DispatchResult Invoke(string type, string signature, object? target, object?[] args); } }
        namespace Fk { [Node] public sealed class C { } public sealed class ReplDispatcher : REPL.Attributes.IReplDispatcher { public REPL.Attributes.DispatchResult Invoke(string t, string s, object? o, object?[] a) => new(null, []); } }
        """));
        var model = new RuntimeModel(asm, ReflectionGraphBuilder.Build(asm, "Fk"));

        Assert.Contains("different copy of REPL.Attributes", Assert.Throws<InvalidOperationException>(() => RuntimeLoader.Dispatcher(model)).Message);
    }
}
