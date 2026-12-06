// Shared by REPL and the tools: describes a program's command line by reflection over how Mono.Options is used.
// Dependency-free on purpose (only Mono.Options and the BCL). Not subject to the src/ coding conventions: decoding IL is inherently iterative.
using System.Reflection;
using System.Reflection.Emit;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Mono.Options.Describe;

/// <summary>Marks the method that implements a mode (`REPL validate`). The options the mode accepts are inferred from the fields its code reads.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class CliModeAttribute(string name, string summary) : Attribute
{
    public string Name { get; } = name;
    public string Summary { get; } = summary;
    public string Synopsis { get; init; } = "";
    public bool IsDefault { get; init; }
    public string[] Examples { get; init; } = [];
}

/// <summary>The prose that cannot be inferred from code.</summary>
public sealed record CliMeta(string Program, string Version, string Summary, string Description, IReadOnlyList<(int Code, string Meaning)> ExitCodes, IReadOnlyList<string> Examples);

public sealed record DescribedOption(IReadOnlyList<string> Switches, string TakesValue, string? ValueName, string? Encoding, string Description, IReadOnlyList<string> Modes, IReadOnlyList<string> RepeatableIn);

public sealed record DescribedMode(string Name, string Summary, string Synopsis, bool IsDefault, IReadOnlyList<string> Examples, IReadOnlyList<string> Options);

public sealed record CommandLineDescription(CliMeta Meta, string? DefaultMode, IReadOnlyList<DescribedMode> Modes, IReadOnlyList<DescribedOption> Options)
{
    public string ToJson()
    {
        static JsonArray Strings(IEnumerable<string> items) => new(items.Select(i => (JsonNode)JsonValue.Create(i)!).ToArray());
        var root = new JsonObject
        {
            ["program"] = Meta.Program, ["version"] = Meta.Version, ["summary"] = Meta.Summary, ["description"] = Meta.Description,
            ["defaultMode"] = DefaultMode,
            ["modes"] = new JsonArray(Modes.Select(m => (JsonNode)new JsonObject
            {
                ["name"] = m.Name, ["summary"] = m.Summary, ["synopsis"] = m.Synopsis, ["isDefault"] = m.IsDefault,
                ["examples"] = Strings(m.Examples), ["options"] = Strings(m.Options),
            }).ToArray()),
            ["options"] = new JsonArray(Options.Select(o => (JsonNode)new JsonObject
            {
                ["switches"] = Strings(o.Switches), ["takesValue"] = o.TakesValue, ["valueName"] = o.ValueName, ["encoding"] = o.Encoding,
                ["description"] = o.Description, ["modes"] = Strings(o.Modes), ["repeatableIn"] = Strings(o.RepeatableIn),
            }).ToArray()),
            ["exitCodes"] = new JsonArray(Meta.ExitCodes.Select(e => (JsonNode)new JsonObject { ["code"] = e.Code, ["meaning"] = e.Meaning }).ToArray()),
            ["examples"] = Strings(Meta.Examples),
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }
}

public static class OptionSetDescriber
{
    private const BindingFlags AnyMember = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static readonly Dictionary<short, OpCode> OpCodeTable =
        typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (OpCode)f.GetValue(null)!).ToDictionary(o => o.Value);

    private sealed record Use(HashSet<FieldInfo> Reads, HashSet<FieldInfo> Writes, bool Adds);

    /// <summary>Describes <paramref name="set"/> as used by <paramref name="program"/>: its modes ([CliMode] methods), and which options each mode accepts.</summary>
    public static CommandLineDescription Describe(OptionSet set, Type program, CliMeta meta)
    {
        var modes = program.GetMethods(AnyMember).OrderBy(m => m.MetadataToken)
            .SelectMany(m => m.GetCustomAttributes<CliModeAttribute>().Select(a => (Method: m, Attribute: a))).ToArray();
        // Option handlers only store values; they are not part of any mode, even when a mode builds the option set (as `commands` does).
        var handlerMethods = set.SelectMany(Handlers).Select(h => h.Method).ToHashSet();
        var reads = modes.GroupBy(m => m.Attribute.Name)
            .ToDictionary(g => g.Key, g => g.SelectMany(m => Reach(m.Method, program, handlerMethods).Reads).ToHashSet());
        var options = set.Select(o => DescribeOption(o, program, reads)).ToArray();
        var described = modes.GroupBy(m => m.Attribute.Name).Select(g => new DescribedMode(
            g.Key, g.First().Attribute.Summary, g.Select(m => m.Attribute.Synopsis).FirstOrDefault(s => s.Length > 0) ?? "", g.Any(m => m.Attribute.IsDefault),
            g.SelectMany(m => m.Attribute.Examples).ToArray(),
            options.Where(o => o.Modes.Contains(g.Key)).Select(o => o.Switches[0]).ToArray())).ToArray();
        return new CommandLineDescription(meta, described.FirstOrDefault(m => m.IsDefault)?.Name, described, options);
    }

