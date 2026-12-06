namespace REPL.Tests;

/// <summary>
/// Step 3 walking skeleton: pack the SDK, restore it into a real consumer project from a local feed,
/// and check that a rule violation fails <c>dotnet build</c> while the clean consumer passes.
/// </summary>
public sealed class ConsumerBuildFixture : IDisposable
{
    public string Feed => Path.Combine(Root, "feed");
    public string Root { get; } = Directory.CreateTempSubdirectory("repl-consumer").FullName;
    public static string RepoRoot { get; } = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));

    public ConsumerBuildFixture()
    {
        var pack = Run(RepoRoot, "pack", Path.Combine(RepoRoot, "src", "REPL.SDK", "REPL.SDK.csproj"), "-c", "Release", "-o", Path.Combine(Root, "feed"));
        if (pack.Code != 0) throw new InvalidOperationException("dotnet pack failed:" + Environment.NewLine + pack.Output);
    }

    public (int Code, string Output) BuildConsumer(bool broken, string? spec = null, params string[] properties)
    {
        var tag = properties.Length == 0 ? "" : "-" + string.Concat(properties.Select(p => p.GetHashCode().ToString("x")));
        var dir = Path.Combine(Root, (broken ? "broken" : spec is null ? "clean" : Path.GetFileNameWithoutExtension(spec)) + tag);
        CopyDirectory(Path.Combine(RepoRoot, "samples", "Consumer"), dir);
        File.WriteAllText(Path.Combine(dir, "nuget.config"),
            $"""<configuration><packageSources><clear /><add key="local" value="{Path.Combine(Root, "feed")}" /></packageSources></configuration>""");
        var grammar = spec is null ? "" : Path.Combine(dir, "spec", spec);
        return Run(dir, ["build", "-p:RestorePackagesPath=" + Path.Combine(Root, "pkgs"), $"-p:Broken={broken.ToString().ToLowerInvariant()}", $"-p:ReplGrammar={grammar}", .. properties]);
    }

    /// <summary>Builds the rule-plugin sample from the packed feed and returns its dll path.</summary>
    public (int Code, string Output, string Dll) BuildPlugin()
    {
        var dir = Path.Combine(Root, "plugin");
        CopyDirectory(Path.Combine(RepoRoot, "samples", "RulePlugin"), dir);
        File.WriteAllText(Path.Combine(dir, "nuget.config"),
            $"""<configuration><packageSources><clear /><add key="local" value="{Path.Combine(Root, "feed")}" /></packageSources></configuration>""");
        var (code, output) = Run(dir, "build", "-p:RestorePackagesPath=" + Path.Combine(Root, "pkgs"));
        return (code, output, Path.Combine(dir, "bin", "Debug", "net10.0", "RulePlugin.dll"));
    }

    private static void CopyDirectory(string from, string to)
    {
        Directory.CreateDirectory(to);
        Directory.GetFiles(from).Where(f => !f.EndsWith(".user")).ToList().ForEach(f => File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true));
        Directory.GetDirectories(from).Where(d => Path.GetFileName(d) is not ("bin" or "obj")).ToList()
            .ForEach(d => CopyDirectory(d, Path.Combine(to, Path.GetFileName(d))));
    }

    public static (int Code, string Output) Run(string workingDirectory, params string[] args)
    {
        var (code, output, error) = ProcessRunner.Dotnet(args, workingDirectory: workingDirectory, timeoutMs: 280_000);
        return (code, output + error);
    }

    public void Dispose() => Directory.Delete(Root, recursive: true);
}

[Collection("ReleaseBuilds")]
public sealed class ConsumerBuildTests(ConsumerBuildFixture fixture) : IClassFixture<ConsumerBuildFixture>
{
    [Fact]
    public void CleanConsumer_BuildsGreen()
    {
        var (code, output) = fixture.BuildConsumer(broken: false);

        Assert.True(code == 0, output);
        Assert.Contains("no violations", output);
    }

    [Fact]
    public void ConsumerWithViolation_FailsTheBuildWithReadableError()
    {
        var (code, output) = fixture.BuildConsumer(broken: true);

        Assert.NotEqual(0, code);
        Assert.Contains("error REPL0001", output);
        Assert.Contains("Service.Bad return: type 'Foo'", output);
    }

    [Fact]
    public void SpecWithImplementedFlow_BuildsGreen()
    {
        var (code, output) = fixture.BuildConsumer(broken: false, spec: "complete-flow.json");

        Assert.True(code == 0, output);
    }

    [Fact]
    public void SpecWithMissingFlowMethod_FailsTheBuildWithTheIncompleteImplementationError()
    {
        var (code, output) = fixture.BuildConsumer(broken: false, spec: "incomplete-flow.json");

        Assert.NotEqual(0, code);
        Assert.Contains("error REPL0100: flow 'signin': incomplete implementation; missing, head to tail: method Session.Close(), type Done", output);
    }

    [Fact]
    public void PackedConsumer_RunsThroughInteractiveWithPipedStdin()
    {
        Assert.Equal(0, fixture.BuildConsumer(broken: false).Code);
        var dll = Path.Combine(fixture.Root, "clean", "bin", "Debug", "net10.0", "Consumer.dll");

        var (code, output, error) = ProcessRunner.Dotnet(
            [Path.Combine(AppContext.BaseDirectory, "REPL.dll"), "interactive", "--assembly", dll],
            "account login\nann\nsecret\nquit\n");

        Assert.True(code == 0, output + error);
        Assert.True(output.Contains("credentials (Credentials):") && output.Contains("User (string)") && output.Contains("Session"), output);
    }

    [Fact]
    public void PackedRulePlugin_CompilesAgainstOnlyTheSdk_AndFailsAConsumersBuildWithItsOwnCode()
    {
        var plugin = fixture.BuildPlugin();
        Assert.True(plugin.Code == 0, plugin.Output);

        var failing = fixture.BuildConsumer(broken: false, null, $"-p:ReplRules={plugin.Dll}");
        Assert.NotEqual(0, failing.Code);
        Assert.Contains("error ORG200: Account has 3 verbs; at most 2 allowed", failing.Output);

        var disabled = fixture.BuildConsumer(broken: false, null, $"-p:ReplRules={plugin.Dll}", "-p:ReplDisable=ORG200");
        Assert.True(disabled.Code == 0, disabled.Output);
        Assert.Contains("disabled ORG200", disabled.Output);
    }
}
