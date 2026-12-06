using System.Reflection;
using System.Runtime.ExceptionServices;
using REPL.Attributes;

namespace REPL.Core;

/// <summary>Dispatches by reflection: the fallback for assemblies without a generated <c>ReplDispatcher</c>.</summary>
public sealed class ReflectionDispatcher(RuntimeModel model) : IReplDispatcher
{
    public DispatchResult Invoke(string type, string signature, object? target, object?[] args)
    {
        var method = model.Method(type, signature) ?? throw new ArgumentException($"unknown verb {type}.{signature}");
        var inputs = new Queue<object?>(args);
        var call = method.GetParameters().Select(p => p.IsOut ? null : inputs.Dequeue()).ToArray();
        var value = Call(method, method.IsStatic ? null : target, call);
        var outs = method.GetParameters().Select((p, i) => (p, i)).Where(x => x.p.IsOut).Select(x => call[x.i]).ToArray();
        return new DispatchResult(value, outs);
    }

    private static object? Call(MethodInfo method, object? target, object?[] args)
    {
        try { return method.Invoke(target, args); }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            return null;
        }
    }
}
