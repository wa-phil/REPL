# REPL SDK

A C# (.NET 10) library and toolset for building REPLs (Read, Evaluate, Print, Loop) from a **typed grammar**. You describe your commands with attributes; REPL derives a
type graph from your compiled assembly, enforces rules on it **as build errors**, and drives menus, forms, flows, state, history and tab completion from it.

* Typed Grammar, Type Graph, Commands, Flows, State, Menus, Forms, History, Tab Completion (described below)
* Async verbs (`Task`, `ValueTask`, `IAsyncEnumerable`) with cooperative cancellation: [docs/async.md](docs/async.md)
* An encoding language that says what every string input contains (paths, lists, base64, UTF-8...): [docs/encodings.md](docs/encodings.md)
* Extensible validation rules: [docs/rules.md](docs/rules.md)

REPL validates itself: every build of the tool runs `REPL validate` on the `REPL.dll` it just produced and fails if its own self-description breaks a rule.

Licence: MIT ([LICENSE.txt](LICENSE.txt)). Agents: start with [AGENTS.md](AGENTS.md).

## Using REPL in another project

REPL is released as NuGet packages from a **private feed**: the [`Feeds/`](Feeds/) folder at the root of this repository (a folder of `.nupkg` files; nothing goes to nuget.org).

| Package | What it is |
|---------|------------|
| **`REPL.SDK`** | What a project references: the attributes to compile against, the build step that runs `REPL validate`, the REPL tool and **CommandsMD** (under `tools/`), and the **bundled Mono.Options** with its command-line describer (under `src/MonoOptions/`; opt in with `-p:ReplMonoOptions=true`). |
| **`REPL.Tool`** | The REPL tool as a `dotnet tool` (command `repl`). |
| **`CommandsMD`** | CommandsMD as a `dotnet tool` (command `commandsmd`). |
| **`REPL.Templates`** | `dotnet new repl-app`. |

**Versions** come from git tags named `vMAJOR.MINOR`: a build is `MAJOR.MINOR.N`, where `N` is the number of commits since the tag (`v1.0` itself is `1.0.0`). The version and the commit SHA are compiled into
every binary (`REPL --version` prints `1.0.0+<sha>`) and are the package version, so a binary, its package and its commit always agree. To cut a release: `git tag v1.1 && scripts/publish-feed.sh`.
Without git or a tag a build is `0.0.0+unknown`.

**1. Publish the packages to a feed** (once, and again after each REPL change you want to ship). From a checkout of this repository:

```sh
scripts/publish-feed.sh                 # feed = $REPL_FEED, else Feeds/ at the repository root
scripts/publish-feed.sh /path/to/feed   # or name it
```

Upgrading a consumer is then a version bump of the `PackageReference`; nothing from REPL is copied into the consumer's repository.
A shared feed can be a network share or a git host's package registry instead of a local folder; consumers only need its address in `nuget.config`.

**2a. Start a new project from the template**

```sh
dotnet new install Feeds/REPL.Templates.1.0.0.nupkg
dotnet new repl-app -n MyApp --feed "$PWD/Feeds"           # an absolute path: NuGet does not expand ~
cd MyApp && dotnet build                                   # ... REPL validate: 1 nodes, 9 rules, no violations.
```

**2b. Or add it to an existing project**: a `nuget.config` that lists the feed (with `packageSourceMapping` so only `REPL.*` comes from it) and one line in the project file:

```xml
<PackageReference Include="REPL.SDK" Version="1.0.0" />
```

**3. Describe your commands** with attributes from `REPL.Attributes` (they ship in the package):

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

Every `dotnet build` now validates the output; a violation fails the build with an `error REPLnnnn` line. Rules, codes and the MSBuild switches
(`ReplValidate`, `ReplGrammar`, `ReplRules`, `ReplDisable`) are in [AGENTS.md](AGENTS.md) and [docs/rules.md](docs/rules.md). To run the session:
`repl interactive --assembly bin/Debug/net10.0/MyApp.dll` after installing the tool:

```sh
dotnet tool install --global REPL.Tool --add-source /path/to/Feeds      # or: dotnet tool install REPL.Tool --tool-path ./.tools --add-source ...
dotnet tool install --global CommandsMD --add-source /path/to/Feeds     # man pages: commandsmd --assembly bin/Debug/net10.0/MyApp.dll --markdown commands.md
```

