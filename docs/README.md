# docs

Design and planning documents for the REPL SDK.

| File | Summary |
|------|---------|
| [design.md](design.md) | Implementation plan for the REPL SDK: package/executable model, multi-mode `REPL` CLI, canonical type graph, grammar (JSON), code generation, validation engine, build integration, terminal UI, roadmap, and risk areas. |
| [plan.md](plan.md) | Bring-up sequence and build order: the module dependency graph, milestone-based milestones (M0–M8), critical path, parallelization, and risks. |
| [roadmap.md](roadmap.md) | Current plan and status: evaluation, the revised gated step sequence (supersedes plan.md's milestone order), decisions taken, and per-step evidence. |
| [async.md](async.md) | Async verbs: awaited result shapes, streaming, supplied `CancellationToken`/`IProgress<T>`, cooperative Ctrl-C. |
| [distribution.md](distribution.md) | How REPL is consumed: private feed + template pack (decided), with the options that were weighed. |
| [encodings.md](encodings.md) | The encoding language (`[Encoding]`): paths, lists, maps, escaping, canonical spelling, and what reads it. |
| [../commands.md](../commands.md) | REPL's command line as a man page in markdown, at the repository root. **Generated** from `REPL.dll` by `tools/CommandsMD` (REPL's `commands.json` is not kept). |
| [../tools/README.md](../tools/README.md) | The tools folder: one explicitly named folder per tool, built from `tools/tools.sln`; how tools are built spec first. |
| [rules.md](rules.md) | Writing validation rules: JSON templates, plugin assemblies, the contract, and the built-in codes. |
| [conventions.md](conventions.md) | Coding conventions for `src/`, enforced by `test/ConventionTests.cs`. |

## Sub-directories
| Directory | Summary |
|-----------|---------|
