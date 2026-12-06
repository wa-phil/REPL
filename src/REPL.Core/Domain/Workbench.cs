using REPL.Attributes;

namespace REPL.Core;

/// <summary>
/// The tool's own operations as REPL nouns and verbs. The CLI modes run through these same verbs, and `REPL interactive --assembly REPL.dll`
/// exposes them as commands, so REPL validates and drives exactly the code it executes. Flows: <c>check</c> (reflect, then validate),
/// <c>diff</c> (reflect, then compare with a spec), <c>extract</c> (reflect, then write the grammar), <c>author</c> (load a grammar, then generate code), <c>build</c> (load a grammar, build its graph, then validate it).
/// </summary>
[Node, StateSingleton]
public sealed class Workbench : IDisposable
{
    private readonly List<AssemblyInspector> _open = [];

    /// <summary>Reads an assembly's type graph without running it. Dependencies are searched beside it and in <paramref name="references"/> (`;`-separated).</summary>
    [Command, FlowStart("check"), FlowStart("diff"), FlowStart("extract")]
    public TypeGraph Reflect(string assembly, string? ns, string? references)
    {
        if (!File.Exists(assembly)) throw new FileNotFoundException($"assembly not found: {assembly}", assembly);
        var inspector = AssemblyInspector.Open(assembly, (references ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries));
        _open.Add(inspector);
        return ReflectionGraphBuilder.Build(inspector.Assembly, string.IsNullOrEmpty(ns) ? null : ns).WithSource(inspector.Assembly);
    }

    [Command, FlowStart("author"), FlowStart("build")]
    public GrammaticalFile LoadGrammar(string path) =>
        File.Exists(path) ? GrammaticalFile.Deserialize(File.ReadAllText(path)) : throw new FileNotFoundException($"grammar not found: {path}", path);

    public void Dispose() => _open.ForEach(i => i.Dispose());
}
