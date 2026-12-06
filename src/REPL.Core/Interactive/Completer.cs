namespace REPL.Core;

public sealed record CompletionSet(int WordStart, IReadOnlyList<string> Candidates);

/// <summary>Tab completion over the command vocabulary: the first word is a type, a verb or a built-in; after a type, its verbs.</summary>
public sealed class Completer(CommandIndex index, IEnumerable<string> builtins)
{
    private readonly string[] _builtins = builtins.ToArray();

    public CompletionSet Complete(string textBeforeCursor)
    {
        var wordStart = textBeforeCursor.LastIndexOf(' ') + 1;
        var word = textBeforeCursor[wordStart..];
        var previous = textBeforeCursor[..wordStart].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var pool = previous.Length switch
        {
            0 => index.TypeNames.Concat(index.VerbNames()).Concat(_builtins),
            1 when index.IsType(previous[0]) => index.VerbNames(previous[0]),
            _ => [],
        };
        return new CompletionSet(wordStart, pool.Where(c => c.StartsWith(word, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c, StringComparer.OrdinalIgnoreCase).ToArray());
    }

    /// <summary>The longest case-insensitive prefix shared by every candidate (taken from the first).</summary>
    public static string CommonPrefix(IReadOnlyList<string> candidates) =>
        candidates.Count == 0 ? "" : candidates[0][..candidates.Skip(1).Aggregate(candidates[0].Length,
            (len, c) => Enumerable.Range(0, Math.Min(len, c.Length)).TakeWhile(i => char.ToLowerInvariant(c[i]) == char.ToLowerInvariant(candidates[0][i])).Count())];
}
