# Async verbs

A verb may be asynchronous. REPL awaits whatever it returns, supplies the plumbing an async method wants, and lets the user cancel it.

| Return type | What the session does |
|-------------|-----------------------|
| `Task`, `ValueTask` | Waits; prints `ok`. |
| `Task<T>`, `ValueTask<T>` | Waits; prints and remembers the `T` like a synchronous result. |
| `IAsyncEnumerable<T>` | Streams: each item is printed as it arrives, so a long sequence shows progress. Nothing is buffered. |
| anything else | Used as it is. |

A fault inside an async verb is reported as the original exception (`error: InvalidOperationException: ...`), not an `AggregateException`, and the session continues. A
cancelled verb is reported as `cancelled`, not as an error, and does not start a flow.

## Parameters the session supplies

These are never prompted for:

- **`CancellationToken`**: cancelled when the user presses Ctrl-C. The first Ctrl-C asks the verb to stop (`(cancelling; press Ctrl-C again to quit)`) and the session carries on; a
  second Ctrl-C ends the process, for a verb that ignores its token. A verb **without** a token keeps the ordinary behaviour: Ctrl-C ends the process.
- **`IProgress<T>`**: reports synchronously, so each `Report` appears as a `progress: ...` line at once (the framework's `Progress<T>` posts later and can print after the
  command has finished).

Everything else is entered as usual (forms, menus, suggestions).

## In the graph, the generator and the dispatchers

`Task<Session>` is a path to `Session` for flows (the graph sees through `Task`, `ValueTask` and `IAsyncEnumerable`); `Task`, `ValueTask`, `IAsyncEnumerable` and `IProgress` are
library types for REPL0001. Generated types, partial declarations and the compiled dispatcher carry async signatures unchanged (the dispatcher returns the awaitable; the session
awaits it), and the reflection dispatcher does the same.

## A rule for it

Whether async verbs *should* take a token is a project policy, so it is a rule you opt into, not a built-in. The `require-param` template expresses it:

```json
{ "id": "async-cancellation", "code": "ORG900", "kind": "require-param",
  "returnsMatch": "^(Task|ValueTask|IAsyncEnumerable)\\b", "paramType": "CancellationToken" }
```

REPL applies this to itself as `SELF005` (`spec/repl.rules.json`).

## Not covered

Running a verb in the background while you keep typing (`&`), and an `await`-style combinator across several verbs, are not implemented: a command runs to completion (or
cancellation) before the next prompt. REPL's own terminal loop is synchronous.
