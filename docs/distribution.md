# Distribution: package, template, or fork

*A decision record. **Decided (owner): option A, a private feed, plus E, the template pack.** Implemented: `scripts/publish-feed.sh` (feed: the repository's `Feeds/` folder), `templates/` (`dotnet new repl-app`), `AGENTS.md`
shipped in the package, MIT licence, versions from git tags (`vMAJOR.MINOR`, third part = commits since the tag, SHA compiled in), `REPL.Tool` and `CommandsMD` as dotnet tools, and CommandsMD plus the Mono.Options sources inside `REPL.SDK`.*

## What exists today

`dotnet pack src/REPL.csproj` produces **`REPL.SDK`** (about 300 KB): `build/REPL.SDK.targets` (the post-compile `REPL validate` hook), `lib/net10.0/REPL.Attributes.dll` (what a
consumer compiles against), and `tools/net10.0/` (the REPL tool). A consumer adds one `PackageReference`; the tests prove this from a local folder feed (`samples/Consumer`,
`samples/RulePlugin`). Nothing needs nuget.org. The repo also holds things that are *not* the engine: the sample consumers, `spec/` (REPL's own spec), `tools/` (CommandsMD),
the docs.

## The real question: is REPL an engine you depend on, or code you copy?

Forking mixes two kinds of code in one tree: **engine** (`src/`, the shared `MonoOptions/` describer, `tools/CommandsMD`) and **application** (your grammar, rules, verbs, tools). Every
local change to engine files becomes a merge conflict the next time you want upstream's improvements; every upstream refactor of a file you also touched is your problem. A fork is
fine for an experiment and bad for something you want to keep upgrading. The fix is to keep the two apart so an upgrade is a *version bump*, not a merge.

## Options

| Option | Upgrade path | Needs hosting | Works offline | Main weakness |
|--------|--------------|---------------|---------------|---------------|
| **A. Package on a private feed** (what `REPL.SDK` already is) | bump the version; the feed serves it | a folder, a git host's package registry, or a tiny server | yes (folder feed) | someone must pack and publish; a breaking change needs a version policy |
| **B. `dotnet tool` + library package** | `dotnet tool update`; the tool version is pinned in `.config/dotnet-tools.json` | same as A | yes | two artefacts to version (small, and they can share a number) |
| **C. Source dependency** (git submodule/subtree, `ProjectReference`) | `git submodule update` / `git subtree pull` | none | yes | the tool must be built before a consumer can use it; slower builds; consumers see engine internals |
| **D. Fork / copy as a template** | merge upstream by hand | none | yes | the conflict problem above; no version to point at |
| **E. A `dotnet new` template pack** (on top of A/B) | not an upgrade mechanism: it scaffolds a *new* project that already depends on the package | same as A | yes | by itself it is just D with a generator |

## Recommendation: A (with B's tool if you want it), plus E; use D only for experiments

1. **Keep the engine a versioned package on a private feed.** Do not publish to nuget.org: a feed is just a source in `nuget.config`. In order of effort:
   - a **folder feed** (`../feed`, or a network share) with `packageSourceMapping` so only `REPL.*` comes from it: zero hosting, works offline, fine for one developer or one machine;
   - a **git host's registry** (GitHub Packages, Azure Artifacts, GitLab, Gitea) if the code already lives there: adds auth and sharing, still no nuget.org;
   - a **self-hosted server** (BaGet and similar) only if neither fits.
2. **Add a template pack (`REPL.Templates`)** so "REPL as a base" means `dotnet new repl-app` / `repl-tool`: it scaffolds the spec-first layout (`spec/`, `Generated/`, `Implementation/`, a rules file,
   the `commands.md` gate, tests) *referencing* the package, instead of copying engine code. Forks of a template contain only application code, so there is nothing to merge.
3. **Make upgrades visible, so a version bump is safe.** Small additions, none yet built: stamp generated files with the generator version and add a rule that flags stale generated code; give
   grammar files a `schemaVersion` and a `REPL migrate` step; keep rule codes and annotation names stable under SemVer (breaking changes only in a major version); keep a changelog. Consumers then
   pin a version in `Directory.Packages.props` and bump it deliberately; the build says what to regenerate.
4. **If you do fork**: add the original as an `upstream` remote and edit only application directories (`samples/`, new project folders, `spec/`); never edit `src/`, `MonoOptions/` or
   `tools/CommandsMD` in the fork. Then `git merge upstream/main` stays clean. This is a discipline, not a mechanism; the package makes it unnecessary.

## What this costs in this repo

Mostly packaging and process, not redesign: a `pack` script and CI job that publishes to the chosen feed; `PackAsTool` (or a second package) if you want the tool installable on its own; the template
pack; the generator version stamp and the stale-code rule; `schemaVersion` plus a migration step. The engine/app separation already exists in the folder layout.

## The spike (done): can the tool workflow be reached from the package alone?

It could not, and now it can. Copying `tools/CommandsMD` out of the repository failed on both relative `MonoOptions/*.cs` links (`CS2001`) and the `ProjectReference` to `REPL.Attributes` (`MSB9008`). The fix is what the
package now carries: `REPL.Attributes` (referenced through `REPL.SDK`), the Mono.Options sources and describer (`-p:ReplMonoOptions=true`), and CommandsMD itself. With the copy's csproj rewritten to a
`PackageReference` on `REPL.SDK`, it builds against only the feed, passes REPL's own rules, and its man page for `REPL.dll` is identical to the checked-in `commands.md`.
`test/VersioningTests.cs` keeps that spike as a permanent test. `generate` is likewise reachable as the `repl` dotnet tool instead of a DLL in the NuGet cache.

## Questions for the owner (answered: A + E; the feed is `Feeds/` in the repository; the tools are dotnet tools)

1. **Which path?** A (package on a private feed) plus the template pack, as recommended; or C (source dependency), or D (fork) only.
2. **Where would a feed live?** A folder or share, a git host's registry (which host?), or a self-hosted server.
3. **Should the tool also install as a `dotnet tool`** (option B), or is the copy inside the package enough?
