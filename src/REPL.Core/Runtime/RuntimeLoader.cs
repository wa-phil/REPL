using System.Reflection;
using System.Runtime.Loader;
using REPL.Attributes;

namespace REPL.Core;

/// <summary>Loads a consumer assembly for execution, resolving its package dependencies from its deps.json.</summary>
public static class RuntimeLoader
{
    public static Assembly Load(string path)
    {
        var full = Path.GetFullPath(path);
        var resolver = new AssemblyDependencyResolver(full);
        AssemblyLoadContext.Default.Resolving += (context, name) =>
            resolver.ResolveAssemblyToPath(name) is { } found ? context.LoadFromAssemblyPath(found) : null;
        return AssemblyLoadContext.Default.LoadFromAssemblyPath(full);
    }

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
