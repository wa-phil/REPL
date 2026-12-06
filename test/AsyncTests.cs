using System.Reflection;
using REPL.Attributes;
using REPL.Core;

namespace REPL.Tests;

/// <summary>Async verbs: every return shape is awaited, tokens and progress are supplied, cancellation is cooperative, and generation copes.</summary>
public sealed class AsyncTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("repl-async").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private const string Source = """
    using System; using System.Collections.Generic; using System.Runtime.CompilerServices; using System.Threading; using System.Threading.Tasks; using REPL.Attributes;
    namespace As;
    [Node] public sealed class Worker
    {
        [Verb] public async Task<string> Fetch(string key, CancellationToken ct) { await Task.Delay(5, ct); return $"got {key}"; }
        [Verb] public async ValueTask<int> Count(CancellationToken ct) { await Task.Yield(); return 42; }
        [Verb] public Task Pause(CancellationToken ct) => Task.CompletedTask;
        [Verb] public async ValueTask Tick(CancellationToken ct) { await Task.Yield(); }
        [Verb] public async IAsyncEnumerable<int> Stream(int n, [EnumeratorCancellation] CancellationToken ct = default)
        {
            for (var i = 1; i <= n; i++) { await Task.Yield(); yield return i * 10; }
        }
        [Verb] public async Task<int> Work(IProgress<string> progress, CancellationToken ct) { progress.Report("step one"); await Task.Delay(5, ct); progress.Report("step two"); return 2; }
        [Verb] public Task Boom(CancellationToken ct) => Task.FromException(new InvalidOperationException("async boom"));
        [Verb] public async Task<int> Late(CancellationToken ct) { await Task.Yield(); throw new InvalidOperationException("late boom"); }
        [Verb] public Task<int> GiveUp(CancellationToken ct) => Task.FromCanceled<int>(new CancellationToken(true));
        [Verb] public int Plain() => 7;
    }
    """;

    private string Dll(string name = "Async") => TestCompiler.Compile(Directory.CreateDirectory(Path.Combine(_dir, name)).FullName, $"{name}{Guid.NewGuid():N}", Source);

    private string Run(string input)
    {
        var output = new StringWriter();
        var session = new Session(new PlainPrompter(new StringReader(input), output));
        session.Load(Dll());
        session.Run();
        return output.ToString();
    }

    [Fact]
    public void TasksOfAnyShape_AreAwaited_AndTheirResultsPrinted()
    {
        var text = Run("worker fetch\nk1\nworker count\nworker pause\nworker tick\nworker plain\n");

        Assert.Contains("got k1", text);
        Assert.Contains("42", text);
        Assert.Equal(2, text.Split("repl> ok").Length - 1);
        Assert.Contains("7", text);
    }

    [Fact]
    public void TokensAndProgress_AreSuppliedNeverPrompted()
    {
        var text = Run("worker fetch\nk1\nworker work\n");

        Assert.DoesNotContain("ct (", text);
        Assert.DoesNotContain("progress (", text);
        Assert.Contains("key (string): ", text);
    }

    [Fact]
    public void ProgressLines_PrintAsTheyAreReported_BeforeTheResult()
    {
        var text = Run("worker work\n");

        Assert.True(text.IndexOf("progress: step one") < text.IndexOf("progress: step two"));
        Assert.True(text.IndexOf("progress: step two") < text.LastIndexOf("2"));
    }

    [Fact]
    public void AsyncSequences_AreStreamedItemByItem_WithNoTrailingOk()
    {
        var text = Run("worker stream\n3\n");

        Assert.Contains("10", text);
        Assert.Contains("20", text);
        Assert.Contains("30", text);
        Assert.DoesNotContain("repl> ok", text);
    }

    [Fact]
    public void AsyncFailures_AreUnwrapped_NotAggregateExceptions_AndTheSessionContinues()
    {
        var text = Run("worker boom\nworker late\nworker plain\n");

        Assert.Contains("error: InvalidOperationException: async boom", text);
        Assert.Contains("error: InvalidOperationException: late boom", text);
        Assert.DoesNotContain("AggregateException", text);
        Assert.Contains("7", text);
    }

    [Fact]
    public void ACancellationThatIsNotTheSessions_IsAnError_NotACosmeticCancelled()
    {
        var text = Run("worker giveup\nworker plain\n");

        Assert.Contains("error: TaskCanceledException", text);
        Assert.DoesNotContain("repl> cancelled", text);
        Assert.Contains("7", text);
    }

    // ---- the pieces ----

    [Fact]
    public async Task AsyncResults_HandlesEveryShape()
    {
        var items = new List<object?>();
        static async IAsyncEnumerable<string> Words() { await Task.Yield(); yield return "a"; yield return "b"; }
        static async ValueTask<int> Seven() { await Task.Yield(); return 7; }

        Assert.Equal(7, AsyncResults.Await(Seven(), items.Add, default).Value);
        Assert.Equal("x", AsyncResults.Await(Task.FromResult("x"), items.Add, default).Value);
        Assert.Null(AsyncResults.Await(Task.CompletedTask, items.Add, default).Value);
        Assert.Null(AsyncResults.Await(new ValueTask(), items.Add, default).Value);
        Assert.Equal(5, AsyncResults.Await(5, items.Add, default).Value);
        var streamed = AsyncResults.Await(Words(), items.Add, default);
        Assert.True(streamed.Streamed);
        Assert.Equal(new object?[] { "a", "b" }, items);
        await Task.CompletedTask;
    }

    [Theory]
    [InlineData("hex", "abcd\n")]
    [InlineData("base64", "Zm9v\n")]
    [InlineData("base64url", "Zm9v\n")]
    public void ATrailingNewline_IsRejectedNotThrown(string spec, string text) =>
        Assert.Single(Encodings.Validate(EncodingSpec.Parse(spec), text));

    [Fact]
    public void ATaskThatIgnoresItsCancelledToken_IsStillWaitedFor_NeverAbandoned()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var finished = false;
        var stubborn = Task.Run(() => { Thread.Sleep(300); finished = true; return 5; });

        var outcome = AsyncResults.Await(stubborn, _ => { }, cts.Token);

        Assert.True(finished);
        Assert.Equal(5, outcome.Value);
    }

    [Fact]
    public void InterruptScope_AbsorbsTheFirstCtrlC_AndLetsTheSecondEndTheProcess()
    {
        using var cts = new CancellationTokenSource();
        var said = new List<string>();
        using var scope = new InterruptScope(cts, said.Add, attach: false);

        Assert.True(scope.Press());
        Assert.True(cts.IsCancellationRequested);
        Assert.False(scope.Press());
        Assert.Equal(new[] { "(cancelling; press Ctrl-C again to quit)" }, said);
    }

    // ---- through the graph, the generator and both dispatchers ----

    [Fact]
    public void AsyncVerbs_AreFlowTargetsLikeAnyOther_BecauseTheGraphSeesThroughTask()
    {
        var graph = TestCompiler.Reflect(Dll("Graph"), "As");
        var worker = graph.NodeByName("Worker")!;

        Assert.Equal("Task<string>", worker.Verbs.Single(v => v.Name == "Fetch").ReturnType);
        Assert.Equal("IAsyncEnumerable<int>", worker.Verbs.Single(v => v.Name == "Stream").ReturnType);
        Assert.Equal("Work(IProgress<string>,CancellationToken)", worker.Verbs.Single(v => v.Name == "Work").Signature);
        Assert.Empty(RuleEngine.Run(graph, disabled: BuiltInRules.PolicyCodes));
    }

    [Fact]
    public void BothDispatchers_ReturnTheAwaitableAsIs_ForTheSessionToAwait()
    {
        var graph = TestCompiler.Reflect(Dll("Disp"), "As");
        var files = CodeGenerator.Generate(GrammarFromGraphBuilder.Build(graph), "As", GenerateParts.Dispatcher).Select(f => (f.Name, f.Content)).Append(("Src.cs", Source));
        var asm = Assembly.LoadFrom(TestCompiler.Compile(_dir, $"Both{Guid.NewGuid():N}", files));
        var worker = Activator.CreateInstance(asm.GetType("As.Worker")!);
        var generated = (IReplDispatcher)Activator.CreateInstance(asm.GetType("As.ReplDispatcher")!)!;
        var reflection = new ReflectionDispatcher(new RuntimeModel(asm, graph));

        new[] { generated, reflection }.ToList().ForEach(d =>
        {
            Assert.Equal("got k", AsyncResults.Await(d.Invoke("Worker", "Fetch(string,CancellationToken)", worker, ["k", CancellationToken.None]).Value, _ => { }, default).Value);
            Assert.Equal(42, AsyncResults.Await(d.Invoke("Worker", "Count(CancellationToken)", worker, [CancellationToken.None]).Value, _ => { }, default).Value);
        });
    }

    [Fact]
    public void ARule_CanRequireATokenOfAsyncVerbs_AndDoesNotTouchSyncOnes()
    {
        const string rule = """{ "rules": [ { "id": "async", "code": "ORG900", "kind": "require-param", "returnsMatch": "^(Task|ValueTask|IAsyncEnumerable)\\b", "paramType": "CancellationToken" } ] }""";
        var graph = GrammarGraphBuilder.Build(GrammaticalFile.Deserialize("""
        { "nouns": ["W"], "verbs": [
          { "name": "NoToken", "on": "W", "outputs": [ { "name": "r", "type": "Task<int>", "returns": true } ] },
          { "name": "Stream", "on": "W", "outputs": [ { "name": "r", "type": "IAsyncEnumerable<int>", "returns": true } ] },
          { "name": "WithToken", "on": "W", "inputs": [ { "name": "c", "type": "CancellationToken" } ], "outputs": [ { "name": "r", "type": "ValueTask<int>", "returns": true } ] },
          { "name": "Sync", "on": "W", "outputs": [ { "name": "r", "type": "int", "returns": true } ] } ] }
        """));

        var messages = RuleSet.Default.With(JsonRules.Parse(rule).ToArray()).Run(new RuleContext(graph, graph, null)).Where(v => v.Code == "ORG900").Select(v => v.Message).ToArray();

        Assert.Equal(new[] { "W.NoToken(): returns Task<int> but takes no CancellationToken", "W.Stream(): returns IAsyncEnumerable<int> but takes no CancellationToken" }, messages);
        Assert.Contains("\"returnsMatch\" is not a valid", Assert.Throws<RuleConfigurationException>(() => JsonRules.Parse("""{ "rules": [ { "id": "a", "code": "A1", "kind": "require-param", "returnsMatch": "(", "paramType": "X" } ] }""")).Errors.Single());
    }

    [Fact]
    public void TheAsyncCancellationPolicy_IsBuiltIn() =>
        Assert.Contains(RuleSet.Default.Rules, r => r.Id == "async-cancellation");
}