    private static DescribedOption DescribeOption(Option option, Type program, Dictionary<string, HashSet<FieldInfo>> modeReads)
    {
        var names = option.GetNames();
        var switches = names.Where(n => n.Length > 1).Concat(names.Where(n => n.Length == 1)).Select(n => n.Length > 1 ? $"--{n}" : $"-{n}").ToArray();
        var handlers = Handlers(option).Select(h => h.Method).ToArray();
        var use = handlers.Select(h => Reach(h, program)).Aggregate(new Use([], [], false), (a, u) => new Use([.. a.Reads, .. u.Reads], [.. a.Writes, .. u.Writes], a.Adds || u.Adds));
        var accumulates = use.Reads.Where(IsCollection).ToHashSet();
        var fields = use.Writes.Concat(accumulates).ToHashSet();
        var encoding = fields.Select(EncodingOf).FirstOrDefault(e => e is not null);
        var accepted = modeReads.Where(m => m.Value.Overlaps(fields)).Select(m => m.Key).ToArray();
        var repeatable = modeReads.Where(m => m.Value.Overlaps(accumulates)).Select(m => m.Key).ToArray();
        var takes = option.OptionValueType switch { OptionValueType.Required => "required", OptionValueType.Optional => "optional", _ => "none" };
        return new DescribedOption(switches, takes, takes == "none" ? null : ValueNameFor(encoding), takes == "none" ? null : encoding, option.Description ?? "", accepted, repeatable);
    }

    private static bool IsCollection(FieldInfo f) => f.FieldType != typeof(string) && typeof(System.Collections.IEnumerable).IsAssignableFrom(f.FieldType);

    // Mono.Options wraps the user's lambda in closures of its own; follow delegate-typed fields until the user's method is reached.
    private static IEnumerable<Delegate> Handlers(Option option)
    {
        var holder = option.GetType().GetFields(BindingFlags.NonPublic | BindingFlags.Instance).Select(f => f.GetValue(option)).OfType<Delegate>().ToArray();
        return holder.SelectMany(Unwrap);
    }

    private static IEnumerable<Delegate> Unwrap(Delegate d)
    {
        var inner = d.Target?.GetType().GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(f => f.GetValue(d.Target)).OfType<Delegate>().ToArray() ?? [];
        return inner.Length > 0 ? inner.SelectMany(Unwrap) : [d];
    }

    private static string? EncodingOf(FieldInfo field) =>
        field.GetCustomAttributesData().FirstOrDefault(a => a.AttributeType.Name == "EncodingAttribute")?.ConstructorArguments.FirstOrDefault().Value as string;

    // The kind of value, for a man page's synopsis: `--grammar=file`, `--emit=code-list`.
    private static string? ValueNameFor(string? encoding)
    {
        if (encoding is null) return "value";
        var m = Regex.Match(encoding, @"^(?<kind>[a-z]+)(?:\((?<args>.*)\))?$", RegexOptions.Singleline);
        var kind = m.Groups["kind"].Value;
        var args = m.Groups["args"].Value;
        return kind switch
        {
            "path" => args.Split(',')[0].Trim() switch { "file" => "file", "dir" => "directory", "assembly" => "assembly", _ => "path" },
            "list" => (ValueNameFor(args.Split(',')[0].Trim()) ?? "value") + "-list",
            "map" => "key=value-list",
            _ => kind,
        };
    }

    // ---- IL: which static fields does a method (and everything it calls in the program) read and write? ----

    private static Use Reach(MethodBase root, Type program, HashSet<MethodInfo>? skip = null)
    {
        var seen = new HashSet<MethodBase>();
        var use = new Use([], [], false);
        Visit(root);
        return use;

        void Visit(MethodBase method)
        {
            if (!seen.Add(method) || (skip?.Contains(method) ?? false)) return;
            foreach (var (op, token) in Decode(method))
            {
                if (op == OpCodes.Ldsfld || op == OpCodes.Ldsflda) Try(() => use.Reads.Add(method.Module.ResolveField(token, Args(method.DeclaringType), Args(method))!));
                else if (op == OpCodes.Stsfld) Try(() => use.Writes.Add(method.Module.ResolveField(token, Args(method.DeclaringType), Args(method))!));
                else if (op == OpCodes.Call || op == OpCodes.Callvirt || op == OpCodes.Newobj || op == OpCodes.Ldftn)
                    Try(() =>
                    {
                        var target = method.Module.ResolveMethod(token, Args(method.DeclaringType), Args(method));
                        if (target is not null && Owned(target.DeclaringType, program)) Visit(target is MethodInfo { IsGenericMethod: true, IsGenericMethodDefinition: false } g ? g.GetGenericMethodDefinition() : target);
                    });
            }
        }
    }

    // The program's own code, including compiler-generated closures and lambdas nested in it.
    private static bool Owned(Type? type, Type program) => type is not null && (type == program || Owned(type.DeclaringType, program));

    private static Type[]? Args(Type? type) => type is { IsGenericType: true } ? type.GetGenericArguments() : null;
    private static Type[]? Args(MethodBase method) => method.IsGenericMethod ? method.GetGenericArguments() : null;

    private static void Try(Action action)
    {
        try { action(); }
        catch (ArgumentException) { }
        catch (BadImageFormatException) { }
    }

    private static IEnumerable<(OpCode Op, int Token)> Decode(MethodBase method)
    {
        var il = method.GetMethodBody()?.GetILAsByteArray();
        if (il is null) yield break;
        var i = 0;
        while (i < il.Length)
        {
            var op = OpCodeTable[il[i] == 0xFE ? unchecked((short)(0xFE00 | il[i + 1])) : (short)il[i]];
            i += op.Size;
            var size = op.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, i),
                _ => 4,
            };
            var tokenBearing = op.OperandType is OperandType.InlineField or OperandType.InlineMethod or OperandType.InlineTok or OperandType.InlineType or OperandType.InlineSig or OperandType.InlineString;
            yield return (op, tokenBearing ? BitConverter.ToInt32(il, i) : 0);
            i += size;
        }
    }
}
