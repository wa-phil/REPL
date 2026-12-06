namespace REPL.Attributes;

/// <summary>The outcome of invoking a verb: its return value (null for void) and its out parameters in declared order.</summary>
public sealed record DispatchResult(object? Value, object?[] Outs);

/// <summary>
/// Invokes verbs by graph signature (<c>Login(Credentials)</c>, outs written <c>out int</c>). <c>REPL generate</c> emits a
/// compiled implementation; the tool falls back to reflection for hand-written assemblies.
/// </summary>
public interface IReplDispatcher
{
    /// <param name="target">The receiver, or null for a static verb.</param>
    /// <param name="args">Input arguments only, in declared order.</param>
    DispatchResult Invoke(string type, string signature, object? target, object?[] args);
}
