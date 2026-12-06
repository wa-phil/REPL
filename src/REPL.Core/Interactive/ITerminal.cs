namespace REPL.Core;

/// <summary>The minimal terminal surface the UI needs; ANSI output only ever moves the cursor relatively.</summary>
public interface ITerminal
{
    int Width { get; }
    int Height { get; }
    ConsoleKeyInfo ReadKey();
    void Write(string text);
}

/// <summary>The real console. Size is clamped because a fresh pseudo-terminal can report 0x0.</summary>
public sealed class ConsoleTerminal : ITerminal
{
    /// <summary>Ctrl-C is delivered as a key (so it can cancel the current line) instead of raising SIGINT and killing the session.</summary>
    public ConsoleTerminal()
    {
        try { Console.TreatControlCAsInput = true; }
        catch (IOException) { /* not a real terminal; keys will not arrive anyway */ }
    }

    public int Width => Math.Max(20, Safe(() => Console.WindowWidth, 80));
    public int Height => Math.Max(5, Safe(() => Console.WindowHeight, 24));

    public ConsoleKeyInfo ReadKey() => Console.ReadKey(intercept: true);

    public void Write(string text)
    {
        Console.Out.Write(text);
        Console.Out.Flush();
    }

    private static int Safe(Func<int> read, int fallback)
    {
        try { return read(); }
        catch (IOException) { return fallback; }
    }
}
