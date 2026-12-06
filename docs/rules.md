# Writing rules

`REPL validate` runs a **rule set**: the four built-ins plus anything you add. Every rule has an id, a description, the codes it may
report, and a `Check` over a read-only view of the implementation's type graph. `REPL validate --list-rules` (or `rules` in a session)
prints the catalog.

## Three ways to add rules

1. **JSON templates, no code.** `REPL validate --assembly a.dll --rules rules.json`
   ```json
   { "rules": [
     { "id": "naming.nouns", "code": "ORG001", "kind": "name-pattern", "target": "node", "pattern": "^[A-Z]" },
     { "id": "audit",        "code": "ORG002", "kind": "require-annotation", "select": "verbs", "when": "command", "require": "tag:audited" },
     { "id": "no-object",    "code": "ORG003", "kind": "forbid-type", "types": ["object"] },
     { "id": "narrow",       "code": "ORG004", "kind": "max-parameters", "max": 4, "message": "{where} is too wide ({detail})" } ] }
   ```
   `require-param` (a verb whose return type matches `returnsMatch` must take a parameter of type `paramType`) expresses policies such as "async verbs take a `CancellationToken`" (see [async.md](async.md)).
   `name-pattern` targets: `node verb field param enum-value` (optional `nodeKind`: noun, record, enum). `require-annotation` selects `nodes`,
   `verbs`, `params` (a verb's inputs) or `fields` (record fields), optionally `when` another annotation is present (a record's tags apply to its
   fields); a trailing `*` matches a prefix (`tag:*`). For `params` and `fields`, `nameMatches` (regex) and `type` (e.g. `"string"`) narrow the
   selection, and `{name}` in `require`/`when` is the input's own name. Messages default to `{where}: {detail}`.

   Example; REPL ships its own policy rules this way (`src/REPL.Core/Validation/policy.rules.json`, embedded and built in as REPL0306–0309 and REPL0600): *every string input must declare what it encodes*
   (`"select": "params", "type": "string", "require": "encoding:{name}=*"`, see [encodings.md](encodings.md)). It is structural, so it cannot miss an input
   by name; the record version is scoped to records tagged `[Tag("input")]`, because a record field alone cannot be told from an output. (The
   first version of this rule matched names like `path`, and its first run flagged an *output* field; `nameMatches` is still available for rules that
   really are about naming.)
   Every problem in a rule file is reported at once.
2. **A plugin assembly.** Implement `IRule` (in `REPL.Core`, shipped as the tool's own `REPL.dll`) in a project that sets `ReplPlugin`:
   ```xml
   <PropertyGroup><ReplPlugin>true</ReplPlugin></PropertyGroup>
   <ItemGroup><PackageReference Include="REPL.SDK" Version="0.1.0" /></ItemGroup>
   ```
   (see `samples/RulePlugin`). Pass it with `--rules plugin.dll`, or from a consumer's build with `-p:ReplRules=path/to/plugin.dll`
   (`;`-separated). **Plugins execute code inside the validating process**, so they are only ever loaded when asked for.
3. **In-process:** `RuleSet.Default.With(new MyRule())` and `RuleEngine.Run(graph, spec, assembly, rules, disabled)`.

## Contract

- `RuleContext.Actual` is the graph reflected from the implementation; `Expected` is the grammar's graph when `--grammar` is given (else `Actual`);
  `Assembly` is **inspection-only** under `validate` (a MetadataLoadContext assembly: read types and attributes, never invoke code).
- Codes: letters and digits, starting with a letter. `REPL0000`-`REPL0999` belong to built-ins; duplicate ids or codes are rejected.
  A rule that throws is reported as `REPL0900` and the others still run; reporting an undeclared code is `REPL0901`.
- `--disable CODE` (`-p:ReplDisable=CODE`) switches a code off; an unknown code is an error, and disabled codes are printed on every run.
- Your own markers: put `[Tag("audited")]` on types or verbs; rules see the annotation `tag:audited`.
- Not supported: cross-assembly rules (each assembly is validated alone).

## Built-in codes

| Code | Rule |
|------|------|
| REPL0001 / 0002 | commands: unknown type in a signature or field; ambiguous alias |
| REPL0100 / 0101 / 0102 | flows: incomplete implementation (missing items head to tail); tail unreachable; head or tail missing |
| REPL0200-0204 | state: singleton and context together; flow not named; unknown flow; context not a record; mutable context |
| REPL0300-0305 | forms: invalid regex; regex on a non-string; validator not found; wrong validator signature; an `[Encoding]` that does not parse; an `[Encoding]` on a non-string input |
| REPL0900 / 0901 / 0902 | a rule threw; a rule reported an undeclared code; bad rule configuration |
| REPL0000 / REPL0400 / REPL0500 / REPL0999 | not rules, so they cannot be disabled: invalid grammar; the implementation cannot be represented as a graph; a flow edit failed; an unexpected tool error |

Limits: rules run over an assembly (`--assembly`), not a grammar alone; a plugin's own package dependencies are not resolved (put them beside it);
a plugin must be compiled against the REPL.SDK it runs under, and cannot be loaded from a REPL-in-REPL session (that loads a second copy of `REPL.dll`).
