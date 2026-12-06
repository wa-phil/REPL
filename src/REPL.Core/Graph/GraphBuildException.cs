namespace REPL.Core;

/// <summary>The implementation cannot be represented as a graph (ambiguous node names, orphan flow attributes, ...).</summary>
public sealed class GraphBuildException(IReadOnlyList<string> errors)
    : Exception("Cannot build the type graph:" + Environment.NewLine + string.Join(Environment.NewLine, errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}
