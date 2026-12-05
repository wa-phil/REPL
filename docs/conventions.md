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

On any meaningful file or module, comments must never exceed 10% of the lines.
Keep them tight and add-only: comments document *why* something is the way it
is, not what the code already says. Doc-comment-only files (tiny enums, POCOs,
interfaces) are exempt — the cap targets real modules where comments dilute the
code.

See [[CLAUDE.md]] for build-time rules and the overall structure of the SDK.
