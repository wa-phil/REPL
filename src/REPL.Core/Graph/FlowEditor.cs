using System.Text.Json;

namespace REPL.Core;

/// <summary>The edited text, errors that prevented the edit (text is then unchanged), and informational messages.</summary>
public sealed record FlowEdit(string Text, IReadOnlyList<string> Errors, IReadOnlyList<string> Messages)
{
    public bool Ok => Errors.Count == 0;
}

/// <summary>
/// Create, read, update and delete flows in a grammar file. A flow is a pair of annotations (<c>flow-start:F</c> on a type or a
/// verb, <c>flow-tail:F</c> likewise); edits splice just those annotations into the file's own text.
/// </summary>
public static class FlowEditor
{
    private sealed record Endpoint(string Type, int? VerbIndex);

    public static FlowEdit Add(string text, string name, IReadOnlyList<string> from, IReadOnlyList<string> to)
    {
        var g = GrammaticalFile.Deserialize(text);
        if (Names(g).Contains(name)) return Fail(text, $"flow '{name}' already exists; use `flow update`");
        var (heads, headErrors) = Resolve(g, from);
        var (tails, tailErrors) = Resolve(g, to);
        var errors = headErrors.Concat(tailErrors).Concat(from.Count == 0 ? ["a flow needs at least one --from"] : []).Concat(to.Count == 0 ? ["a flow needs at least one --to"] : []).ToArray();
        return errors.Length > 0 ? Fail(text, errors) : Finish(Apply(text, heads.Select(h => (h, $"flow-start:{name}")).Concat(tails.Select(t => (t, $"flow-tail:{name}")))), name);
    }

    public static FlowEdit Update(string text, string name, IReadOnlyList<string> from, IReadOnlyList<string> to)
    {
        var g = GrammaticalFile.Deserialize(text);
        if (!Names(g).Contains(name)) return Fail(text, $"unknown flow '{name}'");
        if (from.Count == 0 && to.Count == 0) return Fail(text, "nothing to update: give --from and/or --to");
        var (heads, headErrors) = Resolve(g, from);
        var (tails, tailErrors) = Resolve(g, to);
        if (headErrors.Count + tailErrors.Count > 0) return Fail(text, headErrors.Concat(tailErrors).ToArray());
        var cleared = Strip(text, name, from.Count > 0, to.Count > 0);
        return Finish(Apply(cleared, heads.Select(h => (h, $"flow-start:{name}")).Concat(tails.Select(t => (t, $"flow-tail:{name}")))), name);
    }

    public static FlowEdit Remove(string text, string name)
    {
        var g = GrammaticalFile.Deserialize(text);
        if (!Names(g).Contains(name)) return Fail(text, $"unknown flow '{name}'");
        var stillNamed = g.Annotations.Where(kv => kv.Value.Contains($"state:flow:{name}")).Select(kv => $"note: {kv.Key} still names flow '{name}' in its state annotations");
        return new FlowEdit(Strip(text, name, true, true), [], stillNamed.ToArray());
    }

    private static FlowEdit Fail(string text, params string[] errors) => new(text, errors, []);

    private static IEnumerable<string> Names(GrammaticalFile g) =>
        g.Annotations.Values.SelectMany(a => a).Concat(g.Verbs.SelectMany(v => v.Annotations))
            .Where(a => a.StartsWith("flow-start:") || a.StartsWith("flow-tail:")).Select(a => a[(a.IndexOf(':') + 1)..]).Distinct();

    // `Type`, `Type.Verb` or `Type.Verb(sig)`; a bare verb name must match exactly one overload.
    private static (IReadOnlyList<Endpoint> Endpoints, IReadOnlyList<string> Errors) Resolve(GrammaticalFile g, IReadOnlyList<string> specs)
    {
        var resolved = specs.Select(s => ResolveOne(g, s)).ToArray();
        return (resolved.Where(r => r.Endpoint is not null).Select(r => r.Endpoint!).ToArray(), resolved.Where(r => r.Error is not null).Select(r => r.Error!).ToArray());
    }

    private static (Endpoint? Endpoint, string? Error) ResolveOne(GrammaticalFile g, string spec)
    {
        var type = spec.Split('.')[0];
        var declared = g.Nouns.Concat(g.Records.Select(r => r.Name)).Concat(g.Enums.Select(e => e.Name)).ToArray();
        if (!declared.Contains(type)) return (null, $"unknown type '{type}' in '{spec}'");
        if (!spec.Contains('.')) return (new Endpoint(type, null), null);
        var verb = spec[(type.Length + 1)..];
        var matches = g.Verbs.Select((v, i) => (v, i)).Where(x => x.v.On == type && (x.v.Name == verb || x.v.Signature(g.Enums.Select(e => e.Name).ToHashSet()) == verb)).ToArray();
        return matches.Length switch
        {
            1 => (new Endpoint(type, matches[0].i), null),
            0 => (null, $"{type} has no verb '{verb}'"),
            _ => (null, $"{type}.{verb} is ambiguous; choose one of: {string.Join(", ", matches.Select(m => $"{type}.{m.v.Signature(g.Enums.Select(e => e.Name).ToHashSet())}"))}"),
        };
    }

    private static string Apply(string text, IEnumerable<(Endpoint Endpoint, string Annotation)> edits) =>
        edits.Aggregate(text, (t, e) => e.Endpoint.VerbIndex is { } v ? AddToVerb(t, v, e.Annotation) : AddToType(t, e.Endpoint.Type, e.Annotation));

