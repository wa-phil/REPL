# src

All implementation code for the REPL SDK.

| File / Directory | Summary |
|------------------|---------|
| `REPL.csproj` | The .NET 10 exe project; packs as `REPL.SDK` (tool under `tools/`, attributes under `lib/`, `build/REPL.SDK.targets`). Links the vendored `Mono.Options` from the repo-root `MonoOptions/`. |
| [REPL.Attributes/](REPL.Attributes/) | The attribute assembly consumers compile against (`[Node]`, `[Verb]`, `[Command]`, `[FlowStart]`, ...). |
| `build/REPL.SDK.targets` | The post-compilation hook that runs `REPL validate`. |
| [Program.cs](Program.cs) | The `REPL` entrypoint. Delegates command-line parsing to the vendored `Mono.Options` and dispatches to `grammar`, `diff`, `generate`, `validate` and `inspect` (implemented) and `interactive` (stub). |
| [REPL.Core/](REPL.Core/) | The `REPL.Core` library: the canonical type graph model (node/edge/graph + builder + deterministic JSON serializer), the grammar JSON schema (POCOs), validators, and code generation. |

## Sub-directories
| Directory | Summary |
|-----------|---------|
| [`REPL.Core/`](REPL.Core/) | Canonical graph model, grammar schema (POCOs), and Mono.Options. |
