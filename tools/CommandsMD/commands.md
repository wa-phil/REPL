# CommandsMD(1)

## NAME

`CommandsMD` — Render a commands.json command-line description as a man page in markdown. (version 0.1.0.0)

## SYNOPSIS

```text
CommandsMD [render] --input FILE [--output FILE]
CommandsMD describe
```

## DESCRIPTION

Reads the JSON that `REPL commands` generates by reflection over a program's Mono.Options usage, and writes a man-page-style markdown document: name, synopsis, description, one section per mode with its options, a table of every switch, exit status and examples. The output is deterministic, so it can be checked in and diffed.

## MODES

### `render` (default)

Read a commands.json and write the markdown man page.

```text
CommandsMD [render] --input FILE [--output FILE]
```

| Switches | Value | Meaning |
| --- | --- | --- |
| `--input`, `-i` | `<file>` | The commands.json to read, as written by `REPL commands`. Value: `path(file,*.json)`. |
| `--output`, `-o` | `<file>` | Where to write the markdown; standard output when omitted. Value: `path(file)`. |

**Examples**

```text
CommandsMD --input docs/commands.json --output docs/commands.md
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
| `--input`, `-i` | `<file>` | `render` | The commands.json to read, as written by `REPL commands`. Value: `path(file,*.json)`. |
| `--output`, `-o` | `<file>` | `render` | Where to write the markdown; standard output when omitted. Value: `path(file)`. |

## EXIT STATUS

| Code | Meaning |
| --- | --- |
| `0` | Success. |
| `1` | The input is not a valid commands.json. |
| `2` | Usage error: an unknown option, a missing --input, or an unreadable file. |

## EXAMPLES

```text
CommandsMD --input docs/commands.json --output docs/commands.md
CommandsMD describe > tools/CommandsMD/spec/commands.json
```
