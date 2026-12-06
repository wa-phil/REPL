# tools

Every tool lives in its own folder here, named for exactly what it does, and every tool is built from the single solution
[`tools.sln`](tools.sln): `dotnet build tools/tools.sln`. The main `REPL.slnx` does not contain tools; the test suite builds them through `tools.sln`.

| Tool | What it does |
|------|--------------|
| [`CommandsJsonToMarkdown/`](CommandsJsonToMarkdown/) | Renders the `commands.json` that `REPL commands` generates (by reflection over Mono.Options usage) as a man page in markdown: `docs/commands.md`. |

## How a tool is built here (spec first)

1. **Write the spec**: `spec/model.json` is a REPL grammar of the tool's types and verbs; `spec/commands.json` is its exact command line.
2. **Generate**: `REPL generate --grammar spec/model.json --out Generated --namespace <Tool> --emit types,partial` emits the types with *partial verb
   declarations*, so an unimplemented verb is a C# compile error (and REPL0100).
3. **Implement** the partial verbs by hand in `Implementation/`; `Program.cs` uses Mono.Options and calls the verbs.
4. **Gates** (in `test/ToolTests.cs`): generated files equal a fresh generation; `REPL diff` of the built tool against its spec is empty; `REPL validate`
   with the project rules passes; the tool's own `describe` output equals `spec/commands.json`.

Regenerating documentation:

```
dotnet run --project src/REPL.csproj -- commands --out docs/commands.json
dotnet build tools/tools.sln -c Release
dotnet tools/CommandsJsonToMarkdown/bin/Release/net10.0/CommandsJsonToMarkdown.dll --input docs/commands.json --output docs/commands.md
```
