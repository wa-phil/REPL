using REPL.Core;

namespace REPL.Tests;

/// <summary>A terminal driven by a key script; reading past the end of the script fails instead of hanging.</summary>
public sealed class ScriptedTerminal(IEnumerable<ConsoleKeyInfo> keys, int width = 40, int height = 20) : ITerminal
{
    private readonly Queue<ConsoleKeyInfo> _keys = new(keys);
    public int Width { get; } = width;
    public int Height { get; } = height;
    public System.Text.StringBuilder Output { get; } = new();

    public ConsoleKeyInfo ReadKey() =>
        _keys.TryDequeue(out var key) ? key : throw new InvalidOperationException("key script exhausted");

    public void Write(string text) => Output.Append(text);
}

public static class Keys
{
    public static ConsoleKeyInfo Of(ConsoleKey key, char c = '\0') => new(c, key, false, false, false);
    public static ConsoleKeyInfo Ctrl(ConsoleKey key) => new('\0', key, false, false, true);
    public static ConsoleKeyInfo Enter => Of(ConsoleKey.Enter, '\r');
    public static ConsoleKeyInfo Esc => Of(ConsoleKey.Escape, '\u001b');
    public static ConsoleKeyInfo Up => Of(ConsoleKey.UpArrow);
    public static ConsoleKeyInfo Down => Of(ConsoleKey.DownArrow);
    public static ConsoleKeyInfo Left => Of(ConsoleKey.LeftArrow);
    public static ConsoleKeyInfo Right => Of(ConsoleKey.RightArrow);
    public static ConsoleKeyInfo Back => Of(ConsoleKey.Backspace, '\b');
    public static ConsoleKeyInfo Tab => Of(ConsoleKey.Tab, '\t');
    public static ConsoleKeyInfo Space => Of(ConsoleKey.Spacebar, ' ');

    public static IEnumerable<ConsoleKeyInfo> Text(string text) =>
        text.Select(c => new ConsoleKeyInfo(c, char.IsLetter(c) ? Enum.Parse<ConsoleKey>(char.ToUpperInvariant(c).ToString()) : ConsoleKey.NoName, char.IsUpper(c), false, false));

    public static IEnumerable<ConsoleKeyInfo> Script(params object[] parts) =>
        parts.SelectMany(p => p is string s ? Text(s) : [(ConsoleKeyInfo)p]);
}
