namespace REPL.Core;

/// <summary>Previously entered lines, oldest first; blank lines and immediate repeats are not recorded.</summary>
public sealed class History(IEnumerable<string>? entries = null, string? path = null)
{
    private readonly List<string> _entries = (entries ?? []).ToList();

    public IReadOnlyList<string> Entries => _entries;

    public void Add(string line)
    {
        if (string.IsNullOrWhiteSpace(line) || (_entries.Count > 0 && _entries[^1] == line)) return;
        _entries.Add(line);
        if (path is not null) File.AppendAllLines(path, [line]);
    }

    public static History Load(string path) =>
        new(File.Exists(path) ? File.ReadAllLines(path).Where(l => l.Length > 0) : [], path);
}
