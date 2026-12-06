using System.Text.Json;

namespace CommandsJsonToMarkdown;

public partial class Catalog
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="JsonException">The file is not a commands.json.</exception>
    public static partial CommandCatalog Load(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException($"commands.json not found: {path}", path);
        var catalog = JsonSerializer.Deserialize<CommandCatalog>(File.ReadAllText(path), Options)
            ?? throw new JsonException($"{path} is empty");
        return string.IsNullOrWhiteSpace(catalog.Program) || catalog.Modes is null || catalog.Options is null
            ? throw new JsonException($"{path} is not a commands.json: it needs at least \"program\", \"modes\" and \"options\"")
            : catalog;
    }
}
