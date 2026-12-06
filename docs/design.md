# REPL SDK — Implementation Design

> Implementation plan for the REPL SDK. Not the final architecture; evolve it as the
> design and implementation mature.

## 1. Purpose

A C# (.NET 10) REPL (Read, Evaluate, Print, Loop) SDK. It ships a single NuGet package
that contains the SDK core plus the `REPL` executable, and it produces a **canonical type
graph** that powers typed grammars, reflection-based validation, and an interactive terminal
experience.

The SDK's value proposition: **a tight agentic inner loop**. Rule and property violations
surface as *build errors* via a post-compilation task, so a maintainer (or an AI agent) can
iterate on their types without manually remembering invariants.

## 2. Executable and package

The NuGet package produces a **single executable**, **`REPL`**. All of the functionality that
the README's separate `REPLDef` concept described — grammar→graph→code — is contained inside
`REPL` as its `grammar` and `generate` modes. There is no separate `REPLDef` binary.

### Project layout

```
REPL/
├── REPL.slnx           # solution at the repo root (.NET 10 native solution format)
├── src/
│   ├── REPL.csproj     # packs as REPL.SDK: the REPL multi-mode exe + REPL.Core + build/REPL.SDK.targets
│   │   ├── REPL.Core/      #   graph model, grammar model, reflection, validators, code generation
│   │   └── Program.cs      #   the multi-mode tool (grammar, diff, generate, validate, inspect, interactive)
│   ├── REPL.Attributes/    # separate csproj, same package: the attribute assembly consumers compile against
│   └── build/REPL.SDK.targets  # post-compilation `REPL validate` hook (AfterTargets=CopyFilesToOutputDirectory)
└── test/
    └── REPL.Tests.csproj
```

- **`src/`** — all implementation code. The SDK lives here as one `.csproj`, organized into the
  `REPL.Core` library (namespace `REPL.Core`), the attribute library (namespace `REPL.Attribute`),
  and the `REPL` executable (`Program.cs`). The `.targets` build integration lives alongside the
  project.
- **`test/`** — all tests. One test project.
- **`REPL.slnx`** — at the repo root, references the project(s) in `src/`.

## 3. CLI surface

`REPL` is a single, multi-mode executable. Entrypoints:

| Mode | Purpose |
|------|---------|
| `REPL grammar`  | `--grammar g.json --out graph.json`: grammar → type graph. `--assembly a.dll --out spec.json`: extract the grammar from an implementation (reflection → grammar). |
| `REPL diff`     | `--grammar spec.json --assembly a.dll`: structured spec-vs-implementation diff in both directions; exits non-zero on drift. `--ignore-nullability` compares as if reference-type annotations did not exist. |
| `REPL generate` | Generate compilable C# from a grammar/type graph. |
| `REPL validate` | Read a project's compiled assembly via reflection, build the graph, and enforce rules. Exits non-zero (build error) on violation. |
| `REPL interactive` | Runtime REPL: loads the graph and drives the interactive experience. |
| `REPL inspect`  | Non-interactive introspection/CRUD of flows and the graph. |

The CLI surface is parsed with the vendored `Mono.Options` (`MonoOptions/Mono.Options.cs`), not `System.CommandLine`.

### Inputs and outputs

- **Grammar** — **JSON** (confirmed). Agentic-editable, human-inspectable, diffable across
  builds. See §6 for the schema.
- **Type graph** — JSON artifact produced by both `grammar` and `validate`; reused by
  `generate`, `interactive`, and `inspect`.
- **Generated code** — compilable C# emitted by `generate` (see §7).

## 4. Core library (`REPL.Core`)

Build this first — everything depends on a single canonical graph model.

### 4.1 Canonical type graph

A directed graph with one node per user-defined type:

- **Node** — one per user-defined type; carries the `System.Type` and its grammar annotations.
- **Incoming edge** — the tuple `(Verb, input-parameter-node)`.
- **Outgoing edge** — the tuple `(Verb, return-type-node)` OR `(Verb, out-parameter-node)`.

Serialize this graph as JSON so the grammar-built graph and the reflection-built graph are
**structurally identical**. Provide deterministic serialization and a strong equality/hash so
tests can assert the two graphs are equal. This fidelity is the linchpin of the whole SDK
(see §12 phase 0 and §14).

