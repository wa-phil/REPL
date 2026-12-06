# ReplApp: notes for agents

This project consumes the private `REPL.SDK` package; every `dotnet build` runs `REPL validate` on the output, and a rule violation is a build error (`error REPLnnnn`).
Iterate: build, read the errors, fix, build.

- The package guide (what it is, rule codes, MSBuild properties, how to run the tool) ships inside the package:
  `~/.nuget/packages/repl.sdk/REPL_SDK_VERSION/AGENTS.md`.
- The feed that holds `REPL.SDK` is named in `nuget.config` (`REPL_FEED_PLACEHOLDER`). If restore cannot find `REPL.SDK`, the feed is missing or empty:
  build it from a checkout of the REPL repository with `scripts/publish-feed.sh`.
- Describe commands with `[Node]` types and `[Command]`/`[Verb]` methods (see `Domain.cs`). Every string input needs an `[Encoding(...)]`.
- Run it interactively: `dotnet ~/.nuget/packages/repl.sdk/REPL_SDK_VERSION/tools/net10.0/REPL.dll interactive --assembly bin/Debug/net10.0/ReplApp.dll`.
