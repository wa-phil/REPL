using System.Diagnostics;

namespace REPL.Tests;

/// <summary>Runs a process with stdin supplied (and always closed), both streams drained concurrently, and a hard kill on timeout.</summary>
public static class ProcessRunner
{
    public static (int Code, string Out, string Err) Run(string fileName, IEnumerable<string> args, string? stdin = null, string? workingDirectory = null, int timeoutMs = 120_000)
    {
        var info = new ProcessStartInfo(fileName)
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            WorkingDirectory = workingDirectory ?? Environment.CurrentDirectory,
        };
        args.ToList().ForEach(info.ArgumentList.Add);
        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (stdin is not null) process.StandardInput.Write(stdin);
        process.StandardInput.Close();
        if (!process.WaitForExit(timeoutMs))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"{fileName} {string.Join(' ', args)} did not exit within {timeoutMs} ms\n{output.Result}\n{error.Result}");
        }
        return (process.ExitCode, output.Result, error.Result);
    }

    public static (int Code, string Out, string Err) Dotnet(IEnumerable<string> args, string? stdin = null, string? workingDirectory = null, int timeoutMs = 120_000) =>
        Run("dotnet", args, stdin, workingDirectory, timeoutMs);
}
