using System.Reflection;

namespace REPL.Core;

/// <summary>Builds a record/class instance from named values: constructor arguments by name, then remaining settable properties.</summary>
public static class RecordFactory
{
    public static object Create(Type type, IReadOnlyDictionary<string, object?> values)
    {
        var ctor = type.GetConstructors().OrderByDescending(c => c.GetParameters().Length)
            .FirstOrDefault(c => c.GetParameters().All(p => values.Keys.Contains(p.Name!, StringComparer.OrdinalIgnoreCase)));
        var args = (ctor?.GetParameters() ?? []).Select(p => Lookup(values, p.Name!)).ToArray();
        var instance = ctor is not null ? ctor.Invoke(args) : throw new InvalidOperationException($"{type.Name} has no constructor the entered fields can satisfy");
        var used = (ctor.GetParameters()).Select(p => p.Name!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        values.Where(kv => !used.Contains(kv.Key)).ToList().ForEach(kv => Set(type, instance, kv.Key, kv.Value));
        return instance;
    }

    private static object? Lookup(IReadOnlyDictionary<string, object?> values, string name) =>
        values.First(kv => kv.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;

    private static void Set(Type type, object instance, string name, object? value) =>
        type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)?.SetValue(instance, value);
}
