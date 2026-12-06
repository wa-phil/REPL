using System.Diagnostics;

namespace REPL.Tests;

/// <summary>
/// Smoke test: the M0 REPL executable boots and reports its version.
/// Runs the freshly built REPL.dll as a subprocess.
/// </summary>
public class SmokeTests
{
    // The test project references the exe project, so REPL.dll sits beside the test assembly.
    private static string ReplDll() => Path.Combine(AppContext.BaseDirectory, "REPL.dll");

    [Fact]
    public void Version_ProducesVersionString()
    {
        var startInfo = new ProcessStartInfo("dotnet", $"{ReplDll()} --version")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        using var process = Process.Start(startInfo);
        ArgumentNullException.ThrowIfNull(process);
        var stdout = process.StandardOutput.ReadToEnd();
        process.WaitForExit(30_000);

        Assert.Equal(0, process.ExitCode);
        Assert.Matches(@"REPL \d", stdout);
    }
}
