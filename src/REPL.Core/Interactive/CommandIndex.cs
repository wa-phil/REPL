namespace REPL.Core;

public sealed record CommandEntry(TypeGraphNode Node, TypeGraphVerb Verb, string Source = "")
{
    /// <summary>The verb name followed by its aliases: every word that selects this verb.</summary>
    public IEnumerable<string> Names => Verb.Aliases.Prepend(Verb.Name);

    public override string ToString() => $"{Node.Name} {Verb.Signature}";
}

/// <summary>
/// The verbs the user can type, resolved from words (case-insensitive, aliases included) as `type verb` or a bare `verb`,
/// across every loaded program (each entry remembers which one it came from).
/// </summary>
public sealed class CommandIndex(IEnumerable<(string Source, TypeGraph Graph)> programs)
{
    public CommandIndex(TypeGraph graph) : this([("", graph)]) { }

    public IReadOnlyList<CommandEntry> Entries { get; } =
        programs.SelectMany(p => p.Graph.Nodes.Where(n => n.Kind != TypeGraphKind.Enum)
            .SelectMany(n => n.Verbs.Select(v => new CommandEntry(n, v, p.Source)))).ToArray();

    public IEnumerable<string> TypeNames => Entries.Select(e => e.Node.Name).Distinct().OrderBy(n => n, StringComparer.OrdinalIgnoreCase);

    public IEnumerable<string> VerbNames(string? type = null) =>
        Entries.Where(e => type is null || e.Node.Name.Equals(type, StringComparison.OrdinalIgnoreCase))
            .SelectMany(e => e.Names).Distinct().OrderBy(n => n, StringComparer.OrdinalIgnoreCase);

    public bool IsType(string word) => Entries.Any(e => e.Node.Name.Equals(word, StringComparison.OrdinalIgnoreCase));

    /// <summary>Every entry named <paramref name="verb"/>, restricted to <paramref name="type"/> when given.</summary>
    public IReadOnlyList<CommandEntry> Find(string? type, string verb) =>
        Entries.Where(e => (type is null || e.Node.Name.Equals(type, StringComparison.OrdinalIgnoreCase)) &&
                           e.Names.Any(n => n.Equals(verb, StringComparison.OrdinalIgnoreCase))).ToArray();
}