### 4.2 Grammar model

`Noun`, `Verb` (with semantic aliases), `Record` (immutable tuple), `SumType`/`Enum`.

### 4.3 Attribute library (consumers apply these)

Namespace `REPL.Attributes` (plural: a namespace `REPL.Attribute` would shadow `System.Attribute`), shipped in the
`REPL.Attributes` assembly and matched by full name during reflection:

- `[Node]` — type (class, record or enum) is a node. Only `[Node]` types are nodes; node names must be unique.
- `[Verb(aliases...)]` / `[Command]` — method is a verb / a user-exposed command. Public instance and static methods; static is
  recorded as the `static` annotation. Overloads are distinct verbs (name + parameter types).
- `[FlowStart("f")]` / `[FlowTail("f")]` — head and tail of a flow, on a type or a verb. On a method without `[Verb]`/`[Command]` this is an error.
- `[StateSingleton]` / `[StateFlowContext("f", ...)]` — mutually exclusive; flow context must name every flow it participates in.
- `[RegexConstraint]` (field syntax), `[SemanticValidation(typeof(T), "Method")]` (field semantics), on record properties.

Known limits: nullable reference annotations are not visible to reflection, so the grammar rejects `T?` on reference types;
types from outside the subject assembly are recorded as `externals` (library types are known by name).

## 5. `REPL grammar` and `REPL generate` (former REPLDef functionality)

### 5.1 `REPL grammar`

Input: a JSON grammar (`--grammar file.json`). Parses it and builds the canonical type graph.
Emits the serialized graph artifact (`--out graph.json`) so downstream modes consume it.

### 5.2 `REPL generate`

Input: a grammar or graph artifact. Emits **compilable C#** for the graph-driven features:

- command dispatchers,
- form-field metadata,
- flow scaffolding,
- tab-completion catalogs.

The generated code must be **compileable and attribute-annotated**, so the consumer's later
`validate` step has real types to reflect over, and so the reflection-built graph matches the
grammar-built graph (§4.1, §12).

Scaffold mode (`--scaffold <name>`) can emit a starter grammar plus minimal types.

## 6. Grammar JSON schema (to be finalized)

Grammar is JSON. A draft shape:

```json
{
  "nouns": ["User", "Session"],
  "verbs": [
    { "name": "Login", "aliases": ["SignIn"],
      "on": "User",
      "inputs": [ { "name": "creds", "type": "Credentials" } ],
      "outputs": [ { "name": "session", "type": "Session" } ] }
  ],
  "records": [ { "name": "Credentials", "fields": [ ... ] } ],
  "enums": [ { "name": "Role", "values": ["Admin", "Member"] } ]
}
```

Implemented additions: verbs take `annotations` (`command`, `static`, `flow-start:F`, `flow-tail:F`); the top-level
`annotations` map attaches node annotations by type name (`state:singleton`, `state:flow:F`, `flow-start:F`, `flow-tail:F`);
record fields take `regex`, `validator` ("Type.Method") and `mutable`. Outputs must set exactly one of `returns` / `out`.
`GrammarValidator` rejects duplicate or dangling names, enum receivers and ambiguous verbs before any graph is built.

## 7. Validation engine (`REPL validate`)

Validators run in build mode; each violation is a **build error** (exit non-zero). Run in the
order below so errors compound usefully.

1. **Commands** — every input/output/return type is a built-in/library type or a node covered
   by the type graph.
2. **Flows** — for each `[FlowStart]/[FlowTail]` pair, compute the minimal path (shortest walk)
   over outgoing edges from head+method to tail. Every **interstitial node** on the path must
   be **implemented and reachable**. On violation, collect the missing types/methods and report
   them **topologically sorted head→tail, per flow**. (This matches the README contract
   exactly.)
3. **State** — singleton vs. flow-context exclusivity; multi-flow context nodes must name every
   flow; non-singleton state nodes must be immutable records (mutation methods must return a
   new instance).
4. **Forms** — record fields expose regex constraints and callable semantic-validation methods.

Each validator returns structured violations (flow id, missing nodes/methods, topological
order) so the printer formats them identically to the README's contract.

### 7.0 Extensible rules

