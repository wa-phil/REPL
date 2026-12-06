using REPL.Core;

namespace REPL.Tests;

/// <summary>`REPL interactive` as a real process: piped stdin (plain fallback) and a pseudo-terminal (raw keys).</summary>
public sealed class InteractiveCliTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("repl-icli").FullName;
    private static readonly string Repl = Path.Combine(AppContext.BaseDirectory, "REPL.dll");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private const string Shop = """
    using REPL.Attributes;
    namespace Shop;
    [Node] public enum Size { Small, Large }
    [Node, StateSingleton] public sealed class Desk { [Verb] public static string Hello(string name) => $"hello {name}"; [Verb] public int Count() => 7; [Verb] public string Pick(Size s) => $"picked:{s}"; }
    """;

    private string Compile() => TestCompiler.Compile(_dir, "ShopCli", Shop);

    [Fact]
    public void PipedStdin_RunsACommandAndExitsCleanly()
    {
        var (code, output, error) = ProcessRunner.Dotnet([Repl, "interactive", "--assembly", Compile(), "--namespace", "Shop"], "desk hello\nBob\nquit\n");

        Assert.Equal(0, code);
        Assert.Contains("hello Bob", output);
        Assert.Equal("", error);
    }

    [Fact]
    public void PipedStdin_EndOfInputEndsTheSession()
    {
        var (code, output, _) = ProcessRunner.Dotnet([Repl, "interactive", "--assembly", Compile()], "desk count\n");

        Assert.Equal(0, code);
        Assert.Contains("7", output);
    }

    [Fact]
    public void History_PersistsAcrossSessions()
    {
        var history = Path.Combine(_dir, "hist");
        var args = new[] { Repl, "interactive", "--assembly", Compile(), "--history", history };

        ProcessRunner.Dotnet(args, "desk count\nhelp\n");

        Assert.Equal(new[] { "desk count", "help" }, File.ReadAllLines(history));
    }

    [Fact]
    public void MissingAssembly_ExitsTwo() =>
        Assert.Equal(2, ProcessRunner.Dotnet([Repl, "interactive", "--assembly", Path.Combine(_dir, "nope.dll")], "").Code);

    private const string PtyScript = """
    import os, pty, sys, select, time, fcntl, termios, struct, subprocess
    master, slave = pty.openpty()
    fcntl.ioctl(slave, termios.TIOCSWINSZ, struct.pack("HHHH", 30, 100, 0, 0))
    p = subprocess.Popen(sys.argv[1:], stdin=slave, stdout=slave, stderr=slave, env=dict(os.environ, TERM="xterm"), close_fds=True)
    os.close(slave)
    buf = b""
    def wait_for(pattern, count=1, timeout=30):
        global buf
        end = time.time() + timeout
        while time.time() < end:
            if buf.count(pattern) >= count: return True
            r, _, _ = select.select([master], [], [], 0.2)
            if r:
                try: data = os.read(master, 4096)
                except OSError: return buf.count(pattern) >= count
                if not data: return buf.count(pattern) >= count
                buf += data
        return False
    def send(data, pause=0.3):
        os.write(master, data)
        time.sleep(pause)
    ok = wait_for(b"repl> ")
    time.sleep(0.8)                        # let the app switch the terminal to raw mode
    send(b"his\t")                         # Tab completes to "history " (unique)
    send(b"\r")
    ok = ok and wait_for(b"   1  history")
    send(b"\x1b[A")                        # Up recalls "history "
    send(b"\r")
    ok = ok and wait_for(b"   1  history", 2)
    send(b"histx\x7fory\r")                # Backspace (0x7f) removes the x
    ok = ok and wait_for(b"   1  history", 3)
    send(b"abc\x03")                       # Ctrl-C cancels the line and the session survives
    ok = ok and wait_for(b"^C")
    send(b"pick\r")                        # an enum parameter opens a real menu
    ok = ok and wait_for(b"filter:")
    send(b"\x1b[B")                        # Down
    send(b"\r")                            # Enter accepts Large
    ok = ok and wait_for(b"picked:Large")
    send(b"pick\r")
    ok = ok and wait_for(b"filter:", 2)
    send(b"\x1b", 1.0)                     # Esc cancels the menu (and so the command)
    ok = ok and wait_for(b"cancelled")
    os.write(master, b"quit\r")
    try: code = p.wait(timeout=20)
    except subprocess.TimeoutExpired:
        p.kill(); code = -9; ok = False
    sys.stdout.write(buf.decode("utf-8", "replace"))
    sys.exit(0 if ok and code == 0 else 1)
    """;

    [UnixPythonFact]
    public void PseudoTerminal_TabHistoryBackspaceCtrlCAndMenusWorkWithRawKeys()
    {
        var script = Path.Combine(_dir, "pty_smoke.py");
        File.WriteAllText(script, PtyScript);

        var (code, output, error) = ProcessRunner.Run("python3", ["-I", script, "dotnet", Repl, "interactive", "--assembly", Compile(), "--namespace", "Shop"], timeoutMs: 120_000);

        Assert.True(code == 0, output + error);
        Assert.Contains("picked:Large", output);
        Assert.Contains("cancelled", output);
        Assert.Contains("^C", output);
    }
}
