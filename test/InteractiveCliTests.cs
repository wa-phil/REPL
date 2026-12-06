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
    [Node, StateSingleton] public sealed class Desk { [Verb] public static string Hello(string name) => $"hello {name}"; [Verb] public int Count() => 7; [Verb] public string Pick(Size s) => $"picked:{s}"; [Verb] public int Slow() { System.Threading.Thread.Sleep(60000); return 1; } [Verb] public System.Threading.Tasks.Task SlowAsync(System.Threading.CancellationToken ct) => System.Threading.Tasks.Task.Delay(60000, ct); }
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

    // ---- interactive is the default mode ----

    [Fact]
    public void BareRepl_StartsAnEmptySession_AndExitsCleanlyAtEndOfInput()
    {
        var (code, output, error) = ProcessRunner.Dotnet([Repl], "");

        Assert.Equal(0, code);
        Assert.Contains("REPL — type `help` for commands, `load` to add an assembly", output);
        Assert.Equal("", error);
    }

    [Fact]
    public void BareRepl_WithAnAssembly_RunsCommandsFromPipedInput()
    {
        var (code, output, _) = ProcessRunner.Dotnet([Repl, "--assembly", Compile(), "--namespace", "Shop"], "desk hello\nBob\n");

        Assert.Equal(0, code);
        Assert.Contains("hello Bob", output);
    }

    [Fact]
    public void BareRepl_CanLoadAssembliesFromTheFileSystem_StartingInTheWorkingDirectory()
    {
        var dll = Compile();
        var (code, output, _) = ProcessRunner.Dotnet([Repl], "load\nShopCli.dll\ndesk hello\nAnn\nassemblies\n", workingDirectory: Path.GetDirectoryName(dll));

        Assert.Equal(0, code);
        Assert.Contains("loaded ShopCli", output);
        Assert.Contains("hello Ann", output);
        Assert.Contains("ShopCli", output.Split("assemblies")[^1]);
    }

    [Theory]
    [InlineData("--grammar", "g.json", "--grammar")]
    [InlineData("--out", "x", "--out")]
    [InlineData("--disable", "REPL0001", "--disable")]
    [InlineData("--rules", "r.json", "--rules")]
    public void ModeOptionsWithoutAMode_ExitTwo_InsteadOfSilentlyStartingASession(string option, string value, string named)
    {
        var (code, _, error) = ProcessRunner.Dotnet([Repl, option, value], "");

        Assert.Equal(2, code);
        Assert.Contains($"No mode given, but {named} belong to a mode", error);
    }

    [Fact]
    public void Help_PrintsUsageThatNamesTheDefaultMode()
    {
        var (code, output, _) = ProcessRunner.Dotnet([Repl, "--help"]);

        Assert.Equal(0, code);
        Assert.Contains("interactive (default", output);
        Assert.Contains("--assembly", output);
        Assert.Equal(output, ProcessRunner.Dotnet([Repl, "help"]).Out);
    }

    [Fact]
    public void ExplicitInteractive_StillWorks_AndUnknownModesStillFail()
    {
        Assert.Equal(0, ProcessRunner.Dotnet([Repl, "interactive"], "").Code);
        Assert.Equal(2, ProcessRunner.Dotnet([Repl, "frobnicate"], "").Code);
    }

    private const string PtyLoadScript = """
    import os, pty, sys, select, time, fcntl, termios, struct, subprocess
    cwd = sys.argv[1]
    master, slave = pty.openpty()
    fcntl.ioctl(slave, termios.TIOCSWINSZ, struct.pack("HHHH", 30, 100, 0, 0))
    p = subprocess.Popen(sys.argv[2:], stdin=slave, stdout=slave, stderr=slave, cwd=cwd, env=dict(os.environ, TERM="xterm"), close_fds=True)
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
    def send(data, pause=0.4):
        os.write(master, data)
        time.sleep(pause)
    ok = wait_for(b"load` to add an assembly")
    time.sleep(0.8)
    send(b"load\r")                        # the file system becomes a menu rooted at the working directory
    ok = ok and wait_for(b"Load from")
    send(b"sub")                            # filter to the sub directory
    send(b"\r")                             # Enter descends
    ok = ok and wait_for(b"Load from", 2)
    send(b"shop")
    send(b"\r")                             # Enter loads the assembly
    ok = ok and wait_for(b"loaded ShopCli")
    send(b"desk hello\r")
    ok = ok and wait_for(b"name (string)")
    send(b"Bob\r")
    ok = ok and wait_for(b"hello Bob")
    send(b"quit\r")
    try: code = p.wait(timeout=20)
    except subprocess.TimeoutExpired:
        p.kill(); code = -9; ok = False
    sys.stdout.write(buf.decode("utf-8", "replace"))
    sys.exit(0 if ok and code == 0 else 1)
    """;

    [UnixPythonFact]
    public void PseudoTerminal_BareRepl_LoadsFromTheFileMenu_AndRunsACommand()
    {
        var dll = Compile();
        var sub = Directory.CreateDirectory(Path.Combine(_dir, "sub")).FullName;
        File.Move(dll, Path.Combine(sub, "ShopCli.dll"));
        var script = Path.Combine(_dir, "pty_load.py");
        File.WriteAllText(script, PtyLoadScript);

        var (code, output, error) = ProcessRunner.Run("python3", ["-I", script, _dir, "dotnet", Repl], timeoutMs: 120_000);

        Assert.True(code == 0, output + error);
        Assert.Contains("hello Bob", output);
    }

    private const string PtyInterruptScript = """
    import os, pty, sys, select, time, fcntl, termios, struct, subprocess
    master, slave = pty.openpty()
    fcntl.ioctl(slave, termios.TIOCSWINSZ, struct.pack("HHHH", 30, 100, 0, 0))
    p = subprocess.Popen(sys.argv[1:], stdin=slave, stdout=slave, stderr=slave, env=dict(os.environ, TERM="xterm"), close_fds=True, preexec_fn=lambda: (os.setsid(), fcntl.ioctl(0, termios.TIOCSCTTY, 0)))
    os.close(slave)
    buf = b""
    def wait_for(pattern, timeout=30):
        global buf
        end = time.time() + timeout
        while time.time() < end:
            if pattern in buf: return True
            r, _, _ = select.select([master], [], [], 0.2)
            if r:
                try: data = os.read(master, 4096)
                except OSError: return pattern in buf
                if not data: return pattern in buf
                buf += data
        return False
    ok = wait_for(b"repl> ")
    time.sleep(0.8)
    os.write(master, b"desk slow\r")      # a verb that sleeps for a minute
    time.sleep(1.5)
    started = time.time()
    os.write(master, b"\x03")             # while it runs, Ctrl-C is the ordinary interrupt
    try: code = p.wait(timeout=15)
    except subprocess.TimeoutExpired:
        p.kill(); code = None; ok = False
    sys.stdout.write(buf.decode("utf-8", "replace"))
    sys.stdout.write("\nELAPSED %.1f CODE %s\n" % (time.time() - started, code))
    sys.exit(0 if ok and code is not None and time.time() - started < 10 else 1)
    """;

    [UnixPythonFact]
    public void PseudoTerminal_CtrlC_InterruptsARunningVerb_ButOnlyCancelsTheLineWhileTyping()
    {
        var script = Path.Combine(_dir, "pty_interrupt.py");
        File.WriteAllText(script, PtyInterruptScript);

        var (code, output, error) = ProcessRunner.Run("python3", ["-I", script, "dotnet", Repl, "interactive", "--assembly", Compile(), "--namespace", "Shop"], timeoutMs: 120_000);

        Assert.True(code == 0, output + error);
    }

    private const string PtyCancelScript = """
    import os, pty, sys, select, time, fcntl, termios, struct, subprocess
    master, slave = pty.openpty()
    fcntl.ioctl(slave, termios.TIOCSWINSZ, struct.pack("HHHH", 30, 100, 0, 0))
    p = subprocess.Popen(sys.argv[1:], stdin=slave, stdout=slave, stderr=slave, env=dict(os.environ, TERM="xterm"), close_fds=True, preexec_fn=lambda: (os.setsid(), fcntl.ioctl(0, termios.TIOCSCTTY, 0)))
    os.close(slave)
    buf = b""
    def wait_for(pattern, timeout=30):
        global buf
        end = time.time() + timeout
        while time.time() < end:
            if pattern in buf: return True
            r, _, _ = select.select([master], [], [], 0.2)
            if r:
                try: data = os.read(master, 4096)
                except OSError: return pattern in buf
                if not data: return pattern in buf
                buf += data
        return False
    ok = wait_for(b"repl> ")
    time.sleep(0.8)
    os.write(master, b"desk slowasync\r")   # an async verb that takes a CancellationToken and waits a minute
    time.sleep(1.5)
    started = time.time()
    os.write(master, b"\x03")                # Ctrl-C: asks the verb to stop; the session must survive
    ok = ok and wait_for(b"(cancelling; press Ctrl-C again to quit)")
    ok = ok and wait_for(b"cancelled")
    time.sleep(0.5)
    os.write(master, b"desk hello\r")         # still alive and answering
    ok = ok and wait_for(b"name (string)")
    os.write(master, b"Zed\r")
    ok = ok and wait_for(b"hello Zed")
    os.write(master, b"quit\r")
    try: code = p.wait(timeout=15)
    except subprocess.TimeoutExpired:
        p.kill(); code = None; ok = False
    sys.stdout.write(buf.decode("utf-8", "replace"))
    sys.stdout.write("\nELAPSED %.1f CODE %s\n" % (time.time() - started, code))
    sys.exit(0 if ok and code == 0 and time.time() - started < 20 else 1)
    """;

    [UnixPythonFact]
    public void PseudoTerminal_CtrlC_CancelsAnAsyncVerbThatTakesAToken_AndTheSessionLivesOn()
    {
        var script = Path.Combine(_dir, "pty_cancel.py");
        File.WriteAllText(script, PtyCancelScript);

        var (code, output, error) = ProcessRunner.Run("python3", ["-I", script, "dotnet", Repl, "interactive", "--assembly", Compile(), "--namespace", "Shop"], timeoutMs: 120_000);

        Assert.True(code == 0, output + error);
        Assert.Contains("cancelled", output);
    }
}
