using System.Collections;
using System.Reflection;
using System.Text.RegularExpressions;

namespace REPL.Core;

public sealed record FormResult(bool Ok, object? Value)
{
    public static readonly FormResult Cancelled = new(false, null);
}

/// <summary>What a form needs to know about the program: the graph (field constraints) and the live assembly (validator methods).</summary>
public sealed record FormContext(TypeGraph Graph, Assembly Assembly, Func<string, IReadOnlyList<string>?>? Suggest = null)
{
    public Func<object?, bool>? Validator(string spec) =>
        spec.Split('.') is [var type, var method] &&
        Assembly.GetTypes().Where(t => t.Name == type).SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .FirstOrDefault(m => m.Name == method && m.GetParameters().Length == 1) is { } found
            ? v => found.Invoke(null, [v]) is true
            : null;
}

/// <summary>
/// Reads a value of a runtime type from the user: choices for bool/enum, validated text for scalars, repeated entry for
/// collections, and a field-by-field form for records. Esc / end of input anywhere cancels the whole form.
/// </summary>
public sealed class FormRunner(IPrompter prompter, FormContext context)
{
    /// <param name="optional">The type was declared nullable (`string?`): a blank answer means none.</param>
    /// <param name="source">Where this string input's values come from (`assemblies`, `files:*.json`), when its declaration says so.</param>
    public FormResult Read(Type type, string label, TypeGraphField? field = null, bool optional = false, string? source = null) =>
        Nullable.GetUnderlyingType(type) is not null ? ReadScalar(type, label, field, optional, null)
        : type == typeof(bool) ? ReadChoice(type, label, ["True", "False"], false)
        : type.IsEnum ? ReadChoice(type, label, Enum.GetNames(type), type.IsDefined(typeof(FlagsAttribute), false))
        : IsScalar(type) ? ReadScalar(type, label, field, optional || field is { Type: var t } && t.EndsWith('?') && !type.IsValueType, type == typeof(string) ? source : null)
        : ElementType(type) is { } element ? ReadCollection(type, element, label)
        : context.Graph.NodeByName(type.Name) is { Kind: TypeGraphKind.Record } node ? ReadRecord(type, node, label)
        : Unsupported(type);

    private static bool IsScalar(Type t) => t == typeof(string) || t.IsPrimitive || HasTryParse(t);

    private static bool HasTryParse(Type t) => t == typeof(Uri) || t.GetMethod("TryParse", [typeof(string), t.MakeByRefType()]) is not null
        || t.GetMethod("TryParse", [typeof(string), typeof(IFormatProvider), t.MakeByRefType()]) is not null;

    private static Type? ElementType(Type t) =>
        t == typeof(string) ? null
        : t.IsArray ? t.GetElementType()
        : t.IsGenericType && t.GetGenericArguments().Length == 1 && typeof(IEnumerable).IsAssignableFrom(t) ? t.GetGenericArguments()[0]
        : null;

    private FormResult Unsupported(Type type)
    {
        prompter.Print($"  cannot enter a value of type {TypeNames.NameOf(type)} in a form");
        return FormResult.Cancelled;
    }

    private FormResult ReadChoice(Type type, string label, IReadOnlyList<string> items, bool multi)
    {
        var chosen = prompter.Choose($"{label} ({TypeNames.NameOf(type)})", items, multi);
        return chosen is null ? FormResult.Cancelled
            : ValueParser.TryParse(type, string.Join(",", chosen), out var value, out _) ? new(true, value) : FormResult.Cancelled;
    }

    private sealed record Attempt(FormResult? Result);

    private FormResult ReadScalar(Type type, string label, TypeGraphField? field, bool optional, string? source)
    {
        var suggestions = source is null ? null : context.Suggest?.Invoke(source);
        if (source is not null && suggestions is null) prompter.Print($"  (no suggestions: unknown source '{source}')");
        return Loop.Until(new Attempt(null), _ => TryOnce(type, label, field, optional, source, suggestions), a => a.Result is not null).Result!;
    }

