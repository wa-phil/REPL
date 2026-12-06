# CommandsMD(1)

## NAME

`CommandsMD` — Describe a program's command line by reflection and render it as a man page in markdown. (version 0.1.0.0)

## SYNOPSIS

```text
CommandsMD [generate] (--assembly DLL | --input FILE) [--json FILE] [--markdown FILE]
CommandsMD describe
```

## DESCRIPTION

Describes a program's command line and renders it as a man page in markdown. Given an assembly, it reflects over how the program uses Mono.Options (the same inference `REPL commands` uses) and can write the commands.json, the markdown, or both; given a commands.json it only renders. The output is deterministic, so it can be checked in and diffed.

## MODES

### `generate` (default)

Produce commands.json and/or the markdown man page from a program's assembly or from an existing commands.json.

```text
CommandsMD [generate] (--assembly DLL | --input FILE) [--json FILE] [--markdown FILE]
```

| Switches | Value | Meaning |
| --- | --- | --- |
| `--input`, `-i` | `<file>` | An existing commands.json to read, as written by `REPL commands` or by this tool. Give this or --assembly. Value: `path(file,*.json)`. |
| `--assembly`, `-a` | `<assembly>` | A program to describe by reflection over its Mono.Options usage: it links the shared describer and has static BuildOptionSet() and Meta() methods. Give this or --input. Value: `path(assembly)`. |
| `--json`, `-j` | `<file>` | Write the commands.json here. Value: `path(file)`. |
| `--markdown`, `-m` | `<file>` | Write the man page here. With neither --json nor --markdown, the man page goes to standard output. Value: `path(file)`. |

**Examples**

```text
CommandsMD --assembly src/bin/Release/net10.0/REPL.dll --markdown commands.md
CommandsMD --assembly App.dll --json commands.json --markdown commands.md
CommandsMD --input commands.json
```

### `describe`

Print this tool's own command line as commands.json.

```text
CommandsMD describe
```

_No options._

**Examples**

```text
CommandsMD describe
```

## OPTIONS

| Switches | Value | Modes | Meaning |
| --- | --- | --- | --- |
| `--version`, `-v` |   | all | Print the version and exit. |
| `--help`, `-h`, `-?` |   | all | Print usage and exit. |
| `--input`, `-i` | `<file>` | `generate` | An existing commands.json to read, as written by `REPL commands` or by this tool. Give this or --assembly. Value: `path(file,*.json)`. |
| `--assembly`, `-a` | `<assembly>` | `generate` | A program to describe by reflection over its Mono.Options usage: it links the shared describer and has static BuildOptionSet() and Meta() methods. Give this or --input. Value: `path(assembly)`. |
| `--json`, `-j` | `<file>` | `generate` | Write the commands.json here. Value: `path(file)`. |
| `--markdown`, `-m` | `<file>` | `generate` | Write the man page here. With neither --json nor --markdown, the man page goes to standard output. Value: `path(file)`. |

## EXIT STATUS

| Code | Meaning |
| --- | --- |
| `0` | Success. |
| `1` | The input is not a valid commands.json, or the assembly cannot be described. |
| `2` | Usage error: an unknown option, neither or both of --assembly and --input, or an unreadable file. |

## EXAMPLES

```text
CommandsMD --assembly src/bin/Release/net10.0/REPL.dll --markdown commands.md
CommandsMD describe > tools/CommandsMD/spec/commands.json
```