A program that builds its command line with Mono.Options can use the bundled copy (`-p:ReplMonoOptions=true`) and then be described by CommandsMD. The package alone is enough to build CommandsMD
outside this repository (a test does exactly that).

Forking this repository instead is supported for experiments, not for projects you want to keep upgrading; see [docs/distribution.md](docs/distribution.md).

# The REPL tool

`REPL` is a single multi-mode executable (bare `REPL` starts an interactive session). The full reference, every switch and exit code, is [commands.md](commands.md) (generated from `REPL.dll`).

| Mode | What it does |
|------|--------------|
| `interactive` (default) | A session with menus, forms, history and tab completion over loaded assemblies. `load` browses the file system from the working directory to add assemblies (or `--assembly a.dll`; works on piped input too). `REPL interactive --assembly REPL.dll` drives REPL with REPL. |
| `validate` | Reads a compiled assembly, builds the type graph and enforces the rules; any violation exits non-zero (a build error). `--rules` adds JSON templates or a plugin assembly, `--disable CODE` switches a rule off, `--list-rules` prints the catalog. |
| `grammar` | Typed grammar (JSON) to type graph (`--grammar g.json --out graph.json`), or extracts the grammar from a compiled implementation (`--assembly a.dll --out spec.json`). |
| `diff` | Compares a grammar (the specification) with an assembly (the implementation) in both directions; exits non-zero on drift (`--ignore-nullability` for older specs). |
| `generate` | Generates compilable C# from a grammar: types, a catalog for tab completion and forms, a compiled dispatcher, and partial verb declarations (`--emit types,catalog,dispatcher,partial`). |
| `inspect` | Non-interactive introspection of the graph and flows, and flow CRUD in a grammar file (`inspect flows`, `inspect flow show\|add\|update\|remove NAME --from X --to Y`). |
| `commands` | Prints REPL's own command line as JSON, generated by reflection over how Mono.Options is used. |

