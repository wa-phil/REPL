# Coding Conventions

These conventions apply to C# production code under `src/`.

## Functional over procedural

Use LINQ and functional idioms — never `for` / `foreach` loops. Prefer
`.Select`, `.Where`, `.SequenceEqual`, `.FirstOrDefault`, `.Aggregate`, etc.
Index-based loops especially are discouraged. This keeps the code declarative
and the graph model easy to reason about.

## File size

No `.cs` file may exceed 2000 lines.

## Comment budget

Comments must never exceed 10% of a file's lines (including doc comments). Keep
them tight and add-only: comments document *why* something is the way it is, not
what the code already says.

See [[CLAUDE.md]] for build-time rules and the overall structure of the SDK.
