using System.Reflection;
using REPL.Attributes;
using REPL.Core;
using REPL.Tests.State;

namespace REPL.Tests;

public sealed class DispatcherTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("repl-disp").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private const string Source = """
    using System; using System.Threading.Tasks; using REPL.Attributes;
    namespace Conf;
    [Node] public sealed class Calc
    {
        public int Total;
        [Verb] public int Add(int a, int b) => a + b;
        [Verb] public string Add(string a, string b) => a + b;
        [Verb] public static Calc Create() => new();
        [Verb] public bool TryDiv(int a, int b, out int q, out string note) { q = b == 0 ? 0 : a / b; note = b == 0 ? "zero" : "ok"; return b != 0; }
        [Verb] public bool First(out int x, string s) { x = s.Length; return true; }
        [Verb] public void Bump() { Total++; }
        [Verb] public Task<int> Later(int x) => Task.FromResult(x * 2);
        [Verb] public Point Origin() => new(0, 0);
        [Verb] public int Boom() => throw new InvalidOperationException("boom");
    }
    [Node] public sealed record Point(int X, int Y) { [Verb] public Point Move(int dx, int dy) => new(X + dx, Y + dy); }
    """;

    // The consumer source compiled together with the generated dispatcher, as a real consumer's build would.
    private (Assembly Assembly, TypeGraph Graph, IReplDispatcher Generated) Both()
    {
        var graph = TestCompiler.Reflect(TestCompiler.Compile(_dir, "ConfSrc", Source), "Conf");
        var files = CodeGenerator.Generate(GrammarFromGraphBuilder.Build(graph), "Conf", GenerateParts.Dispatcher)
            .Select(f => (f.Name, f.Content)).Append(("Source.cs", Source));
        var asm = Assembly.LoadFrom(TestCompiler.Compile(_dir, $"ConfBoth{Guid.NewGuid():N}", files));
        return (asm, graph, (IReplDispatcher)Activator.CreateInstance(asm.GetType("Conf.ReplDispatcher")!)!);
    }

    private static object?[] Run(IReplDispatcher d, Assembly asm, string type, string sig, object?[] args, bool useTarget = true)
    {
        var target = useTarget ? Activator.CreateInstance(asm.GetType($"Conf.{type}")!) : null;
        var r = d.Invoke(type, sig, target, args);
        return [r.Value, .. r.Outs];
    }

    [Fact]
    public void DispatcherOnlyGeneration_EmitsJustTheDispatcher() =>
        Assert.Equal(new[] { "Dispatcher.g.cs" }, CodeGenerator.Generate(GrammaticalFile.Deserialize("""{ "nouns": ["A"] }"""), "N", GenerateParts.Dispatcher).Select(f => f.Name));

    [Fact]
    public async Task GeneratedAndReflectionDispatchers_ReturnTheSameRealValues()
    {
        var (asm, graph, generated) = Both();
        var reflection = new ReflectionDispatcher(new RuntimeModel(asm, graph));
        var point = Activator.CreateInstance(asm.GetType("Conf.Point")!, 1, 2)!;

        (string Type, string Sig, object?[] Args, object?[] Expected, bool Target)[] cases =
        [
            ("Calc", "Add(int,int)", [2, 3], [5], true),
            ("Calc", "Add(string,string)", ["a", "b"], ["ab"], true),
            ("Calc", "TryDiv(int,int,out int,out string)", [7, 2], [true, 3, "ok"], true),
            ("Calc", "TryDiv(int,int,out int,out string)", [7, 0], [false, 0, "zero"], true),
            ("Calc", "First(out int,string)", ["hello"], [true, 5], true),
            ("Calc", "Bump()", [], [null], true),
        ];
        cases.ToList().ForEach(c =>
        {
            Assert.Equal(c.Expected, Run(generated, asm, c.Type, c.Sig, c.Args));
            Assert.Equal(c.Expected, Run(reflection, asm, c.Type, c.Sig, c.Args));
        });

        Assert.True(Run(generated, asm, "Calc", "Create()", [], useTarget: false)[0]!.GetType().Name == "Calc");
        Assert.True(Run(reflection, asm, "Calc", "Create()", [], useTarget: false)[0]!.GetType().Name == "Calc");
        foreach (var d in new[] { generated, reflection })
        {
            var moved = d.Invoke("Point", "Move(int,int)", point, [10, 20]).Value!;
            Assert.Equal(11, moved.GetType().GetProperty("X")!.GetValue(moved));
            Assert.Equal(22, moved.GetType().GetProperty("Y")!.GetValue(moved));
            Assert.Equal(8, await (Task<int>)d.Invoke("Calc", "Later(int)", Activator.CreateInstance(asm.GetType("Conf.Calc")!), [4]).Value!);
        }
    }

    [Fact]
    public void BothDispatchers_PropagateTheVerbsOwnException()
    {
        var (asm, graph, generated) = Both();
        var calc = Activator.CreateInstance(asm.GetType("Conf.Calc")!);

        Assert.Equal("boom", Assert.Throws<InvalidOperationException>(() => generated.Invoke("Calc", "Boom()", calc, [])).Message);
        Assert.Equal("boom", Assert.Throws<InvalidOperationException>(() => new ReflectionDispatcher(new RuntimeModel(asm, graph)).Invoke("Calc", "Boom()", calc, [])).Message);
    }

    [Fact]
    public void UnknownVerbs_AreRejectedByBoth()
    {
        var (asm, graph, generated) = Both();

        Assert.Throws<ArgumentException>(() => generated.Invoke("Calc", "Nope()", null, []));
        Assert.Throws<ArgumentException>(() => new ReflectionDispatcher(new RuntimeModel(asm, graph)).Invoke("Calc", "Nope()", null, []));
    }

    [Fact]
    public void Locator_PrefersAGeneratedDispatcher_ElseReflection()
    {
        var (both, graph, _) = Both();
        var plain = Assembly.LoadFrom(TestCompiler.Compile(_dir, $"ConfPlain{Guid.NewGuid():N}", Source));

        Assert.IsType<ReflectionDispatcher>(RuntimeLoader.Dispatcher(new RuntimeModel(plain, graph)));
        Assert.Equal("ReplDispatcher", RuntimeLoader.Dispatcher(new RuntimeModel(both, graph)).GetType().Name);
    }

    [Fact]
    public void GeneratedStubs_RouteByTypeAndSignature()
    {
        var grammar = GrammaticalFile.Deserialize(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "samples", "login.json")));
        var asm = Assembly.LoadFrom(TestCompiler.Compile(_dir, $"StubDisp{Guid.NewGuid():N}", CodeGenerator.Generate(grammar, "Stub").Select(f => (f.Name, f.Content))));
        var dispatcher = (IReplDispatcher)Activator.CreateInstance(asm.GetType("Stub.ReplDispatcher")!)!;

        var ex = Assert.Throws<NotImplementedException>(() => dispatcher.Invoke("User", "Login(Credentials)", Activator.CreateInstance(asm.GetType("Stub.User")!), [Activator.CreateInstance(asm.GetType("Stub.Credentials")!)]));

        Assert.Equal("User.Login(Credentials)", ex.Message);
    }

    // ---- state ----

    private static StateStore Store(out RuntimeModel model)
    {
        var asm = typeof(Config).Assembly;
        model = new RuntimeModel(asm, ReflectionGraphBuilder.Build(asm, "REPL.Tests.State"));
        return new StateStore(model);
    }

    [Fact]
    public void Singletons_AreCreatedOnce()
    {
        var store = Store(out _);

        Assert.Same(store.Resolve(typeof(Config)), store.Resolve(typeof(Config)));
    }

    [Fact]
    public void PlainNouns_AreCreatedLazily_AndReplacedByNewerValues()
    {
        var store = Store(out _);
        var first = store.Resolve(typeof(Plain));
        var newer = new Plain();

        Assert.NotNull(first);
        Assert.Same(first, store.Resolve(typeof(Plain)));
        store.Observe(newer);
        Assert.Same(newer, store.Resolve(typeof(Plain)));
        Assert.Null(store.Resolve(typeof(NoCtor)));
    }

    [Fact]
    public void FlowContext_StartsEmpty_AndIsReplacedNotMutated()
    {
        var store = Store(out _);

        Assert.Null(store.Resolve(typeof(Cart)));
        Assert.Null(store.Observe(new Cart(1)));
        Assert.Equal(new Cart(1), store.Resolve(typeof(Cart)));
        store.Observe(new Cart(2));
        Assert.Equal(new Cart(2), store.Resolve(typeof(Cart)));
    }

    [Fact]
    public void MultiFlowContext_NeedsAnActiveFlow_AndDoesNotLeakBetweenFlows()
    {
        var store = Store(out _);

        Assert.Contains("choose one with `flow <name>`", store.Observe(new Receipt("r1")));
        store.ActiveFlow = "shop";
        Assert.Null(store.Observe(new Receipt("r1")));
        store.ActiveFlow = "refund";
        Assert.Null(store.Resolve(typeof(Receipt)));
        store.Observe(new Receipt("r2"));
        store.ActiveFlow = "shop";
        Assert.Equal(new Receipt("r1"), store.Resolve(typeof(Receipt)));
        Assert.Equal(new[] { "Receipt [refund]", "Receipt [shop]" }, store.Entries.Select(e => e.Label).OrderBy(x => x));
    }

    [Fact]
    public void ObservingNonNodes_IsIgnored()
    {
        var store = Store(out _);

        Assert.Null(store.Observe("text"));
        Assert.Null(store.Observe(null));
        Assert.Empty(store.Entries);
    }
}
