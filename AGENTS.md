# REPL SDK: guide for agents consuming the package

Read this to learn what `REPL.SDK` is, where it lives, how to get it, and how to wire it into the project you are working in. (To work *on* REPL itself, read `CLAUDE.md`.)
This file is at the repository root, in the repository's documentation, and **inside the package** (`AGENTS.md` at the nupkg root, so it is also in the NuGet cache at
`~/.nuget/packages/repl.sdk/<version>/AGENTS.md`).

## What it is

`REPL.SDK` is a NuGet package (id `REPL.SDK`, .NET 10) that does two things for a C# project:

1. **Attributes to compile against** (`REPL.Attributes`: `[Node]`, `[Verb]`, `[Command]`, `[FlowStart]`, `[FlowTail]`, `[StateSingleton]`, `[StateFlowContext]`, `[Encoding]`, `[Suggest]`, `[RegexConstraint]`, `[SemanticValidation]`, `[Tag]`) that describe the project's commands as a typed grammar.
2. **A post-compile build step** that runs the `REPL` tool (`REPL validate`) on the project's output. A rule violation is a **build error** (`error REPLnnnn: ...`), so iterate: build, read the errors, fix, build.

The package also carries the tool itself (`tools/net10.0/REPL.dll`), which can run an interactive session over your assemblies, generate C# from a grammar, and diff a grammar against an implementation.

## Where it is, and how to get it

The package is **private**. It is published to a **folder feed**, never to nuget.org.

| Fact | Value |
|------|-------|
| Package ids | `REPL.SDK` (attributes + build step + REPL and CommandsMD + bundled Mono.Options), `REPL.Tool` (`dotnet tool`, command `repl`), `CommandsMD` (`dotnet tool`, command `commandsmd`), `REPL.Templates` (`dotnet new repl-app`) |
| Feed | the `Feeds/` folder at the root of the REPL repository (released `.nupkg` files; or whatever `REPL_FEED` / `scripts/publish-feed.sh <dir>` named) |
| Version | derived from git tags `vMAJOR.MINOR`: `MAJOR.MINOR.<commits since the tag>`; the commit SHA is in every binary (`repl --version` prints `1.0.0+<sha>`). The newest file in `Feeds/` is the latest release; first release: `1.0.0` |
| Source repository | the checkout this file came from; `scripts/publish-feed.sh [feed-dir]` packs both packages into a feed |
| Licence | MIT (`LICENSE.txt`) |

If the feed is missing or lacks the version you need, build it from a checkout of the REPL repository: `git tag vX.Y` (if releasing), then `scripts/publish-feed.sh` (prints what it published and where).

## Wire it into a project

Either scaffold: `dotnet new install <feed>/REPL.Templates.<version>.nupkg` then `dotnet new repl-app -n MyApp --feed <absolute feed path>` (the template pins the matching `REPL.SDK` version).
Or wire an existing project by hand, with two files.

`nuget.config` beside the solution (the feed must be an absolute path, no `~`):

```xml
<configuration>
  <packageSources>
    <clear />
    <add key="repl-feed" value="/absolute/path/to/feed" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="repl-feed"><package pattern="REPL.*" /></packageSource>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
  </packageSourceMapping>
</configuration>
```

In the `.csproj`: `<PackageReference Include="REPL.SDK" Version="1.0.0" />` (use the version in the feed). Then describe your types:

```csharp
using REPL.Attributes;

[Node] public sealed record Credentials([property: Encoding("text")] string User, [property: Encoding("text")] string Password);
[Node] public sealed class Session { }
[Node]
public sealed class Account
{
    [Command] public Session Login(Credentials credentials) => new();
}
```

`dotnet build` now validates. A clean run prints `REPL validate: N nodes, M rules, no violations.`

## What the rules ask of your code

| Code | Meaning | Fix |
|------|---------|-----|
| REPL0001 / 0002 | a verb or field uses a type that is not a `[Node]`, a built-in or a library type; an alias is ambiguous | mark the type `[Node]`, or use a library type |
| REPL0100-0102 | a declared flow is incomplete, its tail unreachable, or its head or tail missing | implement the listed types and verbs (they are listed head to tail) |
| REPL0200-0204 | state: singleton and flow context together; flow not named; context not an immutable record | follow the message |
| REPL0300-0305 | forms: bad regex, validator not found or wrongly shaped, bad `[Encoding]` | fix the attribute |
| REPL0306 / 0307 | a string input (or a string field of a `[Tag("input")]` record) does not say what it encodes | add `[Encoding("text")]`, `[Encoding("path(file,*.json)")]`, `[Encoding("list(code)")]`... |
| REPL0308 / 0309 | an input named like a path (path, file, assembly, grammar, spec, rules, references) is encoded as text | use `[Encoding("path(file)")]` or `path(assembly)` |
| REPL0600 | a verb returns `Task`, `ValueTask` or `IAsyncEnumerable` but takes no `CancellationToken` | add a `CancellationToken` parameter |

The encoding language is in `docs/encodings.md`; async rules in `docs/async.md`; all codes and how to write your own rules in `docs/rules.md`.

## MSBuild properties

| Property | Effect |
|----------|--------|
| `-p:ReplValidate=false` | skip the build step |
| `-p:ReplGrammar=spec/app.json` | a grammar file that is the expected specification; flows are checked against it |
| `-p:ReplRules=rules.json` | extra rules: JSON templates or a plugin assembly (`;`-separated) |
| `-p:ReplMonoOptions=true` | compile the package's bundled Mono.Options and command-line describer (`src/MonoOptions/` in the package) into your project; then CommandsMD can describe it |
| `-p:ReplDisable=REPL0306` | switch a code off (an unknown code is an error; disabled codes are printed every run) |

## Using the tool directly

Install it as a dotnet tool (`dotnet tool install --global REPL.Tool --add-source <feed>`, then `repl ...`) or run the copy in the package, `~/.nuget/packages/repl.sdk/<version>/tools/net10.0/REPL.dll`:
`dotnet REPL.dll interactive --assembly bin/Debug/net10.0/MyApp.dll` (a session with menus, forms, history and tab completion),
`... validate --assembly a.dll [--grammar g.json] [--list-rules]`, `... diff --grammar g.json --assembly a.dll`, `... grammar --assembly a.dll --out spec.json`
(extract the grammar from code), `... generate --grammar g.json --out Generated --namespace MyApp`, `... inspect ...`. Every mode and switch is in `commands.md`. CommandsMD (man pages from a Mono.Options command line) is `dotnet tool install --global CommandsMD --add-source <feed>`, or `tools/commandsmd/CommandsMD.dll` in the package.

## Limits worth knowing

- Rules inspect the assembly without running it; each assembly is validated alone.
- A program that does not use REPL's command-line description (Mono.Options with the shared describer) cannot have `commands.md`/`commands.json` generated.
- No background execution of verbs; a command runs to completion (or cancellation) before the next prompt.
