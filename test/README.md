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
| `CliTests.cs`, `SpecDiffTests.cs`, `Reflection*Tests.cs`, `Grammar*Tests.cs`, `TypeNamesTests.cs` | CLI exit codes, spec diff, reflection, grammar validation and builders. |
| `TypeGraphSerializerTests.cs` | The M1 contract: a hand-built graph round-trips through the canonical serializer equal, graph output is deterministic across source ordering, and the grammar file parses and round-trips. |
