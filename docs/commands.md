# REPL(1)

## NAME

`REPL` — Typed grammar, type graph and build-time rule enforcement. (version 0.1.0.0)

## SYNOPSIS

```text
REPL validate --assembly DLL [--grammar FILE] [--rules FILE]... [--disable CODE]...
REPL [interactive] [--assembly DLL]... [--namespace NS] [--history FILE]
REPL generate --grammar FILE --out DIR [--namespace NS] [--emit PARTS]
REPL inspect (--grammar FILE | --graph FILE | --assembly DLL) | REPL inspect flows | REPL inspect flow (show|add|update|remove) NAME
REPL commands [--out FILE]
REPL diff --grammar FILE --assembly DLL
REPL grammar --grammar FILE --out FILE | REPL grammar --assembly DLL --out FILE
```

## DESCRIPTION

REPL reads a project's compiled assemblies, builds a type graph, and enforces rules over it. With no mode it starts an interactive session. Every mode but `interactive` reads files and exits with a status that makes it usable as a build step.

## MODES

### `validate`

Read an assembly, build its type graph and enforce the rules; a violation exits non-zero.

```text
REPL validate --assembly DLL [--grammar FILE] [--rules FILE]... [--disable CODE]...
```

| Switches | Value | Meaning |
| --- | --- | --- |
| `--grammar`, `-g` | `<file>` | The JSON grammar file: the specification. Value: `path(file,*.json)`. |
| `--assembly`, `-a` | `<assembly>` | A compiled assembly. Value: `path(assembly)`. |
| `--references`, `-r` | `<assembly-list>` | Extra dependency assemblies, as an encoded list, for reading --assembly. Value: `list(path(assembly))`. |
| `--rules` | `<file>` | A rule file: `.json` templates, or an assembly with IRule classes. Value: `path(file)`. Repeatable. |
| `--disable` | `<code>` | A rule code to switch off; an unknown code is an error. Value: `code`. Repeatable. |
| `--list-rules` |   | Print the rule catalog and exit. |
| `--namespace`, `-n` | `<text>` | Only \[Node\] types in this namespace; also the namespace of generated code. Value: `text`. |

**Examples**

```text
REPL validate --assembly App.dll --grammar spec/app.json --rules spec/app.rules.json
REPL validate --list-rules
```

### `interactive` (default)

Start a session: menus, forms, history and tab completion; `load` adds assemblies from the file system.

```text
REPL [interactive] [--assembly DLL]... [--namespace NS] [--history FILE]
```

| Switches | Value | Meaning |
| --- | --- | --- |
| `--assembly`, `-a` | `<assembly>` | A compiled assembly. Value: `path(assembly)`. Repeatable. |
| `--history` | `<file>` | A file that persists command history between sessions. Value: `path(file)`. |
| `--namespace`, `-n` | `<text>` | Only \[Node\] types in this namespace; also the namespace of generated code. Value: `text`. |

**Examples**

```text
REPL
REPL --assembly App.dll
```

### `generate`

Generate C# from a grammar: types, a catalog, and a dispatcher.

```text
REPL generate --grammar FILE --out DIR [--namespace NS] [--emit PARTS]
```

| Switches | Value | Meaning |
| --- | --- | --- |
| `--grammar`, `-g` | `<file>` | The JSON grammar file: the specification. Value: `path(file,*.json)`. |
| `--out`, `-o` | `<path>` | Where to write the result: a file, or a directory when several files are written. Value: `path(any)`. |
| `--emit` | `<code-list>` | The parts to generate: types, catalog, dispatcher; add `partial` for partial verb declarations (default: all). Value: `list(code,sep=',')`. |
| `--namespace`, `-n` | `<text>` | Only \[Node\] types in this namespace; also the namespace of generated code. Value: `text`. |

**Examples**

```text
REPL generate --grammar spec/app.json --out Generated --namespace App --emit types,partial
```

### `inspect`

Print a graph's nodes, verbs and flows, or list and edit flows in a grammar file.

```text
REPL inspect (--grammar FILE | --graph FILE | --assembly DLL) | REPL inspect flows | REPL inspect flow (show|add|update|remove) NAME
```

| Switches | Value | Meaning |
| --- | --- | --- |
| `--grammar`, `-g` | `<file>` | The JSON grammar file: the specification. Value: `path(file,*.json)`. |
| `--graph`, `-G` | `<file>` | A type graph JSON artifact. Value: `path(file,*.json)`. |
| `--assembly`, `-a` | `<assembly>` | A compiled assembly. Value: `path(assembly)`. |
| `--out`, `-o` | `<path>` | Where to write the result: a file, or a directory when several files are written. Value: `path(any)`. |
| `--references`, `-r` | `<assembly-list>` | Extra dependency assemblies, as an encoded list, for reading --assembly. Value: `list(path(assembly))`. |
| `--from` | `<text>` | A flow head: `Type` or `Type.Verb`. Value: `text`. Repeatable. |
| `--to` | `<text>` | A flow tail: `Type` or `Type.Verb`. Value: `text`. Repeatable. |
| `--namespace`, `-n` | `<text>` | Only \[Node\] types in this namespace; also the namespace of generated code. Value: `text`. |

**Examples**

```text
REPL inspect --assembly App.dll
REPL inspect flow add signup --grammar spec/app.json --from User --to Session
```

### `commands`

