# REPL SDK: evaluation and recommended course changes

## Context
You asked for an evaluation of the recorded plan (`docs/plan.md`, `docs/design.md`, `CLAUDE.md`), the git history and the progress so far. You also asked which changes would get this implemented correctly, with high validation, in reasonable time. This is a read-only review. I did not run `dotnet build` or `dotnet test`, because plan mode bars it. "M0–M3 green" was confirmed at Step 0: 10 tests pass; running `dotnet test REPL.slnx` is step 0.

## Status

| Step | State | Evidence |
|------|-------|----------|
| 0 Baseline | done | 10 tests green at start; smoke test no longer hardcodes a path |
| 1 Graph model | done | kinds, fields, enum values, aliases, ordered params, annotations; mutation tests break equivalence |
| 1b Reverse path + diff | done | `grammar --assembly`, `diff`; each single mutation yields exactly one diff entry; `RoundTripTests` checks extract→diff-clean over real C# (out-before-input via `position`, externals, nullable value types, overloads, statics); name collisions and orphan flow attributes are rejected |
| 2 Attributes | done | `REPL.Attributes` (plural namespace: `REPL.Attribute` would shadow `System.Attribute`); attribute-driven reflection |
| 3 Build integration | done | `REPL.SDK` package + `.targets` (`-p:ReplGrammar=spec.json` forwards the spec); sample consumer fails then passes `dotnet build` for REPL0001 and REPL0100; `REPL.Attributes` is a second csproj in the same package |
| 4 Validators | done | REPL0001–0303 with golden-text tests (see design §7.1); library/external types do not trip REPL0001 |
| 5 Codegen | done (slice + catalog) | grammar → generate → Roslyn compile → reflect → equal, over `samples/` corpus; `ReplCatalog` for tab completion/forms. Dispatchers wait for the runtime |
| 6 Inspect, docs | done | `inspect` report; docs refreshed |
| open | not started | `interactive` terminal UI; richer `inspect` CRUD of flows |

Decisions taken: definition of "implemented and reachable" as recommended (design §7.1); single package with `REPL.Attributes` as a
second project; `MetadataLoadContext` for consumer assemblies; terminal UI deferred.

## Verdict
The plan's shape is sound. The value proposition is build-time validation, so validators come first and the terminal UI is independent. The build order anchored on the graph is also right.

Progress is real but thinner than the plan says. About 650 LOC and 10 tests exist, covering M0–M3. All 10 tests exercise one 3-verb toy subject. The plan treats the graph model as frozen after M1–M3, and it isn't. The sections below show why, and the fix has to come before M4 and M5. If you do that fix and build a walking skeleton of the build integration early, the remaining work is well-scoped.

## Findings (all verified by reading the code)

1. **The graph model can't be frozen yet.**
   - `TypeGraphNode` and `TypeGraphEdge` carry only `(name, role, verb, target)`.
   - They have no node kind (noun, record or enum), no record fields, no enum values, and no aliases or parameter names/order.
   - They have no annotations (command, flow head/tail, state, form regex, semantic validator).
   - M4 (codegen) and M5 (validators) need all of these. If codegen is built on this model, its output gets rewritten, which is the exact failure `plan.md` §4 says to avoid.
   - Everything in `GrammarField`, `GrammarVerb.Aliases` and `GrammarEnum.Values` is parsed and then discarded by `GrammarGraphBuilder`.

2. **The equivalence proof is weak.**
   - `test/ReflectionSubject.cs` declares `Credentials(Token Token)`, but the test grammar says `"fields": []`.
   - The graph can't see the difference, so the test passes without proving the two builders agree on records.
   - Both sides are hand-written to match each other. There is also no negative test: a mutated subject must make the graphs differ.

3. **The attribute library does not exist.**
   - `design.md` §4.3 and `plan.md` M2 call for `REPL.Attribute`, but there isn't one.
   - `ReflectionGraphBuilder` picks nodes by namespace string and treats every public instance method as a verb.
   - That contradicts the attribute-based design in `CLAUDE.md`.
   - It also mishandles overloads (the graph has no way to tell them apart), generic, array and nullable types (names come from `Type.Name`), hand-written property getters, and static methods.
   - Without attributes, flows, state and commands can't be expressed at all. That is the whole product.

4. **"Implemented and reachable" has no definition.**
   - A compiled assembly can't reference a type that doesn't exist, so a missing interstitial type is invisible to reflection alone.
   - The rule only works as *expected graph versus actual graph*. The expected graph comes from the grammar or a declared flow (A.B → C). The actual graph comes from reflection.
   - The validator's input contract, and the "incomplete implementation" error, depend on this. It is flagged as Decision 1 below.

5. **Unverified assumptions in the riskiest area (build integration).**
   - **Attribute assembly:** the single `REPL.csproj` is an `Exe`. Consumers must compile against the attribute types, and referencing an exe from a consumer is awkward. Whether one project can ship both the attribute assembly and the tool is untested.
   - **Assembly loading:** `validate` has to load a foreign compiled assembly. `Assembly.LoadFrom` locks files and fails on dependency and version mismatch. `MetadataLoadContext` is the usual answer, but then the `typeof(X) ==` checks in `ReflectionGraphBuilder` and the planned attribute checks must become name-based.
   - **Target timing:** `design.md` §10's `AfterTargets="Compile"` fires before the assembly is copied to the output directory, so the hook point needs care.
   - Both assumptions surface at M6. The plan should test them much earlier.

