using System.Text.RegularExpressions;

namespace REPL.Tests;

/// <summary>Enforces docs/conventions.md on production code under src/ (vendored Mono.Options is outside src/).</summary>
public sealed class ConventionTests
{
    private static readonly string Src = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "src"));

    private static IEnumerable<(string Name, string[] Lines)> SourceFiles() =>
        Directory.GetFiles(Src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") &&
                        !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Select(f => (Path.GetRelativePath(Src, f), File.ReadAllLines(f)));

    private static bool IsComment(string line) => line.TrimStart().StartsWith("//");

    [Fact]
    public void SourceFilesAreFound() => Assert.True(SourceFiles().Count() > 20);

    [Fact]
    public void NoLoopStatements() =>
        Assert.Empty(SourceFiles().SelectMany(f => f.Lines
            .Where(l => !IsComment(l) && Regex.IsMatch(l, @"\b(for|foreach|while)\s*\("))
            .Select(l => $"{f.Name}: {l.Trim()}")));

    [Fact]
    public void NoFileExceeds2000Lines() =>
        Assert.Empty(SourceFiles().Where(f => f.Lines.Length > 2000).Select(f => f.Name));

    [Fact]
    public void CommentsStayWithinTenPercent_OnMeaningfulModules() =>
        Assert.Empty(SourceFiles()
            .Select(f => (f.Name, Code: f.Lines.Count(l => !IsComment(l) && l.Trim().Length > 0), Comments: f.Lines.Count(IsComment)))
            .Where(f => f.Code >= 60 && f.Comments * 10 > f.Code)
            .Select(f => $"{f.Name}: {f.Comments} comment lines over {f.Code} code lines"));
}
