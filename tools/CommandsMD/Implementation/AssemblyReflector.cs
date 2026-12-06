using System.Reflection;
using System.Runtime.Loader;

namespace CommandsMD;

/// <summary>
/// Describes a program by running its own describer: the target links the shared OptionSetDescriber source, so it carries its own copy of
/// Mono.Options and of the describer. We load it into a collectible context (from bytes, so a rebuild cannot crash us), call its static
/// <c>BuildOptionSet()</c> and <c>Meta()</c>, hand both to <em>its</em> describer, and read back the JSON. No type identity between the two
/// copies of Mono.Options is needed because everything crosses as reflection and a string.
/// </summary>
public static class AssemblyReflector
{
    private sealed class Context(string path) : AssemblyLoadContext(Path.GetFileNameWithoutExtension(path), isCollectible: true)
    {
        private readonly AssemblyDependencyResolver _resolver = new(path);

        protected override Assembly? Load(AssemblyName name) =>
            name.Name == "REPL.Attributes" ? null
            : _resolver.ResolveAssemblyToPath(name) is { } found ? Bytes(found) : null;

        public Assembly Bytes(string file) => LoadFromStream(new MemoryStream(File.ReadAllBytes(file)));
    }

    private const BindingFlags AnyStatic = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly;

    /// <exception cref="FileNotFoundException">The assembly does not exist.</exception>
    /// <exception cref="InvalidOperationException">The assembly is not a describable program.</exception>
    public static string DescribeJson(string path)
    {
        var full = Path.GetFullPath(path);
        if (!File.Exists(full)) throw new FileNotFoundException($"assembly not found: {path}", path);
        var context = new Context(full);
        try
        {
            var assembly = Load(context, full, path);
            var program = assembly.GetTypes().FirstOrDefault(t => t.GetMethods(AnyStatic).Any(m => m.GetCustomAttributesData().Any(a => a.AttributeType.Name == "CliModeAttribute")))
                ?? throw new InvalidOperationException($"{Path.GetFileName(path)} has no [CliMode] methods: it is not a program that describes its command line with the shared describer");
            var describer = assembly.GetType("Mono.Options.Describe.OptionSetDescriber")
                ?? throw new InvalidOperationException($"{Path.GetFileName(path)} does not contain the shared OptionSetDescriber");
            var set = Call(program, "BuildOptionSet");
            var meta = Call(program, "Meta");
            var description = Invoke(describer.GetMethod("Describe", BindingFlags.Public | BindingFlags.Static)!, [set, program, meta]);
            return (string)Invoke(description!.GetType().GetMethod("ToJson")!, [], description)!;
        }
        finally { context.Unload(); }
    }

    private static Assembly Load(Context context, string full, string shown)
    {
        try { return context.Bytes(full); }
        catch (BadImageFormatException) { throw new InvalidOperationException($"{shown} is not a managed assembly"); }
    }

    private static object? Call(Type program, string name) =>
        Invoke(program.GetMethod(name, AnyStatic, Type.EmptyTypes) ?? throw new InvalidOperationException($"{program.Name} has no static {name}() method"), []);

    private static object? Invoke(MethodInfo method, object?[] args, object? target = null)
    {
        try { return method.Invoke(target, args); }
        catch (TargetInvocationException ex) when (ex.InnerException is not null) { throw new InvalidOperationException($"{method.Name} failed: {ex.InnerException.Message}", ex.InnerException); }
    }
}