6. **Smaller correctness and validation gaps.**
   - The grammar builder does no semantic checks: it doesn't catch dangling type references, duplicate verbs or names, or a bare output that silently becomes an Input edge. `samples/login.json` itself declares `Session` as both noun and record.
   - `SmokeTests` hardcodes `bin/Debug/net10.0/REPL.dll` and depends on a prior build. `Deserialize_GrammarFile_RoundTripsEqual` doesn't round-trip. The CLI has no tests for exit codes.
   - The conventions (no `for`/`foreach`, 10% comment budget, 2000-line cap) are declared in `docs/conventions.md` but not enforced anywhere. `TypeGraphBuilder` already carries heavy doc-comments, and the `foreach` ban is a prime violation of its own convention.

7. **Docs drift.**
   - `design.md` says `System.CommandLine` but the code vendors `Mono.Options`.
   - `README.md` references `REPL.sln`, but the file is `REPL.slnx`.
   - `CLAUDE.md` still says "M0 skeleton is built".
   - `design.md` §12 cites "§11" as the equivalence section, but §11 is the terminal UI.
   - `src/README.md` says Mono.Options lives under `REPL.Core`.
   - `Program.cs` points at the wrong Mono.Options path.
   - `plan.md` still shows the milestone ordering as unreviewed.

## Recommended changes, in order