Validation is a `RuleSet` of `IRule`s; the four built-in validators are rules in `RuleSet.Default`. More come from JSON templates, plugin
assemblies (`--rules`, `-p:ReplRules=`) or code; codes are hygiene-checked, rules are isolated, codes can be disabled, and `[Tag]` gives rules
consumer-defined markers to key on. See [rules.md](rules.md).

### 7.1 Rule codes (implemented)

| Code | Rule |
|------|------|
| REPL0001 / REPL0002 | Commands: unknown parameter/return/field type; ambiguous alias. |
| REPL0100 / 0101 / 0102 | Flows: incomplete implementation (missing types/methods listed head→tail); tail unreachable; head or tail missing. |
| REPL0200–0204 | State: singleton+context; flow not named; unknown flow named; context not a record; mutable context field. |
| REPL0300–0303 | Forms: invalid regex; regex on a non-string; validator method not found; wrong validator signature. |

"Implemented and reachable": the expected graph (the grammar, via `validate --grammar`; else the implementation itself) defines each
flow's shortest head→tail path; every type and method on it must exist in the reflected implementation.
Violations print as `REPL : error CODE: message` so MSBuild's `Exec` turns each into a build error.

### 7.2 Type strings and nullability

Type strings are canonical (`TypeNames`): C# keywords, `T[]`, `G<A,B>` without spaces, and `?` for both `Nullable<T>` (`int?`) and
annotated reference types (`string?`, `List<string?>?`, `Dictionary<string,List<int>?>?`), the latter read from compiler metadata with
`NullabilityInfoContext`. Oblivious code and non-null code are both written without `?`. A verb's **signature ignores reference-type
nullability** (`Login(Credentials)` is `Login(Credentials?)`), so annotations never change a verb's identity; `int?` stays distinct.
Value-type nullables keep their `?` because they are different CLR types: builtin keywords (`int?`), known library value types
(`DateTime?`, `Guid?`, ...) and the graph's own enums (`Color?`), so `M(Color)` and `M(Color?)` are distinct verbs and a plain `Color`
parameter does not implement a spec'd `Color?`. Consequences: annotated code diffs against an unannotated spec (use
`diff --ignore-nullability`, which still distinguishes `Color` from `Color?`); `[Node]` structs, `Nullable<T>` of any other struct, and
`ref`/`in` parameters are rejected at build time because the grammar and the generated dispatcher cannot express them.

## 8. `REPL interactive` (runtime)

`REPL` (or `REPL interactive`) starts a session; `--assembly a.dll [--namespace ns] [--history file]` preloads assemblies, and `load` adds more at any time.
Each loaded assembly is a self-contained program: its own collectible load context (loaded from bytes, so rebuilding it cannot crash the tool;
`REPL.Attributes` is shared with the tool), model, dispatcher, state and flows. Words are routed across programs and ambiguity is asked about;
cross-assembly flows and state are not supported. `load` opens the **file system as a menu** rooted at the working directory (`../`,
sub-directories, and managed assemblies that use `[Node]`; reference assemblies, native libraries and attribute-free assemblies are left out),
`load path`, `unload name`, `assemblies`, `cd`, `pwd`, `rules` are the scriptable forms. Bare `REPL` with another mode's options (a forgotten mode word) exits 2.

The original description follows: it loads the assembly **for execution** (`RuntimeLoader`: dependencies
resolved from its `deps.json`), builds the graph from it, and runs a session. Commands are `type verb` or a bare `verb` (any case, aliases
included); arguments are collected by forms and menus, never typed inline. Built-ins: `help types flows flow state history menu quit`.

- **Terminal.** Pure state machines (`MenuModel`, `LineEditor`, `History`, `Completer`, `FormRunner`) driven by key events through
  `ITerminal`; rendering is a pure function using relative ANSI moves only. `ConsoleTerminal` uses `Console.ReadKey(intercept: true)`;
  when stdin or stdout is redirected, `PlainPrompter` gives numbered choices and plain lines. Menus: typing filters, Backspace widens,
  Up/Down wrap, Enter accepts, Esc cancels, Space toggles (flags) or raises the optional action, `↑/↓ N more` markers, `N available (M filtered)`,
  rows truncated with `...`, selection inverted.
