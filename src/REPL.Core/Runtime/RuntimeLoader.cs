using System.Reflection;
using System.Runtime.Loader;
using REPL.Attributes;

namespace REPL.Core;

/// <summary>
/// Assemblies are loaded from bytes, never memory-mapped, so rebuilding a loaded assembly cannot crash the tool.
/// One collectible load context per program: its own dependencies come from its <c>deps.json</c>, while <c>REPL.Attributes</c> (and the
/// framework) come from the tool, so dispatcher types stay assignable. Same-named assemblies can coexist, and a rebuilt one can be reloaded.
/// </summary>
public sealed class LoadedAssembly : IDisposable
{
    private sealed class Context(string path) : AssemblyLoadContext(System.IO.Path.GetFileNameWithoutExtension(path), isCollectible: true)
    {
        private readonly AssemblyDependencyResolver _resolver = new(path);

        protected override Assembly? Load(AssemblyName name) =>
            name.Name == "REPL.Attributes" ? null
            : _resolver.ResolveAssemblyToPath(name) is { } found ? FromBytes(found) : null;

        public Assembly FromBytes(string file) => LoadFromStream(new MemoryStream(File.ReadAllBytes(file)));
    }

    private readonly Context _context;

    public Assembly Assembly { get; }
    public string Path { get; }

    private LoadedAssembly(Context context, Assembly assembly, string path)
    {
        _context = context;
        Assembly = assembly;
        Path = path;
    }

    public static LoadedAssembly Open(string path)
    {
        var full = System.IO.Path.GetFullPath(path);
        var context = new Context(full);
        return new LoadedAssembly(context, context.FromBytes(full), full);
    }

    public void Dispose() => _context.Unload();
}

public static class RuntimeLoader
{
    /// <summary>
    /// The assembly's own <see cref="IReplDispatcher"/> (a generated <c>ReplDispatcher</c>), or reflection when it has none.
    /// A type that implements the interface by name but is not assignable means a second copy of REPL.Attributes: fail loudly.
    /// </summary>
    public static IReplDispatcher Dispatcher(RuntimeModel model)
    {
        var types = model.Assembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false }).ToArray();
        var byName = types.Where(t => t.GetInterfaces().Any(i => i.FullName == typeof(IReplDispatcher).FullName)).ToArray();
        var assignable = byName.Where(typeof(IReplDispatcher).IsAssignableFrom).ToArray();
        if (byName.Length > assignable.Length)
            throw new InvalidOperationException($"{byName.First(t => !assignable.Contains(t)).FullName} implements IReplDispatcher from a different copy of REPL.Attributes than the tool's; rebuild it against the same REPL.SDK version");
        return assignable.FirstOrDefault(t => t.GetConstructor(Type.EmptyTypes) is not null) is { } found
            ? (IReplDispatcher)Activator.CreateInstance(found)!
            : new ReflectionDispatcher(model);
    }
}
