using System.Text.Json;

namespace CommandsMD;

public partial class Catalog
{
    internal static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="JsonException">The file is not a commands.json.</exception>
    public static partial CommandCatalog Load(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException($"commands.json not found: {path}", path);
        return Parse(File.ReadAllText(path), path);
    }

    /// <summary>Describes the program in <paramref name="assembly"/> by running its own describer (see <see cref="AssemblyReflector"/>).</summary>
    /// <exception cref="InvalidOperationException">The assembly is not a describable program.</exception>
    public static partial CommandCatalog Reflect(string assembly) => Parse(AssemblyReflector.DescribeJson(assembly), assembly);

    private static CommandCatalog Parse(string json, string origin)
    {
        var catalog = JsonSerializer.Deserialize<CommandCatalog>(json, Options) ?? throw new JsonException($"{origin} is empty");
        return string.IsNullOrWhiteSpace(catalog.Program) || catalog.Modes is null || catalog.Options is null
            ? throw new JsonException($"{origin} is not a commands.json: it needs at least \"program\", \"modes\" and \"options\"")
            : catalog;
    }
}
