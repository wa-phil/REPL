using System.Diagnostics;

namespace REPL.Tests;

/// <summary>
/// Smoke test: the M0 REPL executable boots and reports its version.
/// Runs the freshly built REPL.dll as a subprocess.
/// </summary>
public class SmokeTests
{
    private static string ReplDll()
    {
        // The REPL project target framework is net10.0.
        var dll = Path.Combine(AppContext.BaseDirectory, "..", "..", "..",
            "bin", "Debug", "net10.0", "REPL.dll");
        return Path.GetFullPath(dll);
    }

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
