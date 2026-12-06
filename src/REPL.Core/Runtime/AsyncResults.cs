using System.Reflection;

namespace REPL.Core;

/// <summary>
/// Awaits whatever an async verb returned: Task, Task&lt;T&gt;, ValueTask, ValueTask&lt;T&gt;, or IAsyncEnumerable&lt;T&gt; (streamed item by item through
/// <paramref name="onItem"/>, so a long sequence prints as it arrives). Anything else is returned as it is.
/// </summary>
public static class AsyncResults
{
    public sealed record Outcome(object? Value, bool Streamed);

    private static readonly MethodInfo StreamMethod = typeof(AsyncResults).GetMethod(nameof(Stream), BindingFlags.NonPublic | BindingFlags.Static)!;

    /// <param name="ct">Cancels an async sequence between items. A task is always waited on to its end: abandoning it would leave work running behind the prompt.</param>
    /// <exception cref="OperationCanceledException">The awaited work itself was cancelled.</exception>
    public static Outcome Await(object? value, Action<object?> onItem, CancellationToken ct) => value switch
    {
        null => new Outcome(null, false),
        Task task => new Outcome(Result(task), false),
        _ when IsValueTask(value.GetType()) => Await(value.GetType().GetMethod("AsTask", Type.EmptyTypes)!.Invoke(value, null), onItem, ct),
        _ when AsyncSequenceItem(value.GetType()) is { } item => Streamed(value, item, onItem, ct),
        _ => new Outcome(value, false),
    };

    private static object? Result(Task task)
    {
        task.GetAwaiter().GetResult();
        var result = task.GetType().IsGenericType ? task.GetType().GetProperty("Result")!.GetValue(task) : null;
        return result?.GetType().Name == "VoidTaskResult" ? null : result;
    }

    private static bool IsValueTask(Type type) =>
        type == typeof(ValueTask) || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ValueTask<>));

    private static Type? AsyncSequenceItem(Type type) =>
        type.GetInterfaces().Concat([type]).FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IAsyncEnumerable<>))?.GetGenericArguments()[0];

    private static Outcome Streamed(object source, Type item, Action<object?> onItem, CancellationToken ct)
    {
        ((Task)StreamMethod.MakeGenericMethod(item).Invoke(null, [source, onItem, ct])!).GetAwaiter().GetResult();
        return new Outcome(null, true);
    }

    // The built-in async LINQ consumes the sequence in order; the side effect in Select is what prints each item as it arrives.
    private static async Task Stream<T>(IAsyncEnumerable<T> source, Action<object?> onItem, CancellationToken ct) =>
        await source.Select(item => { onItem(item); return item; }).CountAsync(ct);
}