- **Forms** from runtime types plus graph metadata: bool/enum menus (flags enums multi-select), parsed scalars (anything with `TryParse`),
  regex and semantic validators (re-prompt on failure), nested records, lists, blank means none for `string?` and `T?`.
- **Dispatch.** `IReplDispatcher` (in `REPL.Attributes`). `generate` emits a compiled `ReplDispatcher` (a switch over `Type.Signature`);
  `--emit dispatcher` emits only that, for hand-written types (all node types must live in the namespace passed as `--namespace`). Without one the session uses `ReflectionDispatcher`. A dispatcher type
  from a different copy of REPL.Attributes is an error, not a silent fallback.
- **State.** `[StateSingleton]` types are created once; flow-context records are keyed by (flow, type) and replaced by the newest value;
  other types remember their latest value. Starting a flow (`[FlowStart]` verb) or running a verb that is on exactly one flow's path
  activates that flow; `flow <name>` selects one explicitly.

### 8.0 Where parameter values come from

State is wired into inputs by declaration: `[Suggest("assemblies")]` (the loaded assemblies' paths) or `[Suggest("files:*.json")]` (matching files under
the working directory, skipping `bin`, `obj`, `node_modules` and hidden folders) on a string parameter or record property. It becomes the annotation
`suggest:Name=source` (on the verb, or on the record), survives grammars, diffs and code generation, and is checked (it must name a string input).
The session then offers the values as a menu: Enter takes the highlighted one, typing narrows it, text that matches nothing is the value, and optional
inputs get `(none)`; piped input accepts a number, a name or a typed value. An unknown source prints a note and falls back to typing.
A command's flow becomes active only if the command succeeds (a failed or cancelled one leaves the previous flow).

### 8.1 Self-hosting

REPL is a REPL project: `Workbench` (`Reflect`, `LoadGrammar`) and verbs on `TypeGraph` (`Validate`, `Diff`, `ExtractGrammar`, `Inspect`) and
`GrammaticalFile` (`ToGraph`, `Generate`) form real flows (`check`, `diff`, `extract`, `author`), with `Violation`, `DiffEntry`, `DiffChange`,
`GeneratedFile` and `CheckOptions` as records/enums. The `grammar`, `diff`, `generate`, `validate` and `inspect` report modes call these verbs (flow editing, `--list-rules` and the session itself use their
own code, and the graph model types other than `TypeGraph` are not nodes), `REPL interactive --assembly REPL.dll` exposes them as commands, every build validates the fresh REPL.dll, and `spec/repl.json` is its checked-in spec (self-diff and a mutated-spec REPL0100 test
guard it). The self-description exercises the commands rule (REPL0001), flows with a real interstitial node (`build`: LoadGrammar, GrammaticalFile,
ToGraph, TypeGraph, Validate), state (a singleton) and forms (a regex on `CheckOptions.Disable`); it has no flow-context state or semantic validators.
Values whose type defines its own `ToString()` print through it (`TypeGraph(12 nodes)`).

### 8.2 Encodings, the command-line description, and tools

`[Encoding]` (`docs/encodings.md`) annotates what a string encodes; the codec parses, validates, decodes and encodes with explicit escaping, and the
session derives suggestions and element-wise entry from it. `REPL commands` prints the command line as JSON: `OptionSetDescriber` (shared source beside the
vendored Mono.Options) reflects over the live `OptionSet`, unwraps each option's handler closure to the user's lambda, reads its IL to learn which static
field it stores to (a `List.Add` marks it repeatable), and reads the IL of each `[CliMode]` method (following calls and lambdas, but not the option handlers)
to learn which fields the mode reads, which is exactly the options it accepts. A field's `[Encoding]` gives a value's kind. Debug and Release builds give
identical output. `tools/CommandsJsonToMarkdown` renders it as a man page and was built spec first (`tools/README.md`); `generate --emit types,partial`
emits partial verb declarations so the compiler enforces completeness.

## 9. `REPL inspect`

Non-interactive introspection and flow CRUD.

- `inspect --grammar|--graph|--assembly` prints nodes, verbs and flow paths. `inspect flows` lists flows; `inspect flow show NAME` shows
  heads, tails, paths and what each path needs (with `--assembly` also what is still unimplemented).