Describe REPL's own command line as JSON (modes, switches, values, exit codes), generated by reflection.

```text
REPL commands [--out FILE]
```

| Switches | Value | Meaning |
| --- | --- | --- |
| `--out`, `-o` | `<path>` | Where to write the result: a file, or a directory when several files are written. Value: `path(any)`. |

**Examples**

```text
REPL commands --out docs/commands.json
```

### `diff`

Compare a grammar (the specification) with an assembly (the implementation) in both directions.

```text
REPL diff --grammar FILE --assembly DLL
```

| Switches | Value | Meaning |
| --- | --- | --- |
| `--grammar`, `-g` | `<file>` | The JSON grammar file: the specification. Value: `path(file,*.json)`. |
| `--assembly`, `-a` | `<assembly>` | A compiled assembly. Value: `path(assembly)`. |
| `--references`, `-r` | `<assembly-list>` | Extra dependency assemblies, as an encoded list, for reading --assembly. Value: `list(path(assembly))`. |
| `--ignore-nullability` |   | Compare as if reference-type nullability annotations did not exist. |
| `--namespace`, `-n` | `<text>` | Only \[Node\] types in this namespace; also the namespace of generated code. Value: `text`. |

**Examples**

```text
REPL diff --grammar spec/app.json --assembly App.dll
```

### `grammar`

Build a type graph from a grammar, or extract the grammar from an assembly.

```text
REPL grammar --grammar FILE --out FILE | REPL grammar --assembly DLL --out FILE
```

| Switches | Value | Meaning |
| --- | --- | --- |
| `--grammar`, `-g` | `<file>` | The JSON grammar file: the specification. Value: `path(file,*.json)`. |
| `--assembly`, `-a` | `<assembly>` | A compiled assembly. Value: `path(assembly)`. |
| `--out`, `-o` | `<path>` | Where to write the result: a file, or a directory when several files are written. Value: `path(any)`. |
| `--references`, `-r` | `<assembly-list>` | Extra dependency assemblies, as an encoded list, for reading --assembly. Value: `list(path(assembly))`. |
| `--namespace`, `-n` | `<text>` | Only \[Node\] types in this namespace; also the namespace of generated code. Value: `text`. |

**Examples**

```text
REPL grammar --grammar spec/app.json --out graph.json
REPL grammar --assembly App.dll --out spec/app.json
```

## OPTIONS

| Switches | Value | Modes | Meaning |
| --- | --- | --- | --- |
| `--version`, `-v` |   | all | Print the version and exit. |
| `--help`, `-h`, `-?` |   | all | Print usage and exit. |
| `--grammar`, `-g` | `<file>` | `validate`, `generate`, `inspect`, `diff`, `grammar` | The JSON grammar file: the specification. Value: `path(file,*.json)`. |
| `--graph`, `-G` | `<file>` | `inspect` | A type graph JSON artifact. Value: `path(file,*.json)`. |
| `--assembly`, `-a` | `<assembly>` | `validate`, `interactive`, `inspect`, `diff`, `grammar` | A compiled assembly. Value: `path(assembly)`. Repeatable in `interactive`. |
| `--out`, `-o` | `<path>` | `generate`, `inspect`, `commands`, `grammar` | Where to write the result: a file, or a directory when several files are written. Value: `path(any)`. |
| `--references`, `-r` | `<assembly-list>` | `validate`, `inspect`, `diff`, `grammar` | Extra dependency assemblies, as an encoded list, for reading --assembly. Value: `list(path(assembly))`. |
| `--from` | `<text>` | `inspect` | A flow head: `Type` or `Type.Verb`. Value: `text`. Repeatable in `inspect`. |
| `--to` | `<text>` | `inspect` | A flow tail: `Type` or `Type.Verb`. Value: `text`. Repeatable in `inspect`. |
| `--ignore-nullability` |   | `diff` | Compare as if reference-type nullability annotations did not exist. |
| `--rules` | `<file>` | `validate` | A rule file: `.json` templates, or an assembly with IRule classes. Value: `path(file)`. Repeatable in `validate`. |
| `--disable` | `<code>` | `validate` | A rule code to switch off; an unknown code is an error. Value: `code`. Repeatable in `validate`. |
| `--list-rules` |   | `validate` | Print the rule catalog and exit. |
| `--emit` | `<code-list>` | `generate` | The parts to generate: types, catalog, dispatcher; add `partial` for partial verb declarations (default: all). Value: `list(code,sep=',')`. |
| `--history` | `<file>` | `interactive` | A file that persists command history between sessions. Value: `path(file)`. |
| `--namespace`, `-n` | `<text>` | `validate`, `interactive`, `generate`, `inspect`, `diff`, `grammar` | Only \[Node\] types in this namespace; also the namespace of generated code. Value: `text`. |

## EXIT STATUS

| Code | Meaning |
| --- | --- |
| `0` | Success: no violations, no drift, or the session ended normally. |
| `1` | Rule violations, spec drift, or invalid input files. |
| `2` | Usage error: a missing or unknown option, a forgotten mode, or an unreadable input. |
| `3` | An unexpected error (set REPL\_DEBUG for the stack trace). |

## EXAMPLES

```text
REPL
REPL --assembly bin/Debug/net10.0/App.dll
REPL validate --assembly App.dll --grammar spec/app.json
REPL commands --out docs/commands.json
```
