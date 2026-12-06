namespace REPL.Core;

/// <summary>The one iteration primitive for event loops, so production code stays loop-statement free.</summary>
public static class Loop
{
    /// <summary>Applies <paramref name="step"/> to the state until <paramref name="done"/> holds, returning the final state.</summary>
    public static T Until<T>(T seed, Func<T, T> step, Func<T, bool> done)
    {
        var state = seed;
        return done(state) ? state : Enumerable.Range(0, int.MaxValue).Select(_ => state = step(state)).First(done);
    }
}
