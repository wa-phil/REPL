# test

All tests for the REPL SDK. One xUnit project.

| File | Summary |
|------|---------|
| `REPL.Tests.csproj` | The single xUnit test project (net10.0), referencing `src/REPL.csproj`. |
| `SmokeTests.cs` | Boots the freshly built `REPL.dll` as a subprocess and asserts `--version` prints a version string. |
| `TypeGraphSerializerTests.cs` | The M1 contract: a hand-built graph round-trips through the canonical serializer equal, graph output is deterministic across source ordering, and the grammar file parses and round-trips. |
