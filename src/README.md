# src

All implementation code for the REPL SDK.

| File / Directory | Summary |
|------------------|---------|
| `REPL.csproj` | The single .NET 10 project (an Exe). Ships the `REPL` multi-mode executable, the `Mono.Options` line-parser (vendored, linked from repo root), and the `REPL.Core` library. |
| [Program.cs](Program.cs) | The `REPL` entrypoint. Delegates command-line parsing to the vendored `Mono.Options` and dispatches to the `grammar`, `generate`, `validate`, `interactive`, and `inspect` modes (each a stub for now). |
| [REPL.Core/](REPL.Core/) | The `REPL.Core` library: the canonical type graph model (node/edge/graph + builder + deterministic JSON serializer), the grammar JSON schema (POCOs), and the `Mono.Options` namespace. |

## Sub-directories
| Directory | Summary |
|-----------|---------|
| [`REPL.Core/`](REPL.Core/) | Canonical graph model, grammar schema (POCOs), and Mono.Options. |
