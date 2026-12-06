namespace REPL.Tests;

/// <summary>`dotnet new repl-app`: install the template pack from a feed (in a throwaway template hive), scaffold, and build against only that feed.</summary>
[Collection("ReleaseBuilds")]
public sealed class TemplateTests(ConsumerBuildFixture fixture) : IClassFixture<ConsumerBuildFixture>
{
    private static (int Code, string Output) New(string dir, string hive, params string[] args) =>
        ConsumerBuildFixture.Run(dir, ["new", $"--debug:custom-hive", hive, .. args]);

    [Fact]
    public void ScaffoldedProject_BuildsGreen_AgainstThePrivateFeedAlone()
    {
        var work = Directory.CreateDirectory(Path.Combine(fixture.Root, "template")).FullName;
        var hive = Path.Combine(work, "hive");
        var pack = ConsumerBuildFixture.Run(ConsumerBuildFixture.RepoRoot, "pack", Path.Combine(ConsumerBuildFixture.RepoRoot, "templates", "REPL.Templates.csproj"), "-c", "Release", "-o", fixture.Feed);
        Assert.True(pack.Code == 0, pack.Output);

        var install = New(work, hive, "install", Directory.GetFiles(fixture.Feed, "REPL.Templates.*.nupkg").Single());
        Assert.True(install.Code == 0, install.Output);
        var scaffold = New(work, hive, "repl-app", "-n", "Demo", "--feed", fixture.Feed);
        Assert.True(scaffold.Code == 0, scaffold.Output);
        var build = ConsumerBuildFixture.Run(Path.Combine(work, "Demo"), "build", "-p:RestorePackagesPath=" + Path.Combine(fixture.Root, "pkgs"));

        Assert.True(build.Code == 0, build.Output);
        Assert.Contains("no violations", build.Output);
        Assert.Contains(fixture.Feed, File.ReadAllText(Path.Combine(work, "Demo", "nuget.config")));
        Assert.Contains("REPL.SDK", File.ReadAllText(Path.Combine(work, "Demo", "AGENTS.md")));
    }

    [Fact]
    public void ThePackage_CarriesTheLicenceAndTheAgentGuide()
    {
        var nupkg = Directory.GetFiles(fixture.Feed, "REPL.SDK.*.nupkg").Single();
        using var zip = System.IO.Compression.ZipFile.OpenRead(nupkg);

        Assert.Contains(zip.Entries, e => e.FullName == "AGENTS.md");
        Assert.Contains(zip.Entries, e => e.FullName == "LICENSE.txt");
        Assert.Contains(zip.Entries, e => e.FullName == "README.md");
        Assert.Contains("MIT", new StreamReader(zip.GetEntry("REPL.SDK.nuspec")!.Open()).ReadToEnd());
    }
}
