namespace REPL.Core;

/// <summary>A grammar failed semantic validation; <see cref="Errors"/> lists every violation.</summary>
public sealed class GrammarException(IReadOnlyList<string> errors)
    : Exception("Invalid grammar:" + Environment.NewLine + string.Join(Environment.NewLine, errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}
