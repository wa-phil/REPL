---
name: csharp-functional-conventions
description: Coding conventions for C# production code under src/ — functional idioms, 2000-line cap, 10% comment budget
metadata:
  type: project
---

C# production code in `src/` follows:
- **Functional over procedural.** No `for` / `foreach` loops. Use LINQ (`Select`, `Where`, `SequenceEqual`, `FirstOrDefault`, `Aggregate`, `HashCode.Combine`). Index-based loops especially are off-limits.
- **File size:** no `.cs` file may exceed 2000 lines.
- **Comments:** no more than 10% of a file's lines (doc comments count) — but the cap targets *meaningful* modules, not doc-comment-only files.

**Why:** declarative, diff-friendly graph model; hard comment ceiling keeps docs tight.

**How to apply:** When writing/reviewing `src/` code, replace any `for`/`foreach` with LINQ, check the 2000-line cap, and watch the comment ratio. The 10% cap applies to *meaningful* files/modules — doc-comment-only files (tiny enums, POCOs) are exempt; don't flag those as violations.
Docs live at docs/conventions.md.
