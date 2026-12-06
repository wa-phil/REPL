using System.Reflection;

namespace REPL.Core;

/// <summary>
/// Loads rules from a file: a <c>.json</c> rule file, or an assembly whose public parameterless <see cref="IRule"/> classes are all used.
/// Assemblies run code inside the validating process: only load plugins you trust, and only when asked (never discovered implicitly).
/// </summary>
public static class PluginLoader
{
    /// <exception cref="RuleConfigurationException">The file is missing, malformed, or holds no rules.</exception>
    public static IReadOnlyList<IRule> Load(string path)
    {
        if (!File.Exists(path)) throw new RuleConfigurationException([$"rule file not found: {path}"]);
        return Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase)
            ? JsonRules.Parse(File.ReadAllText(path))
            : FromAssembly(Assembly.LoadFrom(Path.GetFullPath(path)), path);
    }

    private static IReadOnlyList<IRule> FromAssembly(Assembly assembly, string path)
    {
        var candidates = assembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false, IsPublic: true } && t.GetInterfaces().Any(i => i.FullName == typeof(IRule).FullName)).ToArray();
        var foreign = candidates.Where(t => !typeof(IRule).IsAssignableFrom(t)).ToArray();
        if (foreign.Length > 0) throw new RuleConfigurationException([$"{foreign[0].FullName} implements IRule from a different copy of REPL.dll; compile the plugin against the REPL.SDK you are running"]);
        var rules = candidates.Where(t => t.GetConstructor(Type.EmptyTypes) is not null).Select(t => (IRule)Activator.CreateInstance(t)!).ToArray();
        return rules.Length == 0 ? throw new RuleConfigurationException([$"{path}: no public IRule class with a parameterless constructor"]) : rules;
    }

    /// <summary>The catalog as an aligned table (id, codes, description) that wraps to <paramref name="width"/> columns.</summary>
    public static IEnumerable<string> Describe(RuleSet rules, int width = 100) =>
        TextTable.Format(rules.Rules.Select(r => new[] { r.Id, string.Join(",", r.Codes), r.Description }).ToArray(), width);
}
