# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Status

Phases 1–3 of `docs/roadmap.md` are done (see its status tables): `REPL.slnx` at the repo root, `src/REPL.csproj`
(the `REPL` tool + `REPL.Core`, packed as the `REPL.Tool` dotnet tool; `src/REPL.SDK/` packs the `REPL.SDK` package), `src/REPL.Attributes/` (the attribute
assembly and the `IReplDispatcher` contract consumers compile against, shipped in the same package), and `test/`. All modes are
implemented: `grammar`, `diff`, `generate`, `validate`, `inspect` (incl. flow CRUD) and `interactive` (terminal UI).
Interactive is the default mode (bare `REPL` starts a session; `load` adds assemblies from the file system). Validation is an extensible
rule set (`docs/rules.md`). Event loops use `Loop.Until` (LINQ), because the conventions ban loop statements in `src/`.

**REPL validates itself.** The tool is described with its own attributes (`src/REPL.Core/Domain/`: `Workbench`, verbs on `TypeGraph` and
`GrammaticalFile`, plus the result records) and the `grammar`, `diff`, `generate`, `validate` and `inspect` report run through those verbs
(flow editing, `--list-rules` and the session itself do not; the graph model types other than `TypeGraph` are not nodes). Every build of `src/REPL.csproj` runs `REPL validate` on the REPL.dll it
just produced; if its self-description breaks a rule the build fails with "REPL failed its own validation". To rebuild the tool when its own
rules are what is broken, bypass once with `dotnet build -p:ReplSelfValidate=false`. The policy rules (string inputs declare `[Encoding]`, path-like names are encoded as paths, async verbs take a `CancellationToken`; REPL0306–0309, REPL0600) are built into REPL (`src/REPL.Core/Validation/policy.rules.json`, embedded) and apply to everything built with it; `--disable CODE` opts out.
Every string input declares what it encodes with `[Encoding]` (`docs/encodings.md`); tools live under `tools/`, each in an explicitly named folder, all
built from the single `tools/tools.sln` (`tools/README.md`: spec first, generated partial types, hand-written bodies). Build the tools with `dotnet build tools/tools.sln -c Release`. `commands.md` at the repo root is generated
from `REPL.dll` by `tools/CommandsMD` (it reflects over Mono.Options usage; REPL's commands.json is not persisted), and each tool folder has its own
`commands.md`; tests fail when any drifts.
Warnings are errors in `src/`; the vendored `MonoOptions/Mono.Options.cs` opts out of nullable/obsolete diagnostics for that file only.
`spec/repl.json` is the checked-in spec of the tool;
a test fails when it drifts from the code, and tells you how to regenerate it
(`dotnet run --project src/REPL.csproj -- grammar --assembly src/bin/Debug/net10.0/REPL.dll --out spec/repl.json`).

Versions come from git tags `vMAJOR.MINOR` (version = MAJOR.MINOR.commits-since-tag, SHA compiled into every binary; `Directory.Build.targets`). Distribution: `REPL.SDK` (also carrying CommandsMD and the Mono.Options sources) is consumed from the private folder feed `Feeds/` (`scripts/publish-feed.sh`), with the `REPL.Templates` pack (`templates/`, `dotnet new repl-app`); `AGENTS.md` (root and inside the package) is the guide for agents consuming it; the licence is MIT (`LICENSE.txt`). Keep README.md, AGENTS.md and `docs/distribution.md` true when the package, feed or MSBuild properties change.

## What this is

A C# (.NET 10) REPL (Read, Evaluate, Print, Loop) SDK. It produces a **single** NuGet package that
ships **one executable, `REPL`** — a multi-mode tool. All of the functionality the README calls the
separate `REPLDef` concept (grammar → type graph → generated code) lives inside `REPL` as the `grammar`
and `generate` modes:

- **`REPL`** — reads a project's compiled assemblies via reflection, produces the type graph, and
  enforces the properties/rules below. Runs as a **post-compilation build step**; rule failures and
  property violations are **build errors**. This lets an agentic inner loop iterate on keeping all rules
  true without manual context management.

## Commands

- **Build:** `dotnet build REPL.slnx`
- **Test:** `dotnet test REPL.slnx`
- **Tools:** `dotnet build tools/tools.sln -c Release` (all tools; see `tools/README.md`)
- **Run:** `dotnet run --project src/REPL.csproj -- <mode> [options]` (`REPL` with no mode starts an interactive session; `--help` prints usage; the full reference is `commands.md`)
- **Docs:** `docs/roadmap.md` is the current plan and status; `docs/conventions.md` is enforced by `test/ConventionTests.cs`.

## Build order

The type graph is the anchor. Build order (see `docs/plan.md` for full detail):

1. **`src/REPL.Core`** — canonical graph model, grammar model, and the JSON grammar schema.
2. **Reflection → type graph** — the build-time rule enforcement.
3. **Code generation** — generated C# (commands, forms, flows, state, menus, history, tab completion).

The graph model must be frozen before codegen; otherwise generated files must be rewritten when the
graph shape changes.

## Core concepts (read README.md for full detail)

- **Typed Grammar** — nouns (object types) and verbs (methods on types; verbs may have semantic
  aliases). Records = immutable tuples users enter (via form or as command I/O). Sum types / enums too.
- **Type Graph** — a node is a user-defined type. An *incoming edge* = (method, input param type).
  An *outgoing edge* = (method's return type) or (method's out param type). All features derive from
  this graph.
- **Commands** — defined as C# **attributes on methods**; all input, output, and return types must be
  built-in/library types or nodes covered by the type graph.
- **Flows** — the minimal path/walk between a head node+method and a tail node in the graph, denoted by
  an attribute on the start type/method and an attribute on the tail type/method. The REPL tool
  supports flow introspection and CRUD on the graph.
- **State** — nodes that are process-wide singletons or flow-specific context. A node is one or the
  other (not both); multi-flow context nodes must name each flow. Non-singleton state nodes must be
  immutable records; mutations produce a new instance.
- **Menus / Forms / History / Tab Completion** — UI features driven by the type graph (menus from sum
  types/enum/list values; forms from record/input types with field-level regex and semantic
  validation via attributes).

## Build-time rules (enforced by #REPL#; violations are build errors)

These are the invariants that matter most — get them right or the build fails:

- Every interstitial type in a flow between head and tail **must be implemented and reachable**, else an
  **"incomplete implementation" typegraph error** is raised at build time. The error lists missing
  types/methods, topologically sorted head-to-tail, per flow.
- A state node that is flow-specific context of more than one flow **must name every flow** it is a
  member of, else an **"incorrect state specification" typegraph error** is raised.
- Non-singleton state nodes must be immutable records (mutations create new instances).

## Conventions to follow when source is added

- Keep rule enforcement in the #REPL# post-compilation step and surface violations as **build errors**
  (not warnings), so the agentic inner-loop is tight.
- Follow the attribute-based design: commands, flows, and state are declared via C# attributes on types
  and methods, consistent with the README.
- Target .NET 10; package output is a NuGet `.nupkg`.
