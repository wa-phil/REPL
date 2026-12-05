# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Status

This repository currently contains only `README.md` and `.gitignore` — the C#/.NET 10 implementation
does not exist yet. Nothing has been built, so there are no build/lint/test commands to run until source
is added. The sections below capture the architecture and, critically, the **build-time enforced rules**
that any implementation must satisfy.

## What this is

A C# (.NET 10) REPL (Read, Evaluate, Print, Loop) SDK. It produces a **single** NuGet package that
ships **two standalone executables**:

- **`REPLDef`** — reads a typed *grammar* and produces a *type graph*. Bootstraps type graphs for new
  projects.
- **`REPL`** — reads a project's compiled assemblies via reflection and produces the type graph, and
  enforces the properties/rules below. Runs as a **post-compilation build step**; rule failures and
  property violations are **build errors**. This lets an agentic inner loop iterate on keeping all rules
  true without manual context management.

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