Tools built on REPL live in [tools/](tools/README.md) (currently `CommandsMD`, which renders a program's command line as a man page); they are built spec-first from `tools/tools.sln`.

# Typed Grammar #
The grammar defines the set of nouns and verbs that are used to construct other primitives.  Nouns form the basis of object 
types, and the verbs are the methods on the types.  Verbs can have aliases (e.g. those words with semantically equivalent 
meaning). This definition forms the basis for types/classes. Records define immutable tuples that may be entered by the user, 
by either by a form or, passed as input (or returned as output) as a result of subsequent command.  Additionally, sum types,
a.k.a. enums may be defined.

# Type Graph #
The grammar's definition enables the construction, through reflection, at build time, of a "type graph".  The Type Graph is
defined such that a node is some user-defined type.  An incoming edge is defined as the tuple of method and input parameter 
(from the input parameter's type's node), and an outgoing edge is defined as the tuple of either: method's return type to
the return type's node, OR as the tuple of a method's out parameter's type to that type's node.

The type graph enables an algorithmic set of enforcable properties and generated code to exist for the following features:
* Commands
* Flows
* State
* Forms
* Tab completion

# Commands #
All user-exposed commands are defined as C# attributes (`[Node]` on the type, `[Command]` or `[Verb]` on the method) on methods on a type.  All input parameter types, and all ouptut 
parameter, or return value types must either be built-in/library provided types or another type covered by the typegraph.

# Flows #
A flow is the minimal path/walk from some node and method in the type graph to some other, specified node, in the graph.
A flow is denoted in the assembly via two attributes (`[FlowStart("name")]` and `[FlowTail("name")]`): one on the type/method denoting the start of a flow, and the other,
an attribute on a type or method denoting the tail of a flow.  Note that a flow tail attribute on a method denotes that method
being invoked at the end of the flow. The REPL tool enables introspection and CRUD semantics of flows on the tyepgraph. 
Flows can be declared/specified by the user (e.g. from A.B to C) via the REPL tool.  All interstitial types in the typegraph
in between the head and tail of a flow must be implemented and reachable, else an "incomplete implementation" typegraph 
error is raised from the REPL tool at build time.  An "incomplete implementation" typegraph error names the types and methods
whose implementation is missing in a topologically sorted list (from head-to-tail order) for each flow for which the violation
of the rule holds.

# State #
State is the set of nodes in the graph that represent either process-wide singletons, or flow-specific context.  Such nodes in
the typegraph must have these specific attributes (`[StateSingleton]`, `[StateFlowContext("flow", ...)]`) applied to their respective types in the type graph.  A node can be a
state-ful node of either singleton or flow-specific context, but it cannot be both.  It can be a flow-specific context of 
more than one flow, but it must name each flow for which it is a state-ful member, else there is a "incorrect state
specification" typegraph error.  Non-singleton state nodes must be immutable records. Methods that would produce a mutation 
must produce a new instance be created.

# Menus #
A menu is available when there is either a well defined sum type, enum, or list of values that a user can select from while 
using the REPL tool. A menu provides the ability for the user to type some sequence of characters which reduces the set of 
choices, pressing backspace to remove a character from said sequence.  The user may also chose to use the cursor keys (up/down)
to move the selection (denoted by invering forground/background color of the text) up/down respectively.  The menu will accept
the enter key as indicating the user's choice, and the ESC key as cancelling their choice. There is an optional on the menu as
driven by the consumer of the menu to enable an action on a selected item (without accepting the choice) via the space bar. If
a menu takes up more vertical space than the console provides, there will be visual indicators of how many items above/below 
are still available to chose from.  If the user typed some sequence of characters to reduce the displayed set, then that will
also be indicated as # available (# filtered) as well.  If a given row of the menu would exceed the width of the terminal then
its value will be truncated, denoted as such via elipses (...) at the end of the text.  

# Forms #
A form is available when there is a record/input type that can be expressed as input (typically as part of a flow).  A form
names the fields and provides typed/contextual input constraints that are field appropriate. So for instance booleans have only
"True"|"False", numeric types only accept appropriate numeric representations, strings are open ended text. Enums are a choice
of each member, with bitmasks including a multi-select. Fields on a type define whatever appropriate syntactic input 
restrictions via regular expression encoded via an attribute (`[RegexConstraint]`), and semantic validation is defined also via an attribute (`[SemanticValidation]`) which 
names the semantic validation method.

# History #
History of previously typed commands / text is available at all times via the up/down arrow, when/where/as appropriate.

# Tab Completion #
Known/defined nouns/verbs/types/commands, etc. will be reachable via tab completion to reduce the amount of typing that a
human has to perform to achieve various ends.

# Project Layout #
| Path | Summary |
|------|---------|
| [README.md](README.md) | This document. |
| [AGENTS.md](AGENTS.md) | For agents consuming the package: what it is, where it is, how to get, wire and use it. Also shipped inside the package. |
| [CLAUDE.md](CLAUDE.md) | Guidance for Claude Code when working on this repository. |
| [LICENSE.txt](LICENSE.txt) | MIT licence. |
| [commands.md](commands.md) | REPL's command line as a man page; generated, and a test fails when it drifts. |
| [REPL.slnx](REPL.slnx) | The main solution: `src/` and `test/`. Tools build from `tools/tools.sln`. |
| [src/](src/) | The `REPL` tool and core library (`REPL.csproj`, packed as the `REPL.Tool` dotnet tool), the attribute assembly (`REPL.Attributes/`), `build/REPL.SDK.targets` (the build integration) and `REPL.SDK/`, the packaging project for `REPL.SDK`. |
| [Feeds/](Feeds/) | The private package feed: released `.nupkg` files. |
| [Directory.Build.props](Directory.Build.props) / [.targets](Directory.Build.targets) | The version (from git tags) and commit SHA stamped into every binary and package. |
| [templates/](templates/) | The `REPL.Templates` pack (`dotnet new repl-app`). |
| [scripts/](scripts/) | `publish-feed.sh`: packs `REPL.SDK`, `REPL.Tool`, `CommandsMD` and `REPL.Templates` into a feed folder (default `Feeds/`). |
| [tools/](tools/README.md) | Tools built with REPL, each in a named folder, all from `tools/tools.sln`. |
| [MonoOptions/](MonoOptions/) | Vendored Mono.Options and the describer that reads a command line by reflection (shared source of REPL and the tools). |
| [spec/](spec/) | `repl.json`: the checked-in grammar of REPL itself; a test fails when it drifts from the code. |
| [samples/](samples/) | Sample consumers, a rule plugin, and a grammar corpus used by tests. |
| [test/](test/) | All tests (`dotnet test REPL.slnx`). |
| [docs/](docs/README.md) | Design, roadmap and reference documents (rules, encodings, async, distribution, conventions). |

## Build and test

```sh
dotnet build REPL.slnx && dotnet test REPL.slnx   # the version comes from `git describe`; tag v1.0 first for a real one
dotnet build tools/tools.sln -c Release
```
