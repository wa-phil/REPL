# test

All tests for the REPL SDK. One xUnit project.

| File | Summary |
|------|---------|
| `REPL.Tests.csproj` | The single xUnit test project (net10.0), referencing `src/REPL.csproj`. |
| `SmokeTests.cs` | Boots the freshly built `REPL.dll` as a subprocess and asserts `--version` prints a version string. |
| `ConventionTests.cs` | Enforces docs/conventions.md on `src/`: no loops, 2000-line cap, 10% comment budget. |
| `ValidatorTests.cs` | Golden-text pass/fail fixtures for every validator. |
| `CodeGeneratorTests.cs` | The oracle: grammar → generate → Roslyn compile → reflect → equal, over `samples/`. |
| `ConsumerBuildTests.cs` | Packs `REPL.SDK` and builds `samples/Consumer` from a local feed; a violation must fail the build. |
| `MenuTests.cs`, `LineEditorTests.cs`, `FormTests.cs`, `SessionTests.cs` | The terminal UI on a scripted terminal: menus, editing, history, completion, forms, full sessions. |
| `RuleSetTests.cs`, `RuleExtensionTests.cs` | The rule registry and its hygiene; JSON templates; plugins and `--rules/--disable/--list-rules` through the CLI; `[Tag]`. |
| `WorkspaceTests.cs` | Multi-assembly sessions, collectible load contexts (same names, reload, rebuild-while-loaded), the file-system menu and its fixtures. |
| `SelfHostingTests.cs` | REPL validating, diffing and driving itself; the checked-in `spec/repl.json`; a mutated spec failing REPL0100. |
| `InteractiveCliTests.cs` | `REPL interactive` as a process: piped stdin, history persistence, and a real pseudo-terminal (python `pty`; reported skipped when unavailable). |
| `DispatcherTests.cs` | Generated and reflection dispatchers on real code, plus `StateStore`. |
| `FlowEditorTests.cs` | Flow CRUD: byte-exact add/remove across file layouts, errors, CLI. |
| `NullableTests.cs`, `NullabilityProbeTests.cs` | Nullable-reference annotations, signature identity, runtime-vs-MetadataLoadContext parity. |
| `CliTests.cs`, `SpecDiffTests.cs`, `Reflection*Tests.cs`, `Grammar*Tests.cs`, `TypeNamesTests.cs` | CLI exit codes, spec diff, reflection, grammar validation and builders. |
| `TypeGraphSerializerTests.cs` | The M1 contract: a hand-built graph round-trips through the canonical serializer equal, graph output is deterministic across source ordering, and the grammar file parses and round-trips. |
