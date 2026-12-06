using System.Reflection;
using System.Text.RegularExpressions;

namespace REPL.Core;

/// <summary>
/// Form rules on record fields. REPL0300 regex constraint must compile; REPL0301 regex applies to string fields only;
/// REPL0302 semantic validator must name an existing public static method (checked when an assembly is supplied);
/// REPL0303 that method must be <c>bool Method(FieldType)</c>; REPL0304 an <c>encoding:</c> annotation must parse; REPL0305 it must name a string input.
/// </summary>
public static class FormValidator
{
    public static IReadOnlyList<Violation> Validate(TypeGraph graph, Assembly? assembly) =>
        Validate(graph, assembly, graph.Nodes.Where(n => n.Kind == TypeGraphKind.Enum).Select(n => n.Name).ToHashSet())
            .Concat(graph.Nodes.SelectMany(n => EncodingProblems(n))).ToArray();

    // Verb parameters are checked against the verb's inputs, record properties against the record's fields.
    private static IEnumerable<Violation> EncodingProblems(TypeGraphNode node) =>
        node.Verbs.SelectMany(v => v.Annotations.Where(a => a.StartsWith("encoding:")).SelectMany(a =>
            EncodingProblem($"{node.Name}.{v.Signature}", a, v.Params.Where(p => p.Role == TypeGraphRole.Input).ToDictionary(p => p.Name, p => p.Type))))
        .Concat(node.Annotations.Where(a => a.StartsWith("encoding:")).SelectMany(a =>
            EncodingProblem(node.Name, a, node.Fields.ToDictionary(f => f.Name, f => f.Type))));

    private static IEnumerable<Violation> EncodingProblem(string where, string annotation, Dictionary<string, string> inputs)
    {
        var body = annotation["encoding:".Length..];
        var eq = body.IndexOf('=');
        var name = eq < 0 ? body : body[..eq];
        var parse = !EncodingSpec.TryParse(eq < 0 ? "" : body[(eq + 1)..], out _, out var error) ? [new Violation("REPL0304", $"{where}: encoding for '{name}' is not valid: {error}")] : Array.Empty<Violation>();
        var text = !inputs.TryGetValue(name, out var type) || TypeNames.Identity(type) != "string"
            ? [new Violation("REPL0305", $"{where}: encoding names '{name}', which is not a string input")] : Array.Empty<Violation>();
        return parse.Concat(text);
    }

    private static IReadOnlyList<Violation> Validate(TypeGraph graph, Assembly? assembly, IReadOnlySet<string> enums) =>
        graph.Nodes.Where(n => n.Kind == TypeGraphKind.Record)
            .SelectMany(n => n.Fields.SelectMany(f => ValidateField(n.Name, f, assembly, enums)))
            .ToArray();

    private static IEnumerable<Violation> ValidateField(string record, TypeGraphField field, Assembly? assembly, IReadOnlySet<string> enums)
    {
        var where = $"{record}.{field.Name}";
        var badRegex = field.Regex is not null && !Compiles(field.Regex)
            ? [new Violation("REPL0300", $"{where}: regex constraint '{field.Regex}' is not a valid regular expression")]
            : Array.Empty<Violation>();
        var nonString = field.Regex is not null && field.Type is not ("string" or "string?")
            ? [new Violation("REPL0301", $"{where}: regex constraint requires a string field, not '{field.Type}'")]
            : Array.Empty<Violation>();
        return badRegex.Concat(nonString).Concat(ValidatorMethod(where, field, assembly, enums));
    }

    private static bool Compiles(string pattern)
    {
        try { _ = new Regex(pattern); return true; }
        catch (ArgumentException) { return false; }
    }

    private static IEnumerable<Violation> ValidatorMethod(string where, TypeGraphField field, Assembly? assembly, IReadOnlySet<string> enums)
    {
        if (field.Validator is null || assembly is null) return [];
        var split = field.Validator.LastIndexOf('.');
        var typeName = split < 0 ? field.Validator : field.Validator[..split];
        var methodName = split < 0 ? "" : field.Validator[(split + 1)..];
        var methods = assembly.GetTypes().Where(t => t.Name == typeName)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Where(m => m.Name == methodName).ToArray();
        return methods.Length == 0
            ? [new Violation("REPL0302", $"{where}: semantic validator '{field.Validator}' not found (needs a public static method)")]
            : methods.Any(m => IsValidator(m, field.Type, enums)) ? []
            : [new Violation("REPL0303", $"{where}: semantic validator '{field.Validator}' must have the signature bool {methodName}({field.Type})")];
    }

    private static bool IsValidator(MethodInfo method, string fieldType, IReadOnlySet<string> enums) =>
        method.ReturnType.FullName == "System.Boolean" &&
        method.GetParameters() is [var only] &&
        TypeNames.Identity(TypeNames.NameOf(only.ParameterType), enums) == TypeNames.Identity(fieldType, enums);
}
