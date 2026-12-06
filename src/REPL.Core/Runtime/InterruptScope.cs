namespace REPL.Core;

/// <summary>
/// While a cancellable verb runs, the first Ctrl-C asks it to stop (its CancellationToken is cancelled) and the session carries on; a second Ctrl-C
/// ends the process as usual, for a verb that ignores its token.
/// </summary>
public sealed class InterruptScope : IDisposable
{
    private readonly CancellationTokenSource _cts;
    private readonly Action<string> _say;
    private readonly ConsoleCancelEventHandler _handler;
    private int _presses;

    /// <param name="attach">Subscribe to the console's Ctrl-C; tests pass false and call <see cref="Press"/>.</param>
    public InterruptScope(CancellationTokenSource cts, Action<string> say, bool attach = true)
    {
        _cts = cts;
        _say = say;
        _handler = (_, e) => e.Cancel = Press();
        if (attach) Console.CancelKeyPress += _handler;
    }

    /// <summary>One interrupt; true when it was absorbed (the first), false when the process should end.</summary>
    public bool Press()
    {
        if (Interlocked.Increment(ref _presses) != 1) return false;
        _cts.Cancel();
        _say("(cancelling; press Ctrl-C again to quit)");
        return true;
    }

    public void Dispose() => Console.CancelKeyPress -= _handler;
}

/// <summary>An <see cref="IProgress{T}"/> that reports on the calling thread at once (Progress&lt;T&gt; posts later, so lines could appear after the command ends).</summary>
public sealed class SyncProgress<T>(Action<object?> sink) : IProgress<T>
{
    public void Report(T value) => sink(value);
}
