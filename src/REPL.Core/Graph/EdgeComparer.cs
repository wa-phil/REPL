namespace REPL.Core;

/// <summary>The single canonical edge order (role, verb, target), used in memory and on the wire.</summary>
internal sealed class EdgeComparer : IComparer<TypeGraphEdge>
{
    public static readonly EdgeComparer Ordinal = new();

    public int Compare(TypeGraphEdge? x, TypeGraphEdge? y) =>
        (x, y) switch
        {
            (null, null) => 0,
            (null, _) => -1,
            (_, null) => 1,
            _ => new[]
            {
                string.CompareOrdinal(x.Role.ToString(), y.Role.ToString()),
                string.CompareOrdinal(x.Verb, y.Verb),
                string.CompareOrdinal(x.Target, y.Target),
            }.FirstOrDefault(c => c != 0),
        };
}