- `inspect flow add NAME --from X --to Y`, `flow update NAME [--from ..] [--to ..]`, `flow remove NAME` edit the **grammar file** (or `--out`).
  Endpoints are `Type`, `Type.Verb` or `Type.Verb(sig)` and may repeat. Edits splice only the `flow-start:`/`flow-tail:` annotations into the
  file's own text (`JsonText`), so formatting is preserved and add-then-remove restores the file byte for byte. Adding a flow reports its
  path or warns that none exists; removing one notes any `state:flow:NAME` annotations that still name it.

## 10. Build integration (post-compilation task)

Standard .NET pattern — no custom MSBuild:

- Package ships `build/REPL.SDK.targets`, which adds a target `AfterTargets="CopyFilesToOutputDirectory"` invoking
  `dotnet REPL.dll validate --assembly $(TargetPath) --references <non-framework references>`. The assembly is loaded with
  `MetadataLoadContext` (no code runs, no locks); attributes are matched by full name.
- `REPL` exiting non-zero fails the build → rule violations surface as errors → tight agentic
  inner loop.
- Bound the reflection pass (assembly-size limit, timeout) to avoid slow/hanging builds.

## 11. Terminal UI framework (runtime)

Implemented as described in §8. The decisions that differ from the original sketch:

- **Raw mode** is `Console.ReadKey(intercept: true)` with `Console.TreatControlCAsInput` (so Ctrl-C cancels the line instead of raising SIGINT),
  not hand-written `ioctl`/`SetConsoleMode`; redirected input falls back to `PlainPrompter`. Windows behaviour is untested.
- **Rendering** uses relative ANSI moves only (never `Console.CursorLeft/Top`, which can query the terminal through stdin).
- **Testing** drives the pure state machines with a scripted terminal, plus a real pseudo-terminal test (python `pty`, Unix only) that
  sends Tab, Up, Backspace (0x7f), Ctrl-C and menu keys to the running tool.

## 12. Phased roadmap

| Phase | Deliverable | Verified by |
|-------|-------------|-------------|
| 0 | Core `TypeGraph` + grammar model + JSON schema + equality | spec- and reflection-built graphs are equal in tests |
| 1 | `REPL grammar` → graph artifact | end-to-end graph from JSON |
| 2 | `REPL generate` → compilable C# | generated code compiles and reflects back to the same graph |
| 3 | `REPL validate` engine (commands → flows → state → forms), each a build error | all four validators + topologically-sorted flow errors |
| 4 | Build integration `.targets` | `REPL validate` fails a deliberately-broken sample project |
| 5 | Terminal UI: abstraction, then commands → menus → forms → history → tab-completion → state/flows | smoke test each in a pseudo-TTY |
| 6 | `REPL inspect`, sample consumer project, full test suite, NuGet packaging | example builds and validates green |

**Priority order:** 0 → 1 → 2 → 3 → 4 first (the validation core is the value proposition).
UI (§11) is a parallel, independent track.

## 13. Testing strategy

- **Unit:** graph construction equality, every validator, flow topological sort, terminal
  logic (filter/select/truncate/complete), JSON round-trip.
- **Integration:** a sample consumer project that is correct (`validate` passes) and one that
  violates each rule (`validate` fails with the expected error); run `REPL validate`
  end-to-end.
- **Example project:** JSON grammar → `REPL grammar` → generated types → `REPL validate` →
  `REPL interactive` session.

## 14. Highest-risk areas

1. **Reflection graph fidelity** — capture verbs, params, out params, aliases, and attributes
   exactly. Mitigate: §12 Phase 0 tests spec-vs-reflection equality early.
2. **Flow reachability + topological error ordering** — the algorithm and error format are
   precisely specified; unit-test BFS/topological sort hard.
3. **Cross-platform raw terminal mode** — biggest portability risk; isolate behind the
   `Terminal` abstraction with a non-raw fallback.
4. **Build-integration reliability** — ensure errors actually fail the build across
   `dotnet build`/`dotnet test`; keep the task fast and bounded.

## 15. Open decisions

- Grammar JSON schema details (§6).
- Whether the `grammar` mode should additionally accept a C# declarative grammar (currently JSON only).
- Exact output formats for each mode (currently plain text; violations use MSBuild canonical `error CODE:` lines).
