namespace REPL.Core;

[REPL.Attributes.Node]
public enum DiffChange { Missing, Extra, Changed }

/// <summary>One difference between spec and implementation, addressed by a dotted path.</summary>
[REPL.Attributes.Node]
public sealed record DiffEntry(DiffChange Change, string Path, string Message)
{
    public override string ToString() => $"{Change.ToString().ToLowerInvariant()}: {Path} — {Message}";
}

/// <summary>
/// Compares a specification graph with an implementation graph. <c>Missing</c> means the spec requires it
/// and the implementation lacks it; <c>Extra</c> means the implementation has what the spec does not.
/// </summary>
public static class GraphDiff
{
    /// <param name="ignoreNullability">Compare as if no reference-type nullability annotations existed (for specs written before they did).</param>
    public static IReadOnlyList<DiffEntry> Compare(TypeGraph spec, TypeGraph impl, bool ignoreNullability = false)
    {
        if (ignoreNullability) return Compare(WithoutNullability(spec), WithoutNullability(impl));
        var specNames = spec.Nodes.Select(n => n.Name).ToHashSet();
        var implNames = impl.Nodes.Select(n => n.Name).ToHashSet();
        var missing = spec.Nodes.Where(n => !implNames.Contains(n.Name))
            .Select(n => new DiffEntry(DiffChange.Missing, n.Name, $"{n.Kind.ToString().ToLowerInvariant()} not implemented"));
        var extra = impl.Nodes.Where(n => !specNames.Contains(n.Name))
            .Select(n => new DiffEntry(DiffChange.Extra, n.Name, $"{n.Kind.ToString().ToLowerInvariant()} not in spec"));
        var changed = spec.Nodes.Where(n => implNames.Contains(n.Name))
            .SelectMany(s => CompareNode(s, impl.NodeByName(s.Name)!));
        return missing.Concat(extra).Concat(changed)
            .Concat(Sets("(externals)", "external type", spec.Externals, impl.Externals)).ToArray();
    }

    private static IEnumerable<DiffEntry> CompareNode(TypeGraphNode s, TypeGraphNode i)
    {
        var kind = s.Kind == i.Kind
            ? []
            : new[] { new DiffEntry(DiffChange.Changed, s.Name, $"kind: spec {s.Kind}, implementation {i.Kind}") };
        var edgesOnly = s.Verbs.Count == 0 && i.Verbs.Count == 0;
        return kind
            .Concat(Sets(s.Name, "annotation", s.Annotations, i.Annotations))
            .Concat(Keyed(s.Name, "field", s.Fields, i.Fields, f => f.Name, FieldChange))
            .Concat(Sets(s.Name, "value", s.Values, i.Values))
            .Concat(OrderDiff(s.Name, "value", s.Values, i.Values))
            .Concat(CompareVerbs(s, i))
            .Concat(edgesOnly ? Sets(s.Name, "edge", s.AllEdges.Select(e => e.ToString()), i.AllEdges.Select(e => e.ToString())) : []);
    }

    private static string? FieldChange(TypeGraphField s, TypeGraphField i) =>
        s == i ? null
        : s.Type != i.Type ? $"type: spec {s.Type}, implementation {i.Type}"
        : s.Validator != i.Validator ? $"validator: spec {s.Validator ?? "(none)"}, implementation {i.Validator ?? "(none)"}"
        : s.Mutable != i.Mutable ? $"mutability: spec {(s.Mutable ? "mutable" : "init-only")}, implementation {(i.Mutable ? "mutable" : "init-only")}"
        : $"regex: spec {s.Regex ?? "(none)"}, implementation {i.Regex ?? "(none)"}";

    private static IEnumerable<DiffEntry> Sets(string path, string what, IEnumerable<string> spec, IEnumerable<string> impl)
    {
        var s = spec.ToArray();
        var i = impl.ToArray();
        return s.Except(i).Select(x => new DiffEntry(DiffChange.Missing, path, $"{what} '{x}' not implemented"))
            .Concat(i.Except(s).Select(x => new DiffEntry(DiffChange.Extra, path, $"{what} '{x}' not in spec")));
    }

    // Same members, different declared order: only reported when the sets agree.
    private static IEnumerable<DiffEntry> OrderDiff(string path, string what, IEnumerable<string> spec, IEnumerable<string> impl) =>
        spec.OrderBy(x => x).SequenceEqual(impl.OrderBy(x => x)) && !spec.SequenceEqual(impl)
            ? [new DiffEntry(DiffChange.Changed, path, $"{what} order: spec [{string.Join(",", spec)}], implementation [{string.Join(",", impl)}]")]
            : [];

    private static IEnumerable<DiffEntry> Keyed<T>(
        string path, string what, IEnumerable<T> spec, IEnumerable<T> impl, Func<T, string> key, Func<T, T, string?> change)
    {
        var s = spec.ToDictionary(key);
        var i = impl.ToDictionary(key);
        return s.Keys.Except(i.Keys).Select(k => new DiffEntry(DiffChange.Missing, $"{path}.{k}", $"{what} not implemented"))
            .Concat(i.Keys.Except(s.Keys).Select(k => new DiffEntry(DiffChange.Extra, $"{path}.{k}", $"{what} not in spec")))
            .Concat(s.Keys.Intersect(i.Keys)
                .Select(k => (k, msg: change(s[k], i[k])))
                .Where(x => x.msg is not null)
                .Select(x => new DiffEntry(DiffChange.Changed, $"{path}.{x.k}", $"{what} {x.msg}")));
    }