    private Attempt TryOnce(Type type, string label, TypeGraphField? field, bool optional, string? source, IReadOnlyList<string>? suggestions)
    {
        var line = suggestions is { Count: > 0 } ? Suggested(label, source!, suggestions, optional) : prompter.Line($"{label} ({TypeNames.NameOf(type)}{(optional ? "?" : "")}): ");
        if (line is null) return new Attempt(FormResult.Cancelled);
        if (optional && line.Length == 0 && !type.IsValueType) return new Attempt(new FormResult(true, null));
        return Problem(type, line, field, out var value) is { } problem ? Retry(problem) : new Attempt(new FormResult(true, value));
    }

    private string? Suggested(string label, string source, IReadOnlyList<string> suggestions, bool optional)
    {
        var picked = prompter.ChooseOrType($"{label} ({source})", suggestions, optional);
        if (picked is not null) prompter.Print($"  {label}: {(picked.Length == 0 ? "(none)" : picked)}");
        return picked;
    }

    private Attempt Retry(string problem)
    {
        prompter.Print("  " + problem);
        return new Attempt(null);
    }

    private string? Problem(Type type, string line, TypeGraphField? field, out object? value)
    {
        value = null;
        if (!ValueParser.TryParse(type, line, out value, out var error)) return error;
        if (field?.Regex is { } regex && value is string s && !Regex.IsMatch(s, regex)) return $"'{s}' does not match {regex}";
        return field?.Validator is { } spec && context.Validator(spec) is { } check && !check(value) ? $"'{line}' failed {spec}" : null;
    }

    private sealed record Collect(IReadOnlyList<object?> Items, bool Done, bool Cancelled);

    private FormResult ReadCollection(Type type, Type element, string label)
    {
        var end = Loop.Until(new Collect([], false, false), c => NextItem(c, element, label), c => c.Done);
        if (end.Cancelled) return FormResult.Cancelled;
        var array = Array.CreateInstance(element, end.Items.Count);
        end.Items.Select((v, i) => (v, i)).ToList().ForEach(x => array.SetValue(x.v, x.i));
        return new(true, type.IsArray ? array : Activator.CreateInstance(typeof(List<>).MakeGenericType(element), array));
    }

    private Collect NextItem(Collect state, Type element, string label)
    {
        var name = $"{label}[{state.Items.Count}]";
        return IsScalar(element) ? NextScalar(state, element, name) : NextComplex(state, element, name);
    }

    private Collect NextScalar(Collect state, Type element, string name)
    {
        var line = prompter.Line($"{name} (blank to finish): ");
        if (line is null) return state with { Done = true, Cancelled = true };
        if (line.Length == 0) return state with { Done = true };
        if (ValueParser.TryParse(element, line, out var value, out var error)) return state with { Items = [.. state.Items, value] };
        prompter.Print("  " + error);
        return state;
    }

    private Collect NextComplex(Collect state, Type element, string name)
    {
        var answer = prompter.Line($"{name} add an item? (y/n): ");
        if (answer is null) return state with { Done = true, Cancelled = true };
        if (!answer.StartsWith('y') && !answer.StartsWith('Y')) return state with { Done = true };
        var item = Read(element, name);
        return item.Ok ? state with { Items = [.. state.Items, item.Value] } : state with { Done = true, Cancelled = true };
    }

    private FormResult ReadRecord(Type type, TypeGraphNode node, string label)
    {
        prompter.Print($"{label} ({node.Name}):");
        var read = node.Fields.Aggregate((Values: new Dictionary<string, object?>(), Ok: true), (acc, f) =>
        {
            if (!acc.Ok) return acc;
            var property = type.GetProperty(f.Name);
            var source = node.Annotations.FirstOrDefault(a => a.StartsWith($"suggest:{f.Name}=")) is { } sa ? sa[(sa.IndexOf('=') + 1)..] : null;
            var result = property is null ? FormResult.Cancelled : Read(property.PropertyType, f.Name, f, false, source);
            if (result.Ok) acc.Values[f.Name] = result.Value;
            return (acc.Values, result.Ok);
        });
        return read.Ok ? new(true, RecordFactory.Create(type, read.Values)) : FormResult.Cancelled;
    }
}
