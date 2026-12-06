using System.Reflection;
using System.Runtime.InteropServices;

namespace REPL.Core;

/// <summary>
/// Loads a foreign compiled assembly for inspection only (no code runs, no file locks) using a
/// <see cref="MetadataLoadContext"/> resolving against the assembly's folder and the host runtime.
/// </summary>
public sealed class AssemblyInspector : IDisposable
{
    private readonly MetadataLoadContext _context;

    public Assembly Assembly { get; }

    private AssemblyInspector(MetadataLoadContext context, Assembly assembly)
    {
        _context = context;
        Assembly = assembly;
    }

    /// <param name="references">Extra dependency assemblies (e.g. package references not copied to the output folder).</param>
    public static AssemblyInspector Open(string assemblyPath, IEnumerable<string>? references = null)
    {
        var full = Path.GetFullPath(assemblyPath);
        // Later entries win on a file-name clash: the host runtime beats the neighbours, the subject beats all.
        var paths = (references ?? []).Prepend(typeof(REPL.Attributes.NodeAttribute).Assembly.Location).Where(File.Exists)
            .Concat(Directory.GetFiles(Path.GetDirectoryName(full)!, "*.dll"))
            .Concat(Directory.GetFiles(RuntimeEnvironment.GetRuntimeDirectory(), "*.dll"))
            .GroupBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Last()).Where(p => !string.Equals(p, full, StringComparison.OrdinalIgnoreCase));
        var context = new MetadataLoadContext(new PathAssemblyResolver(paths), "System.Private.CoreLib");
        // The subject is read into memory, not mapped, so rebuilding it while this inspector is alive cannot crash the process.
        return new AssemblyInspector(context, context.LoadFromByteArray(File.ReadAllBytes(full)));
    }

    public void Dispose() => _context.Dispose();
}
