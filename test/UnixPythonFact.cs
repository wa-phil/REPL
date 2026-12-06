using System.Diagnostics;

namespace REPL.Tests;

/// <summary>A fact that is reported as skipped (never silently passing) unless a Unix python3 with the pty module is available.</summary>
public sealed class UnixPythonFactAttribute : FactAttribute
{
    public UnixPythonFactAttribute()
    {
        if (OperatingSystem.IsWindows()) Skip = "pseudo-terminal tests need Unix";
        else if (!HasPython()) Skip = "python3 with the pty module is not available";
    }

    private static bool HasPython()
    {
        try
        {
            var (code, _, _) = ProcessRunner.Run("python3", ["-I", "-c", "import pty, select, fcntl, termios"], timeoutMs: 20_000);
            return code == 0;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or TimeoutException) { return false; }
    }
}