    // Verbs match by exact signature first; leftovers sharing a name pair up as one "changed" entry.
    private static IEnumerable<DiffEntry> CompareVerbs(TypeGraphNode s, TypeGraphNode i)
    {
        var implBySig = i.Verbs.ToDictionary(v => v.Signature);
        var specBySig = s.Verbs.ToDictionary(v => v.Signature);
        var exact = s.Verbs.Where(v => implBySig.ContainsKey(v.Signature))
            .Select(v => (v, msg: VerbChange(v, implBySig[v.Signature])))
            .Where(x => x.msg is not null)
            .Select(x => new DiffEntry(DiffChange.Changed, $"{s.Name}.{x.v.Signature}", $"verb {x.msg}"));
        var specLeft = s.Verbs.Where(v => !implBySig.ContainsKey(v.Signature)).ToArray();
        var implLeft = i.Verbs.Where(v => !specBySig.ContainsKey(v.Signature)).ToArray();
        var paired = specLeft.Where(a => specLeft.Count(b => b.Name == a.Name) == 1 && implLeft.Count(b => b.Name == a.Name) == 1)
            .Select(a => (spec: a, impl: implLeft.Single(b => b.Name == a.Name))).ToArray();
        var pairedChanges = paired.Select(p => new DiffEntry(DiffChange.Changed, $"{s.Name}.{p.spec.Name}",
            $"verb signature: spec {p.spec.Signature}, implementation {p.impl.Signature}" +
            (VerbChange(p.spec, p.impl) is { } more ? $"; {more}" : "")));
        var pairedSpec = paired.Select(p => p.spec).ToHashSet();
        var pairedImpl = paired.Select(p => p.impl).ToHashSet();
        return exact.Concat(pairedChanges)
            .Concat(specLeft.Where(v => !pairedSpec.Contains(v)).Select(v => new DiffEntry(DiffChange.Missing, $"{s.Name}.{v.Signature}", "verb not implemented")))
            .Concat(implLeft.Where(v => !pairedImpl.Contains(v)).Select(v => new DiffEntry(DiffChange.Extra, $"{s.Name}.{v.Signature}", "verb not in spec")));
    }

    private static TypeGraph WithoutNullability(TypeGraph graph)
    {
        var enums = graph.Nodes.Where(n => n.Kind == TypeGraphKind.Enum).Select(n => n.Name).ToHashSet();
        var nodes = graph.Nodes.Aggregate(new TypeGraphBuilder(), (b, n) =>
        {
            var withNode = n.Annotations.Aggregate(b.AddNode(n.Name, n.Kind), (acc, a) => acc.AddAnnotation(n.Name, a));
            var withFields = n.Fields.Aggregate(withNode, (acc, f) => acc.AddField(n.Name, f with { Type = TypeNames.Identity(f.Type, enums) }));
            var withValues = n.Values.Aggregate(withFields, (acc, v) => acc.AddValue(n.Name, v));
            return n.Verbs.Aggregate(withValues, (acc, v) => acc.AddVerb(n.Name,
                new TypeGraphVerb(v.Name, v.Params.Select(p => p with { Type = TypeNames.Identity(p.Type, enums) }), v.ReturnType is null ? null : TypeNames.Identity(v.ReturnType, enums), v.Aliases, v.Annotations)));
        });
        return graph.Externals.Aggregate(nodes, (b, e) => b.AddExternal(e)).Build();
    }

    private static string? VerbChange(TypeGraphVerb s, TypeGraphVerb i)
    {
        var diffs = new[]
        {
            s.Signature != i.Signature || s.Params.Select(p => p.Type).SequenceEqual(i.Params.Select(p => p.Type)) ? null
                : $"parameter types: spec ({string.Join(",", s.Params.Select(p => p.Type))}), implementation ({string.Join(",", i.Params.Select(p => p.Type))})",
            s.ReturnType == i.ReturnType ? null : $"return: spec {s.ReturnType ?? "void"}, implementation {i.ReturnType ?? "void"}",
            s.Params.Select(p => p.Name).SequenceEqual(i.Params.Select(p => p.Name)) ? null
                : $"parameter names: spec ({string.Join(",", s.Params.Select(p => p.Name))}), implementation ({string.Join(",", i.Params.Select(p => p.Name))})",
            s.Aliases.SequenceEqual(i.Aliases) ? null
                : $"aliases: spec [{string.Join(",", s.Aliases)}], implementation [{string.Join(",", i.Aliases)}]",
            s.Annotations.SequenceEqual(i.Annotations) ? null
                : $"annotations: spec [{string.Join(",", s.Annotations)}], implementation [{string.Join(",", i.Annotations)}]",
        }.OfType<string>().ToArray();
        return diffs.Length == 0 ? null : string.Join("; ", diffs);
    }
}