**Step 0. Baseline.** Run `dotnet build REPL.slnx && dotnet test REPL.slnx`. Fix the `SmokeTests` path (make the test project reference the exe project's output instead of hardcoding it). Commit the result as the baseline.

**Step 1. Reopen the graph model (do before any codegen).**
- Give verbs first-class status: ordered, named parameters, aliases, and method vs static.
- Add node kind (noun, record, enum), record fields (name, type, regex, validator), and enum values.
- Add a generic annotations bag (command, flow head/tail, state kind with flow names).
- Widen equality and the serializer to cover all of it, and keep determinism.
- Update `GrammarGraphBuilder` and `ReflectionGraphBuilder` together, and add the canonical type-name function (generics, arrays, nullable) in one place.
- Gate: the equivalence test must fail when a field, alias or enum value differs.

**Step 1b. Reverse path: reflection → grammar, and a spec/implementation diff (your addition).**
- Add `GrammarFromGraphBuilder` (graph → `GrammaticalFile`). With the Step 1 model this is lossless, so `grammar → graph → grammar` is a round trip. Add a canonical, ordered grammar writer so the output is deterministic and diffable.
- New modes: `REPL grammar --assembly x.dll --out spec.json` (extract the grammar from an implementation) and `REPL diff --grammar spec.json --assembly x.dll`. The diff reports added, removed and changed nodes, verbs, fields and enum values as a structured list, and exits non-zero on drift.
- The diff runs in both directions (spec is missing something the code has, and code is missing something the spec has) and is the same engine the flow validator in Step 4 uses for "expected graph vs actual graph".
- Gate: `grammar → graph → grammar` is a fixed point; reflect a fixture, extract the grammar, and the diff against the original is empty; each single-element mutation of either side produces exactly one expected diff entry.

**Step 2. Attribute library, and attribute-driven reflection.**
- Add `REPL.Attribute` with `[Command]`, `[FlowStart]`, `[FlowTail]`, `[StateSingleton]`, `[StateFlowContext]`, `[RegexConstraint]` and `[SemanticValidation]`, as in `design.md` §4.3.
- Replace namespace-plus-every-public-method discovery with attribute discovery.
- Match attributes by full type name, not `typeof`, so Step 3's loading approach works.
- Gate: reflection fixtures covering overloads, generics, static methods and properties.

**Step 3. Walking skeleton of build integration (pulled forward from M6).**
- Pack the SDK as a NuGet package. Add a tiny sample consumer `.csproj` that references it from a local feed.
- Add the `.targets` that runs `REPL validate`. Use one trivial rule (for example "command parameter type is not a node or built-in") that fails the build.
- This settles the attribute-assembly question and the load-context question while changing them is still cheap. If a single csproj can't do both jobs, split out `REPL.Attribute` as a second project inside the same package. That keeps "one package, one exe".
- Gate: the sample fails `dotnet build` with a readable error, then passes once fixed.

**Step 4. Validators in the order flows, state, commands, forms.**
- Each validator gets a passing fixture, a failing fixture, and golden error text.
- The flow validator should use the Decision 1 definition and unit-test the shortest-path and topological ordering hard (cycles, multiple tails, diamond graphs, unreachable tail, tail reachable only through an unimplemented interstitial type).
- Gate: each fixture asserts exit code and the exact error text.

**Step 5. Thin codegen slice, then full M4.**
- First emit only types, signatures and attributes from a grammar.
- Then use a corpus-driven oracle: grammar → generate → compile (Roslyn in a test) → reflect → graph equals the grammar graph.
- This replaces hand-matched pairs with a generated check across many grammars, and it is the real "architecture canary" `plan.md` §4 wants.
- Dispatchers, form metadata and tab catalogs come after that slice is green.

**Step 6. Defer the terminal UI (M7) out of v1.**
- It is the largest and most platform-risky surface, and it isn't the value proposition. `REPL interactive` stays a stub, and `inspect` ships only the read-only flow and graph report.
- This is your call. See Decision 2.

**Cross-cutting (cheap, do early).**
- Add a test or analyzer that enforces the conventions (no `for`/`foreach` or loop keywords under `src/`, 2000-line cap, comment ratio on non-trivial files).
- Add CLI exit-code and golden-output tests.
- Add semantic checks to grammar loading (dangling references, duplicates).
- Do one docs cleanup commit for finding 7.

## Revised milestones (one gate each)
| # | Deliverable | Verification gate |
|---|-------------|-------------------|
| 0 | Baseline build and test, fix smoke test | green `dotnet test REPL.slnx` |
| 1 | Reopened graph model + both builders | equivalence test fails on field, alias or enum-value mutation |
| 1b | Reflection → grammar extraction + `diff` mode | grammar round-trips; per-mutation diffs are exact |
| 2 | Attribute library + attribute-driven reflection | fixtures for overloads, generics, statics |
| 3 | Pack + sample consumer + `.targets` + one trivial rule | sample fails then passes `dotnet build` |
| 4 | Validators: flows, state, commands, forms | pass/fail fixture and golden error text for each |
| 5 | Thin codegen, then full codegen | grammar → generate → compile → reflect → equal, across a corpus |
| 6 | `inspect`, NuGet polish, docs | sample consumer builds green end to end |
| later | Terminal UI | pseudo-TTY smoke tests |

## Open decisions for you
1. **Definition of "implemented and reachable."** I recommend: a flow is declared as head (A.B) to tail (C), either via attributes or in the grammar. The grammar is the expected graph, and reflection is the actual one. The error lists the expected-but-missing types and methods, topologically sorted head-to-tail, per flow. The alternative is expected = attributes only, which can't detect a missing type.
2. **UI scope for v1.** I recommend cutting it and revisiting after Step 5. The alternative is keeping a minimal command driver.
3. **Single csproj.** Keep one project unless Step 3 shows it can't also supply the attribute assembly. If it can't, add a `REPL.Attribute` project in the same package.
4. **Loading consumer assemblies.** I recommend `MetadataLoadContext` (inspection only, no file locks, name-based attribute matching) over `Assembly.LoadFrom`.

## Verification of this plan
These are the checks I'd run once you approve it:
- `dotnet build REPL.slnx && dotnet test REPL.slnx` before any change.
- After each step, run its gate from the table above.
- At Step 3, run `dotnet build` on the sample consumer and confirm the intentionally broken version fails.

# Phase 2: runtime, dispatchers, flow CRUD, nullability

Scope (requested): the interactive terminal UI, generated dispatchers, flow CRUD in `inspect`, then nullable-reference
annotations. Same discipline as phase 1: one commit per step, each with a verification gate, conventions enforced by
`test/ConventionTests.cs` (no loops: the event loop is a LINQ-based `Loop.Until` helper).

## Design decisions

- **Testability first.** Everything interactive is a pure state machine (`MenuModel`, `LineEditor`, `History`, `Completer`,
  `FormModel`) driven by key events, with a thin `ITerminal` (`ConsoleTerminal` for real use, a scripted terminal in tests).
  Rendering is a pure function from model to lines, so ANSI output is unit-tested without a TTY.
- **Raw mode** is `Console.ReadKey(intercept: true)` (the runtime owns termios); when stdin or stdout is redirected the
  session falls back to plain line input. A real pseudo-TTY smoke test (python `pty`) covers the raw path on Unix.
- **`interactive` executes code**, so it loads the assembly with `Assembly.LoadFrom` (unlike `validate`, which only inspects).
- **Dispatch.** `IReplDispatcher` lives in `REPL.Attributes` so generated code can implement it without referencing the tool.
  `generate` emits `ReplDispatcher` (a compiled switch over `Type.Signature`, no reflection); `ReflectionDispatcher` serves
  hand-written assemblies. The session prefers a dispatcher found in the assembly, else reflection. Generated stubs now throw
  `NotImplementedException("Type.Signature")` so routing is testable.
- **State.** `[StateSingleton]` types are created once; flow-context records are replaced by the newest returned/out value of that
  type (immutable records, so replacement is the mutation); other nouns get one lazily created instance.
- **Forms** are built from runtime types plus graph field metadata: bool is True|False, numerics parse, strings honour the
  regex, enums use a menu (flags enums multi-select, via a new `flags` enum annotation), records recurse, lists collect until blank,
  and the semantic validator is invoked by name.
- **Flow CRUD** edits the grammar file (the spec): `inspect flows`, `flow show|add|update|remove`. Endpoints are `Type` or
  `Type.Verb`; add/update validate that endpoints exist and report whether a path exists. With `--assembly`, `show` also reports
  implementation status (the REPL0100 view).
- **Nullability.** Nullable reference annotations become part of the canonical type string (`string?`, `List<string?>?`), read
  with `NullabilityInfoContext` (verified against `MetadataLoadContext` first). The grammar's "reject `T?`" rule is dropped;
  oblivious and non-null are both written without `?`.

## Status (phase 2)

All of steps 7–13 are done; the table below records what was built and the evidence. Changes from the plan, found by the
advisor review and by the gates themselves: `generate --emit` can emit the dispatcher alone (real consumers write their own types);
flow context is keyed by (flow, type) so flows never leak into each other; flags enums are modelled as `None = 0` plus consecutive
single bits and anything else is rejected; flow edits splice the original text (byte-exact add/remove) instead of re-serializing;
`MetadataLoadContext` and runtime `NullabilityInfoContext` agree for reference types but not for `Nullable<T>`, so value nullables
are named from the type; signatures are value-type aware (`Color?` stays distinct from `Color`, set from the graph's enums); `[Node]` structs are rejected; the inspector always falls back to the tool's own `REPL.Attributes`.

Known limits: nullable value types other than builtins, library value types and enums (e.g. `Point?` of an external struct) are rejected;
`ref`/`in` parameters and `[Node]` structs are rejected; generated dispatchers assume one namespace; no packed consumer has been run
with a *generated* dispatcher (only with reflection dispatch); a file that already contains an empty `"annotations": {}`/`[]` loses it when the last flow annotation is removed
(semantically identical); Windows console behaviour is untested; the pseudo-terminal test needs Unix and python3 (it reports
"skipped", never silently passes, when they are missing); piped sessions echo prompts but not input; a long input line that wraps the
terminal redraws only its last row.

## Steps and gates

| Step | Deliverable | Gate |
|------|-------------|------|
| 7 | `ITerminal`, `Loop.Until`, `MenuModel`/renderer/driver | filtering, wrap, scroll indicators, `# available (# filtered)`, truncation with `...`, Enter/Esc/space all asserted; scripted-terminal run |
| 8 | `LineEditor`, `History`, `Completer` | editing keys, up/down history, tab cycling and common-prefix completion over the graph |
| 9 | Value parser/formatter, `FormModel` + runner | every field kind, regex and semantic validation errors, nested records, lists, flags |
| 10 | `IReplDispatcher`, `ReflectionDispatcher`, generated `ReplDispatcher`, `StateStore` | generated dispatcher compiles across the corpus and routes by signature incl. overloads/static/out; reflection dispatcher parity; state rules |
| 11 | `REPL interactive` session + CLI | scripted full sessions; piped-stdin fallback; pty smoke test with arrow/tab keys |
| 12 | Flow CRUD in `inspect` | add/update/remove/show round-trips on the grammar file; errors for unknown endpoints; assembly status |
| 13 | Nullable reference annotations | extract-then-diff clean for `string?`, `List<string?>`, `Foo?[]`; oracle corpus with nullable grammars; docs updated |

# Phase 3: interactive by default, assemblies from the file system, self-hosting, extensible rules

Feedback that started this phase: (1) interactive should be REPL's default mode; (2) assemblies should be addable from the current
working directory, with the file system as the menu; (3) REPL is now rich enough to be pointed at itself, so it should validate
itself; (4) validations should be extensible generically.

## Design decisions

- **Rules are data and plugins, not a hard-coded list.** `IRule` (id, description, codes, `Check(RuleContext)`) and a `RuleSet`
  registry; the four built-in validators become rules in `RuleSet.Default`. Three ways to extend, all feeding the same set:
  code plugins (any assembly that references the tool and holds `IRule` classes), declarative JSON rules (templates: `name-pattern`,
  `require-annotation`, `forbid-type`, `max-parameters`, no code), and in-process `RuleSet.With`. `--disable CODE` turns rules off;
  `--list-rules` and the `rules` built-in print the catalog. Plugins execute code during validation, so they are opt-in (`--rules`,
  `-p:ReplRules=`), never discovered implicitly.
- **A session is a workspace of programs.** Each loaded assembly is a self-contained `Program` (model, dispatcher, state store, forms,
  flows, command index); the session routes words across programs, asks which one on ambiguity, and aggregates the built-ins.
  `load` opens a file-system menu rooted at the working directory (`..`, sub-directories, `*.dll`; Enter descends or loads, Esc cancels);
  `load <path>`, `assemblies`, `unload <name>` are the scriptable forms.
- **Interactive is the default mode.** `REPL` with no mode, or with only `--assembly`/`--history`, starts a session (empty when no
  assembly is given); usage moves to `help`/`--help`. An unknown mode is still an error.
- **Self-hosting.** REPL describes itself with its own attributes: a small domain facade (`Workbench` plus verbs on `TypeGraph`,
  `GrammaticalFile`, and record results `Violation`, `DiffEntry`, `GeneratedFile`) whose flows (`check`, `diff`, `author`) are real
  flows. Gates: `REPL validate` passes on `REPL.dll` (also run as a post-build step on every build of the tool), a checked-in spec
  `spec/repl.json` equals a fresh extraction (self-diff), and a piped `REPL interactive --assembly REPL.dll` session reflects and
  validates another assembly using REPL's own commands. Large values print through `ToString()` when a type defines one, so a graph shows as
  `TypeGraph(12 nodes)`, not a dump.

## Steps and gates

| Step | Deliverable | Gate |
|------|-------------|------|
| 14 | `IRule`/`RuleSet`, built-ins as rules, JSON rule templates, plugin assemblies, `--rules/--disable/--list-rules`, MSBuild props | every built-in code still golden-tested; a plugin assembly and a JSON rule each fail a build with their own text; disabling works |
| 15 | Multi-assembly workspace, file-system menu, `load/unload/assemblies/rules` | two assemblies in one session; menu navigation by scripted keys and by numbered choices; ambiguity across assemblies |
| 16 | Interactive as the default mode | no-arg and `--assembly`-only start sessions; usage via `help`; existing CLI contracts unchanged |
| 17 | Self-hosting facade, self-spec, self-validate build step, ToString printing | the three self-hosting gates above, plus a rule that breaks REPL's own build when its self-description drifts |

## Amendments after review (these supersede the decisions above where they differ)

- **Loading.** The default load context cannot hold two assemblies with one simple name and cannot unload. Each program gets its own
  *collectible* `AssemblyLoadContext` that resolves its own dependencies from `deps.json` and shares `REPL.Attributes` with the tool
  (so dispatcher types stay assignable). Gates: reload after rebuild, two same-named assemblies side by side, REPL's own `REPL.dll`.
- **Plugins are consumable.** Rule authors compile against the tool's own assembly shipped in the package (`tools/net10.0/REPL.dll`),
  referenced via `-p:ReplPlugin=true` in the package's `.targets` (no extra `lib/` pollution for ordinary consumers). Gate: a rule project
  that references only `REPL.SDK` from the local feed, and a consumer that sets `ReplRules` and fails with the plugin's code.
- **Generic means custom annotations too.** New `[Tag("name")]` becomes the graph annotation `tag:name`; the code generator round-trips it
  and JSON rules (`require-annotation`) can key on it.
- **Rule hygiene.** Each rule is isolated (a throwing rule becomes REPL0900, not REPL0999); codes `REPL0000`–`REPL0999` are reserved for
  built-ins and duplicates are rejected; a rule reporting an undeclared code is REPL0901; an unknown `--disable` code is an error;
  disabled codes are printed on every run. `RuleContext.Assembly` is inspection-only under `validate`.
- **Self-hosting has teeth.** The pipeline types are annotated (`TypeGraph`, `GrammaticalFile`, results; not the rest of the graph model) and
  `grammar`, `diff`, `generate`, `validate` and the `inspect` report run *through* the annotated verbs (`Workbench`), so REPL validates code that
  actually executes; flow editing, `--list-rules` and the session do not. Negative gate: a mutated `spec/repl.json` must fail with REPL0100.
  Bootstrap safety: the self-validation build step has an opt-out (`-p:ReplSelfValidate=false`, named in its error text and CLAUDE.md);
  spec drift is checked in a test, never in the build. State attributes only where a verb needs them.
- **Default mode.** Bare `REPL` plus another mode's options (a forgotten mode word) exits 2 instead of starting a silent session;
  `--help` prints usage. Pty gate: bare `REPL`, `load`, navigate the file menu, run a command.
- **File-menu fixtures.** Reference assemblies under `obj/**/ref`, a native dll, a dll without `[Node]` types, an unreadable directory,
  the file-system root.
- **Not supported (documented):** cross-assembly flows and state; `ToString()` printing changes output for consumer types that override
  it; plugins execute code during the build.

## Status (phase 3)

Steps 14–17 are done. Evidence and the things the gates found:

| Step | Evidence |
|------|----------|
| 14 Rules | `IRule`/`RuleSet`; built-ins as rules; JSON templates; plugins compiled against only `REPL.SDK` (`samples/RulePlugin`) fail a consumer's real build with their own code, `ReplDisable` clears it; `[Tag]`; hygiene (reserved/duplicate codes, isolation, unknown disable) |
| 15 Workspace | `LoadedProgram`; collectible contexts; same-named assemblies side by side; reload; the tool's own `REPL.dll`; file menu with reference/native/attribute-free/unreadable/root fixtures. **Found:** memory-mapped loading let a rebuild crash the host (SIGBUS), so assemblies load from bytes, with a regression test |
| 16 Default mode | bare `REPL`, `--assembly`-only, stray options exit 2, `--help`; real pty gate: bare `REPL`, `load`, descend, load, run a command |
| 17 Self-hosting | annotated real types; CLI modes run through the verbs; build-time self-validation with named opt-out (verified both ways); `spec/repl.json`; self-diff; mutated spec fails REPL0100; REPL (piped) reflects and validates another assembly using its own commands |

Also fixed after the final review: `cd`/`load` take paths with spaces and `~`; Ctrl-C is a key only while waiting for input (a running verb is
interrupted by it, proven on a pty); the inspector reads the subject from bytes (rebuilding it while inspected cannot crash the tool); a clean
clone builds and passes (`DOTNET_HOST_PATH` is used for the tool calls); the self-description gained a `build` flow with an interstitial node,
a singleton and a regex constraint.

Not supported / limits: rules need `--assembly` (running them on a grammar alone is a small extension); grammar and graph-build errors (REPL0000,
REPL0400) are not rules and cannot be disabled; a plugin's own package dependencies are not resolved; `--rules plugin.dll` from a REPL-in-REPL
session fails as a "different copy of REPL.dll"; byte-loaded assemblies have an empty `Assembly.Location` and native dependencies do not resolve;
`load`, `unload`, `assemblies`, `rules`, `cd`, `pwd` shadow bare verbs of those names (`type verb` still reaches the verb); bare `REPL` starts a
session instead of printing usage (`--help` prints it); cross-assembly flows and state; rule plugins run code in the validating process; `ToString()` printing changes output
for consumer types that define one; spec drift is a test, not a build error (so the tool can always be rebuilt); a plugin must be compiled
against the same REPL.SDK version it runs under; Windows is untested.

# Phase 4: wiring session state into parameters

Feedback: `Workbench Reflect` asked for an assembly path although assemblies were loaded (blank input then failed with "assembly not found:"), so
session state was not wired to the parameters that need it. And: could a rule have caught that?

## Design

- **Suggestions.** `[Suggest("param", "source")]` on a verb declares where a parameter's values come from. It becomes the verb annotation
  `suggest:param=source` (so it survives reflection, grammars, diffs and code generation like any annotation). Sources the session provides:
  `assemblies` (paths of the loaded assemblies) and `files:<glob>` (matching files in the working directory). A parameter with a source is
  entered by choosing from the suggestions, with "(other...)" to type a value; with a single suggestion that is the obvious choice.
- **A rule that catches the gap.** A built-in rule cannot know that a string is a path, but a project can say so: the `require-annotation`
  template gains `select: "params"` with `nameMatches` and `{param}` in `require`, so "a parameter named like a path/file/assembly must declare
  a source" is a JSON rule, not code. REPL applies its own (`spec/repl.rules.json`) during its self-validation, so the original omission now fails
  the tool's own build. Gate: remove a `[Suggest]` and the build fails with that rule's code.
- **Blank is not an assembly.** `Workbench.Reflect`/`LoadGrammar` reject blank paths with a message that says what to do.

## Status (phase 4)

Done. A clean build has zero warnings (the vendored `Mono.Options.cs` opts out of nullable/obsolete diagnostics; `src/` treats warnings as errors).
`[Suggest]` wires session state into parameters and record properties, with menus that accept typed values and `(none)`, a note for unknown sources, and
flow activation only on success. The `require-annotation` template selects params/fields with `nameMatches`/`type`/`{name}`; REPL applies
`spec/repl.rules.json` (SELF001/SELF002) in its own build, and removing a `[Suggest]` was shown to fail that build.

Honest limits of the rule: it is a naming convention, so it misses inputs with other names and cannot tell inputs from outputs (hence the `[Tag("input")]`
scoping for records; the first run flagged `DiffEntry.Path`, an output). Relative paths typed in a session resolve against the process directory, not
the session's `cd`. `suggest:` annotations change specs: `spec/repl.json` was regenerated, and existing specs of annotated code will diff.


# Phase 5: encodings, command-line spec, and a spec-first tool

Requests: (1) strings that represent paths should be annotated as such, with a rule; (2) a specification for encodings, escaping and other ways
of packing structured data into a sequence of input values; (3) REPL's command line (Mono.Options) should be output as `commands.json`, from which
a tool under `tools/` renders `commands.md` as a man page in markdown; the tool uses Mono.Options too and is built by first writing a spec REPL
uses to generate its implementation.

## Design

- **`[Encoding("spec")]`** on a string parameter or record property says how that string encodes data, as the annotation `encoding:Name=spec`.
  Spec language (documented in `docs/encodings.md`): `text`, `code`, `int`, `bool`, `json`, `enum(Name)`, `path(kind[,glob])` with kind `file|dir|assembly`,
  `list(item[,sep=c][,esc=c])`, `map(key,value[,sep=c][,pair=c][,esc=c])`. Escaping: the escape character (default `\`) protects the separator, pair
  character and itself inside an element; a dangling escape is an error. `Encodings` parses specs, decodes strings to values, encodes values back with the
  right escaping, and validates, with round-trip property tests. Suggestions derive from it (`path(assembly)` is `assemblies`, `path(file,*.json)` is
  `files:*.json`); `[Suggest]` stays for custom sources. Forms enter a list-encoded string element by element and encode it, so a path containing the
  separator survives. REPL's own `references`, `Rules`, `Disable` and `--emit` use the codec instead of `Split(';')`.
- **Rules.** `SELF001/002` now require `encoding:{name}=*` of path-like strings. New built-in codes: `REPL0304` an encoding that does not parse,
  `REPL0305` an encoding on a non-string input; the grammar validator checks the same.
- **Command-line spec, by reflection.** `commands.json` is generated from how Mono.Options is *used*, not from a second hand-kept table. A shared,
  dependency-free `OptionSetDescriber` (next to the vendored Mono.Options) reflects over the live `OptionSet` (names, short/long switches, value kind,
  description from each `Option`) and over the program's code: the IL of each option's handler shows which static field it writes (and `List.Add` marks it
  repeatable); the IL of each mode method (`[CliMode("name", "summary")]`, followed through the methods it calls) shows which of those fields it reads, which
  is exactly which options that mode accepts. A field's `[Encoding]` attribute gives the value's type (a path to a file, a directory...), tying this to the
  encoding spec. Only prose (mode summaries, synopses, examples, exit codes) is declared. `REPL commands` prints the JSON; `docs/commands.json` is checked in
  and a test fails on drift, and another fails if any option reaches no mode.
- **`tools/CommandsMD`.** Tools live under `tools/`, each in a folder and assembly named for exactly what it does, and every tool is built from the single `tools/tools.sln` (the tests build it through that solution; the main `REPL.slnx` does not contain tools). Spec first: `tools/CommandsMD/spec/model.json` is a grammar of the tool (`CommandCatalog`, `ModeDoc`, `OptionDoc`, `Catalog.Load`,
  `CommandCatalog.RenderMarkdown`). `REPL generate --emit types,partial` produces the types with *partial verb declarations*, so an unimplemented verb is a
  C# compile error (incomplete implementation caught by the compiler as well as by REPL0100); hand-written code implements them; `Program` uses Mono.Options
  and calls the verbs. Gates: generated files equal a fresh generation from the spec; `REPL diff` of the built tool against its spec is empty; `REPL validate` with
  the project rules passes; `commands.md` produced by the tool equals the checked-in `docs/commands.md`; the tool describes its own command line the same way.

## Steps and gates

| Step | Deliverable | Gate |
|------|-------------|------|
| 18 | Encoding spec, codec, `[Encoding]`, grammar/rule checks, derived suggestions, list forms, REPL's own inputs annotated | spec grammar tests; round trips with separators/escapes; forms; SELF001/002 on `encoding:`; REPL0304/0305; REPL self-validation |
| 19 | `OptionSetDescriber`, declared CLI metadata, `REPL commands`, `docs/commands.json` | JSON golden/drift test; every registered option is described and mapped to a mode |
| 20 | `tools/CommandsMD` built spec-first; partial generation | the five gates above |
| 21 | Docs: `docs/encodings.md`, `docs/commands.md` (generated), README/CLAUDE updates | docs generated by the tool, not hand-written |

## Status (phase 5)

Done (steps 18-21). `[Encoding]` with a documented language, canonical spelling and an escaping codec (seeded 500-case round-trip test, Windows paths, a rule
that every REPL string input declares one, REPL0304/0305); `commands.json` generated by reflection and IL inference (Debug and Release identical; every
value-taking option has an encoding; only `--version`/`--help` are global; repeatability per mode); `tools/CommandsMD` built spec first in the order
spec, generated partial types, implementation (separate commits), from the single `tools/tools.sln`, with its own command line described by the same reflection
and equal to the spec written before it. Found on the way: an escape default that would corrupt Windows paths (paths now default to no escape); the IL walk
counting option handlers as mode code (`commands` falsely accepted every option); a markdown escaper that leaked an unmatched backtick into a table cell.

Renamed `tools/CommandsJsonToMarkdown` to `tools/CommandsMD`, and every tool folder now carries a generated `commands.md` at its root (gate: it must equal the rendering of the
tool's own `describe`).

Limits: the IL inference needs options registered as lambdas that store to static fields (that is how Program and the tool are written); a mode that
delegates through a virtual/interface call or reflection is not followed. A list of exactly one empty element cannot be encoded. `path` kinds are not
checked against the file system (existence is the verb's business). `commands` is another mode outside the Workbench verbs. `[Suggest]` was replaced by
`[Encoding]` on REPL's own inputs, so specs of REPL changed (`spec/repl.json` regenerated); `[Suggest]` still exists for custom sources.

Open questions: "encodings" here means structure inside a string; if character or byte encodings (UTF-8, base64) were also meant, that is a separate
spec. "A sequence of input types" is covered by `list`/`map` inside one string and by repeatable options; a verb taking a typed list parameter is the
collection form that already existed.

# Phase 6: CommandsMD takes an assembly

Feedback: (1) `commands.md` belongs at the repository root (not `docs/`), and REPL's `commands.json` need not be persisted; (2) CommandsMD's page implies it
only takes JSON, but it should generate `commands.json` itself by reflection; (3) given an input assembly it should produce the JSON and/or the markdown.

## Design (spec first, then regenerate, then implement)

- **Inputs:** `--assembly DLL` (reflect over how that program uses Mono.Options) or `--input FILE` (an existing commands.json); exactly one.
  **Outputs:** `--json FILE` and/or `--markdown FILE`; with neither, the markdown goes to standard output. Mode names: `generate` (default), `describe` (its own JSON).
- **Reflecting a foreign assembly.** A describable program links the shared `OptionSetDescriber` source (REPL and CommandsMD do) and has, by convention, a static
  `BuildOptionSet()` and `Meta()` beside its `[CliMode]` methods. CommandsMD loads the target into a collectible load context (from bytes, like REPL's sessions),
  calls the *target's own* describer through reflection, and reads the JSON back: no type identity is needed between two copies of Mono.Options.
- **New verbs in the model:** `Catalog.Reflect(assembly)` next to `Catalog.Load(path)`, and `CommandCatalog.ToJson()` next to `RenderMarkdown()`; the flow is renamed
  `generate`. `ToJson` must reproduce the describer's text exactly (gate: reflected JSON re-serialised equals the target's own output).
- **Layout:** `commands.md` at the repository root is generated from `REPL.dll` directly; there is no persisted REPL `commands.json` (the tool's hand-written
  `spec/commands.json` stays: it is a spec). Each tool's `commands.md` is generated from the tool's own assembly. Drift gates compare against fresh generation.
- **Also from review:** Release-building fixtures share one xunit collection; the vacuous Debug-vs-Release test is replaced by compiling a toy program at both
  optimisation levels; Esc cancels a line prompt and the retry message says how; every tool's value-taking options must declare an encoding.

## Status (phase 6)

Done. `commands.md` is at the repository root, generated from `REPL.dll` by `tools/CommandsMD`; REPL's `commands.json` is not persisted (the tool's hand-written
`spec/commands.json` remains, as a spec). CommandsMD takes `--assembly` (reflecting over the program's Mono.Options usage through the target's own describer) or
`--input`, and writes `--json` and/or `--markdown` (neither: markdown to standard output); reflecting then re-serialising reproduces the describer's text exactly, and
the tool reflecting itself equals the spec written before it. Spec-first order held again (spec, regenerated partial declarations, implementation: separate commits).
Also from review: the path rule is structural (`SELF003/004`: a path-named input must be encoded as a path, proven by flipping `Reflect.assembly` to `text`);
Release-building fixtures share one xunit collection; the vacuous Debug-vs-Release test is a deterministic compile at both optimisation levels; Esc cancels a form
field; every tool's value-taking options must declare an encoding.

Limits and open questions: "wrapped in a tool" was read as CommandsMD reflecting over any program that links the shared describer (static `BuildOptionSet()`, `Meta()`
and `[CliMode]` methods); a program built another way is not describable. Spec-first covers the tool's types and verbs (generated by REPL) and its command line (checked
against the spec); `Program.cs` itself is hand-written. Modes appear in source order in the man page, not default-first. Blank required paths are rejected at the
prompt (earlier than the verb's own message).


# Phase 7: wider encodings, async, and how REPL is distributed

Feedback: (1) rethink distribution: a NuGet package (not nuget.org) versus forking REPL as a template, and how forks would pick up later REPL changes;
(2) programs not built on REPL's command-line interface need not be describable (accepted: a documented limit); (3) encodings should also cover base64, UTF-8 and
similar; (4) REPL should support async patterns.

## Design

- **Encodings gain a byte/charset layer.** Transport encodings that turn bytes into text wrap a payload spec: `base64`, `base64url`, `hex`, `percent`,
  written `base64(inner[,charset=utf8])`; `inner` is any spec describing the decoded text (`bytes`, the default, means opaque bytes). Charsets: `utf8` (default),
  `utf16`, `utf16be`, `ascii`, `latin1`; decoding is strict (invalid bytes are errors, not replacement characters). Examples: `base64`, `base64url`,
  `hex`, `base64(json)`, `percent(text)`, `base64(list(code),charset=utf16)`, and `list(base64)`. Same canonical spelling, validation, encode/decode and
  round-trip rules as before; documented in `docs/encodings.md`.
- **Async verbs are first-class.** A verb may return `Task`, `Task<T>`, `ValueTask`, `ValueTask<T>` or `IAsyncEnumerable<T>`; the session awaits (streaming
  async sequences item by item) instead of blocking on `GetResult()`. `CancellationToken` and `IProgress<T>` parameters are supplied by the session, never
  prompted: Ctrl-C while such a verb runs requests cancellation (a second Ctrl-C ends the process; verbs without a token keep today's behaviour, Ctrl-C ends
  them), and progress lines print as they arrive. The graph already sees through `Task<T>` for flows; rules and the generator are checked against async shapes.
- **Distribution (a decision record, not yet a refactor).** `docs/distribution.md` compares: a package on a private feed, a `dotnet tool` + a `dotnet new` template,
  and fork-and-copy, and recommends a hybrid that keeps the engine out of consumers' repos so upgrades are a version bump.

## Steps and gates

| Step | Deliverable | Gate |
|------|-------------|------|
| 22 | Transport/charset encodings in the language, codec and docs | parse/canonical tests; strict decode errors; seeded round trips over random bytes and text for every transport; nesting with list/map |
| 23 | Async awaiting, token/progress injection, cooperative Ctrl-C, async shapes through graph, grammar, generator and dispatcher | scripted sessions for every return shape; cancellation on a pty; generated dispatcher on async verbs |
| 24 | `docs/distribution.md` with a recommendation | reviewed by the user (it is their decision) |

## Status (phase 7)

Steps 22 and 23 done. Encodings: `base64`, `base64url`, `hex`, `percent` transports with `utf8`/`utf16`/`utf16be`/`ascii`/`latin1` payloads, strict decoding, the RFC 4648 vectors and
seeded round trips for every transport and charset. Async: every return shape awaited (streams item by item), `CancellationToken` and `IProgress<T>` supplied not prompted, cooperative Ctrl-C
proved on a pseudo-terminal (the session survives, a verb without a token still ends the process), async shapes through graph, generator and both dispatchers, and a `require-param`
rule template (REPL0600, built in). Found on the way: `base64` did not parse because the spec grammar's kind pattern excluded digits; `DecodeList` returned nothing for transport items
(it now returns the elements without decoding payloads). Limits: no background execution or `await` across verbs; REPL's own terminal loop is synchronous. Step 24 (distribution) is a decision
record awaiting the user.

## Phase 8: distribution decision taken (private feed + template pack)

Decision (owner): REPL is consumed as the `REPL.SDK` package from a **private feed** (a folder feed by default; never nuget.org), and new projects start from a **`REPL.Templates`** template pack. Forks stay
an experiment path. Also: MIT licence, an up-to-date root README, and an agent-readable guide.

| Step | Deliverable | Gate |
|------|-------------|------|
| 25 | `LICENSE.txt` (MIT) and package metadata (licence, readme, `AGENTS.md` inside the package) | `dotnet pack` output lists LICENSE and the guide |
| 26 | `scripts/publish-feed.sh`: pack `REPL.SDK` and `REPL.Templates` into a feed folder (`REPL_FEED`, default `~/.repl/feed`) | script run in a clean temp feed; packages present |
| 27 | `templates/` pack: `dotnet new repl-app` scaffolds a project that references the package, with `nuget.config` for the feed, a sample node, `AGENTS.md` | test: install the template from the feed, scaffold, build green, `REPL validate` runs |
| 28 | Root `README.md` rewritten to match the implementation and say how to consume REPL; root `AGENTS.md` (what the package is, where, how to get and configure it); `docs/distribution.md` records the decision | link and command check against `--help`; docs index updated |

Status (phase 8): steps 25-28 done. `LICENSE.txt` (MIT); package metadata and `AGENTS.md`/`README.md`/`LICENSE.txt` inside `REPL.SDK`; `scripts/publish-feed.sh`; `REPL.Templates` (`dotnet new repl-app --feed <absolute path>`) with a test that installs it
into a throwaway template hive, scaffolds, and builds against only the feed; root README rewritten against the current implementation. Found on the way: NuGet does not expand `~` in `nuget.config`, so the template's
`--feed` is required and absolute. Open: the feed's location beyond a local folder, and a `dotnet tool` entry point.

## Phase 9: versioned release 1.0 from git tags

Decisions (owner): the version comes from git tags named `vMAJOR.MINOR` (first tag `v1.0`); the build's version is `MAJOR.MINOR.N` where **N is the number of commits since the tag** (read as the
third component, so a build exactly at `v1.0` is `1.0.0`). The version and the commit SHA are compiled into every binary in the repo (REPL, `REPL.Attributes`, the tools) and equal the package version.
The feed is a `Feeds/` folder at the repository root. `CommandsMD` and the bundled Mono.Options (with the describer) are part of the SDK, so they ship in `REPL.SDK`.

| Step | Deliverable | Gate |
|------|-------------|------|
| 29 | `Directory.Build.props/.targets`: version from `git describe`, SHA as `AssemblyInformationalVersion` metadata; fallback `0.0.0` when git or a tag is absent; `--version` prints version and SHA; man pages stay version-free so they do not drift per commit | test: version of REPL.dll, REPL.Attributes.dll, a tool and the nupkg all equal `git describe`'s; SHA matches HEAD |
| 30 | `REPL.SDK` also carries `tools/commandsmd/` (CommandsMD) and the Mono.Options sources (`src/MonoOptions/`) with an opt-in `ReplMonoOptions` switch; template references the same version | test: nupkg lists them; a consumer compiles Mono.Options from the package |
| 31 | `scripts/publish-feed.sh` defaults to `Feeds/`; tag `v1.0`; build and publish 1.0.0 into `Feeds/`; README, AGENTS.md, distribution doc updated | clean consumer restores `REPL.SDK` 1.0.0 from `Feeds/`; full suite green |

Status (phase 9): steps 29-31 done. `Directory.Build.targets` derives `MAJOR.MINOR.N` from `git describe` over `vMAJOR.MINOR` tags and stamps the SHA as the informational-version metadata of every binary and package; man pages carry no version so they do not drift per commit.
`REPL.SDK` is now built by a packaging project (`src/REPL.SDK`) and also carries CommandsMD and the Mono.Options sources (`-p:ReplMonoOptions=true`); `REPL.Tool` and `CommandsMD` are dotnet tools (`repl`, `commandsmd`). The spike
(CommandsMD built outside the repository against only a packed feed) failed before the bundling (relative links, project reference) and passes after; it is a permanent test. `Feeds/` is the repository's feed.
