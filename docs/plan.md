# REPL SDK — Plan and Bring-Up Sequence

> Operational companion to [design.md](design.md). The milestone ordering here is superseded by [roadmap.md](roadmap.md), which carries the current status; M0–M3 below are historical.

## 1. Dependency graph (drives build order)

```
Attributes          ──┐
                      ▼
Grammar model        ──▶ Graph model  ──┬──▶ Reflection builder
(JSON schema)          │                 ├──▶ Code generator
                       ▼                 ├──▶ Validators
     Grammar→graph builder ──────────▶ (all modes: grammar/generate/validate/
                                       interactive, inspect)
                                     └──▶ Build integration (.targets)
                                        └──▶ UI → CLI wiring
```

The **graph model is the anchor** — either it produces the graph or consumes it. The highest-leverage
check is the **equivalence invariant**: the grammar-built graph and the reflection-built graph must be
*identical*. That is why it is built before the builders.

## 2. Bring-up sequence (milestones, tightest loop first)

**M0 — First build works (unblocks everything).**
`REPL.slnx` + `src/REPL.csproj` (net10.0, Exe) + a stub `REPL` that prints `--version`; a bare test
project. Verify `dotnet build` and `dotnet test` on this machine.
→ *Milestone:* a green skeleton build.

**M1 — Anchor + contract.**
Canonical `TypeGraph`/`Node`/`Edge`, grammar JSON schema (POCOs), deterministic serialization, equality.
→ *Unit test:* hand-build a graph → serialize → deserialize → assert equal.
→ *Why first:* the graph contract is the whole ballgame; prove equality before writing builders. **Open
decision here — grammar JSON schema (flagged as open in design §15).**

**M2 — Grammar→graph (first end-to-end win).**
Attributes + `[grammar]` annotations + the grammar→graph builder.
→ *CLI:* `REPL grammar --grammar sample.json --out graph.json` on a small sample.

**M3 — Reflection→graph + equivalence proof (critical path).**
Build the graph from a consumer assembly via reflection.
→ *Unit test:* grammar-built graph == reflection-built graph on the same inputs. This is the earliest
possible architecture proof — do it here, even on a trivial graph.

**M4 — Codegen.**
Generate compilable C# (dispatchers, form metadata, flow scaffolding, tab catalogs).
→ *Loop-close:* generate → reflect → compare to the original graph. (Depends only on the graph, so it
could run parallel with M5.)

**M5 — Validators (the value prop).**
Commands → Flows → State → Forms, in that order. Get the **flow topological error format** exactly right
here (README-specified).
→ *Integration:* a deliberately-broken sample; assert `REPL validate` fails with the documented error.

**M6 — Build integration (first real agentic win).**
`.targets` `AfterTargets=Compile` calling `REPL validate`. Show the sample project failing then passing at
build time.

**M7 — UI (independent track).**
Terminal abstraction (raw mode + fallback) → command driver → menus → forms → history → tab completion →
state/flows. Smoke-test in a pseudo-TTY.

**M8 — Polish.**
`REPL inspect`, full suite, sample consumer project (correct + broken), NuGet packaging (single package,
single exe).

## 3. Critical path & parallelization

```
M0 → M1 → M2 → M3 → M5 → M6          ← critical path (the value proposition)
                             ├── M4  (codegen; parallel with M5)
                             └── M7  (UI; parallel from M3)
```

Validators (M5) are the whole point, so they are prioritized over codegen (M4) and UI (M7). Both of those
only depend on the frozen graph model, which M1–M3 lock in.

## 4. Risks the ordering protects against

- **Don't build codegen before the graph model is frozen** (M1), or you rework every generated file when
  the graph shape changes.
- **Don't build the entire UI before you have a graph to drive** — a minimal command driver first (end of
  M7) makes the rest trivial.
- **Verify the .NET 10 SDK is present at M0** — everything assumes a working toolchain.
- **The equivalence test (M3) is your architecture canary** — if it fails, the graph/grammar design (M1)
  needs changing; it is cheap to fix there.

## 5. Order of operations

```
M0 → M1 → M2 → M3 → M4 → M5 → M6 → M7 → M8
                     ↘         ↙
                 (M4/M5/M7 may run in parallel once M3 is proven)
```