    private static string AddToType(string text, string type, string annotation)
    {
        var root = (JObject)JsonText.Parse(text);
        var item = JsonText.Quote(annotation);
        if (root.Prop("annotations")?.Value is not JObject map) return JsonText.InsertProperty(text, root, "annotations", $"{{ {JsonText.Quote(type)}: [{item}] }}");
        return map.Prop(type)?.Value is JArray array ? JsonText.AppendItem(text, array, item) : JsonText.InsertProperty(text, map, type, $"[{item}]");
    }

    private static string AddToVerb(string text, int verb, string annotation)
    {
        var root = (JObject)JsonText.Parse(text);
        var target = (JObject)((JArray)root.Prop("verbs")!.Value).Items[verb];
        var item = JsonText.Quote(annotation);
        return target.Prop("annotations")?.Value is JArray array ? JsonText.AppendItem(text, array, item) : JsonText.InsertProperty(text, target, "annotations", $"[{item}]");
    }

    // Removes this flow's annotations (heads and/or tails) everywhere, deleting emptied containers.
    private static string Strip(string text, string name, bool heads, bool tails)
    {
        var wanted = new[] { heads ? $"flow-start:{name}" : null, tails ? $"flow-tail:{name}" : null }.OfType<string>().ToArray();
        var g = GrammaticalFile.Deserialize(text);
        var typeTargets = g.Annotations.SelectMany(kv => kv.Value.Where(wanted.Contains).Select(a => (Type: kv.Key, Annotation: a)));
        var afterTypes = typeTargets.Aggregate(text, (t, x) => RemoveFromType(t, x.Type, x.Annotation));
        var verbTargets = g.Verbs.Select((v, i) => (v, i)).SelectMany(x => x.v.Annotations.Where(wanted.Contains).Select(a => (Index: x.i, Annotation: a)));
        return verbTargets.Aggregate(afterTypes, (t, x) => RemoveFromVerb(t, x.Index, x.Annotation));
    }

    private static string RemoveFromType(string text, string type, string annotation)
    {
        var root = (JObject)JsonText.Parse(text);
        var map = (JObject)root.Prop("annotations")!.Value;
        var array = (JArray)map.Prop(type)!.Value;
        var removed = JsonText.RemoveItem(text, array, IndexOf(text, array, annotation));
        if (array.Items.Count > 1) return removed;
        var afterEntry = JsonText.RemoveProperty(text, map, type);
        return map.Props.Count > 1 ? afterEntry : JsonText.RemoveProperty(text, root, "annotations");
    }

    private static string RemoveFromVerb(string text, int verb, string annotation)
    {
        var root = (JObject)JsonText.Parse(text);
        var target = (JObject)((JArray)root.Prop("verbs")!.Value).Items[verb];
        var array = (JArray)target.Prop("annotations")!.Value;
        return array.Items.Count > 1 ? JsonText.RemoveItem(text, array, IndexOf(text, array, annotation)) : JsonText.RemoveProperty(text, target, "annotations");
    }

    private static int IndexOf(string text, JArray array, string annotation) =>
        array.Items.Select((n, i) => (n, i)).First(x => JsonSerializer.Deserialize<string>(JsonText.Text(text, x.n)) == annotation).i;

    private static FlowEdit Finish(string text, string name)
    {
        var graph = GrammarGraphBuilder.Build(GrammaticalFile.Deserialize(text));
        var flow = FlowAnalysis.Analyze(graph).First(f => f.Name == name);
        var messages = flow.Paths.Select(p => $"path: {string.Join(" -> ", p.Nodes)}")
            .Concat(flow.Unreachable.Select(u => $"warning: tail {u.Tail} is not reachable from head {u.Head}"));
        return new FlowEdit(text, [], messages.ToArray());
    }

    /// <summary>One line per flow: heads, tails and whether a path exists.</summary>
    public static IReadOnlyList<string> List(TypeGraph graph) =>
        FlowAnalysis.Analyze(graph).Select(f => $"{f.Name}: {string.Join(", ", f.Heads)} -> {string.Join(", ", f.Tails)}  [{(f.Unreachable.Count == 0 && f.Paths.Count > 0 ? "reachable" : "unreachable")}]").DefaultIfEmpty("(no flows)").ToArray();

    /// <summary>A flow's heads, tails, paths and (when an implementation graph is given) what is still unimplemented.</summary>
    public static IReadOnlyList<string> Show(TypeGraph spec, string name, TypeGraph? actual)
    {
        var flow = FlowAnalysis.Analyze(spec).FirstOrDefault(f => f.Name == name);
        if (flow is null) return [$"unknown flow '{name}'"];
        var implementation = actual is null ? [] : FlowValidator.Validate(actual, spec).Where(v => v.Message.StartsWith($"flow '{name}'")).Select(v => $"  {v}");
        return new[] { $"flow {name}", $"  heads: {string.Join(", ", flow.Heads)}", $"  tails: {string.Join(", ", flow.Tails)}" }
            .Concat(flow.Paths.SelectMany(p => new[] { $"  path: {string.Join(" -> ", p.Nodes)}", $"  needs: {string.Join(", ", p.Items)}" }))
            .Concat(flow.Unreachable.Select(u => $"  unreachable: {u.Tail} from {u.Head}"))
            .Concat(actual is null ? [] : implementation.DefaultIfEmpty("  implementation: complete")).ToArray();
    }
}
