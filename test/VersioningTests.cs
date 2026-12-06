using System.Diagnostics;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace REPL.Tests;

/// <summary>One version for everything: MAJOR.MINOR from the latest vMAJOR.MINOR tag, commits since it as the third part, the commit SHA as metadata; packages and binaries agree.</summary>
[Collection("ReleaseBuilds")]
public sealed class VersioningTests(ConsumerBuildFixture fixture) : IClassFixture<ConsumerBuildFixture>
{
    private static string Git(params string[] args) => ProcessRunner.Run("git", args, workingDirectory: ConsumerBuildFixture.RepoRoot).Out.Trim();

    private static (string Version, string Sha) Expected()
    {
        var m = Regex.Match(Git("describe", "--tags", "--long", "--match", "v[0-9]*.[0-9]*"), @"^v(\d+)\.(\d+)-(\d+)-g[0-9a-f]+$");
        return (m.Success ? $"{m.Groups[1].Value}.{m.Groups[2].Value}.{m.Groups[3].Value}" : "0.0.0", Git("rev-parse", "HEAD"));
    }

    private static string Product(string dll) => FileVersionInfo.GetVersionInfo(dll).ProductVersion!;

    [Fact]
    public void EveryBinaryAndPackage_CarriesTheGitVersionAndCommit()
    {
        var (version, sha) = Expected();
        var release = Path.Combine(ConsumerBuildFixture.RepoRoot, "src", "bin", "Release", "net10.0");
        var tools = Path.Combine(ConsumerBuildFixture.RepoRoot, "tools", "CommandsMD", "bin", "Release", "net10.0");

        Assert.Equal($"{version}+{sha}", Product(Path.Combine(release, "REPL.dll")));
        Assert.Equal($"{version}+{sha}", Product(Path.Combine(release, "REPL.Attributes.dll")));
        Assert.Equal($"{version}+{sha}", Product(Path.Combine(tools, "CommandsMD.dll")));
        Assert.Equal(new[] { $"REPL.SDK.{version}.nupkg" }, Directory.GetFiles(fixture.Feed, "REPL.SDK.*.nupkg").Select(Path.GetFileName));
        Assert.Contains($"REPL {version}+{sha}", ProcessRunner.Dotnet([Path.Combine(release, "REPL.dll"), "--version"]).Out);
    }

    [Fact]
    public void ThePackage_BundlesCommandsMD_AndTheMonoOptionsSources()
    {
        using var zip = ZipFile.OpenRead(Directory.GetFiles(fixture.Feed, "REPL.SDK.*.nupkg").Single());
        var names = zip.Entries.Select(e => e.FullName).ToArray();

        Assert.Contains("tools/commandsmd/CommandsMD.dll", names);
        Assert.Contains("src/MonoOptions/Mono.Options.cs", names);
        Assert.Contains("src/MonoOptions/OptionSetDescriber.cs", names);
        Assert.Contains("build/REPL.SDK.targets", names);
    }

    [Fact]
    public void BothToolPackages_InstallAsDotnetTools_AndReportTheVersion()
    {
        var (version, sha) = Expected();
        var toolPath = Path.Combine(fixture.Root, "dotnet-tools");
        ConsumerBuildFixture.Run(ConsumerBuildFixture.RepoRoot, "pack", Path.Combine(ConsumerBuildFixture.RepoRoot, "src", "REPL.csproj"), "-c", "Release", "-o", fixture.Feed);
        ConsumerBuildFixture.Run(ConsumerBuildFixture.RepoRoot, "pack", Path.Combine(ConsumerBuildFixture.RepoRoot, "tools", "CommandsMD", "CommandsMD.csproj"), "-c", "Release", "-o", fixture.Feed);

        var repl = ConsumerBuildFixture.Run(fixture.Root, "tool", "install", "REPL.Tool", "--tool-path", toolPath, "--add-source", fixture.Feed, "--version", version);
        var md = ConsumerBuildFixture.Run(fixture.Root, "tool", "install", "CommandsMD", "--tool-path", toolPath, "--add-source", fixture.Feed, "--version", version);

        Assert.True(repl.Code == 0 && md.Code == 0, repl.Output + md.Output);
        Assert.Contains($"REPL {version}+{sha}", ProcessRunner.Run(Path.Combine(toolPath, "repl"), ["--version"]).Out);
        Assert.Contains($"CommandsMD {version}+{sha}", ProcessRunner.Run(Path.Combine(toolPath, "commandsmd"), ["--version"]).Out);
    }

    // The spike made permanent: CommandsMD, copied out of the repository, builds from the package alone (REPL.SDK plus the bundled Mono.Options).
    [Fact]
    public void CommandsMD_BuildsOutsideTheRepository_AgainstOnlyThePackedFeed_AndDescribesREPLIdentically()
    {
        var dir = Path.Combine(fixture.Root, "outside", "CommandsMD");
        var source = Path.Combine(ConsumerBuildFixture.RepoRoot, "tools", "CommandsMD");
        Directory.CreateDirectory(dir);
        Directory.GetFiles(source, "*", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")).ToList().ForEach(f =>
        {
            var target = Path.Combine(dir, Path.GetRelativePath(source, f));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(f, target);
        });
        var project = Path.Combine(dir, "CommandsMD.csproj");
        var rewritten = Regex.Replace(Regex.Replace(File.ReadAllText(project), @"\s*<Compile Include=""\.\.\\\.\.\\MonoOptions[^>]*/>", ""), @"<ProjectReference[^>]*/>", """<PackageReference Include="REPL.SDK" Version="*" />""")
            .Replace("<PackAsTool>", "<ReplMonoOptions>true</ReplMonoOptions><PackAsTool>");
        File.WriteAllText(project, rewritten);
        File.WriteAllText(Path.Combine(dir, "nuget.config"), $"""<configuration><packageSources><clear /><add key="feed" value="{fixture.Feed}" /></packageSources></configuration>""");

        var build = ConsumerBuildFixture.Run(dir, "build", "-p:RestorePackagesPath=" + Path.Combine(fixture.Root, "pkgs"));
        Assert.True(build.Code == 0, build.Output);
        var page = ProcessRunner.Dotnet([Path.Combine(dir, "bin", "Debug", "net10.0", "CommandsMD.dll"), "--assembly", Path.Combine(ConsumerBuildFixture.RepoRoot, "src", "bin", "Release", "net10.0", "REPL.dll")]);

        Assert.Equal(File.ReadAllText(Path.Combine(ConsumerBuildFixture.RepoRoot, "commands.md")).ReplaceLineEndings(), page.Out.ReplaceLineEndings());
    }
}

