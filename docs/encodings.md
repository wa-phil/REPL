# Encodings

A string input often packs structured data: a path, a list of paths, `name=value` pairs. `[Encoding("spec")]` says what a string encodes, so tools can
validate it, suggest values, enter it element by element, and encode it with the right escaping. It becomes the annotation `encoding:Name=spec` on the
verb (for a parameter) or the record (for a property), so it survives reflection, grammars, diffs and code generation.

```csharp
[Verb] public TypeGraph Reflect(
    [Encoding("path(assembly)")] string assembly,
    [Encoding("text")] string? ns,
    [Encoding("list(path(assembly))")] string? references);
```

## The language

| Spec | Meaning |
|------|---------|
| `text` | Any text; nothing to validate. |
| `code` | A letter followed by letters and digits (rule codes, identifiers). |
| `int`, `bool` | An integer; `true` or `false`. |
| `json` | A JSON document. |
| `enum(Name)` | One member of the named enum (checked when the members are known). |
| `path(kind[,glob])` | A path. `kind` is `file`, `dir`, `assembly` or `any`; `glob` narrows suggestions (`path(file,*.json)`). |
| `list(item[,sep='c'][,esc='c'])` | A sequence of `item`s joined by `sep` (default `;`). |
| `map(key,value[,sep][,pair][,esc])` | `key=value` entries joined by `sep` (defaults `;` and `=`). |
| `base64`, `base64url`, `hex`, `percent` | Opaque bytes written as text (`base64(bytes)` is the long form). |
| `base64(inner[,charset=utf8])` (likewise the others) | A *payload* described by `inner`, written as text bytes in a charset, then in that transport: `base64(json)`, `hex(text,charset=utf16)`, `base64(list(code))`. |

Arguments after the item specs are named: `sep`, `pair`, `esc`. A one-character value may be bare (`sep=:`) or quoted (`sep=':'`); a comma,
parenthesis or quote must be quoted (`sep=','`). `esc=none` disables escaping. Specs nest (`map(code,list(int,sep=','))`), but a nested
list needs a different separator from its parent.

**Canonical spelling.** A spec is parsed and re-printed with defaults omitted, so `list( code , sep=';' )` and `list(code)` are the same encoding and
produce equal graphs. Annotations are canonicalised wherever a graph is built (reflection and grammars alike).

## Bytes and character sets

A transport turns bytes into text; a charset turns text into bytes. They compose: `base64(json)` is a JSON document, encoded as UTF-8 bytes, written in base64.

| Transport | Alphabet | Notes |
|-----------|----------|-------|
| `base64` | `A-Z a-z 0-9 + /` | `=` padding to a multiple of 4, as RFC 4648 section 4. |
| `base64url` | `A-Z a-z 0-9 - _` | No padding (RFC 4648 section 5); safe in URLs and file names. |
| `hex` | `0-9 a-f` | Pairs of digits; written lowercase, read either case. |
| `percent` | unreserved `A-Za-z0-9-._~`, else `%XX` | Written with uppercase hex; non-ASCII must be percent-encoded. |

Charsets (`charset=`): `utf8` (the default), `utf16` (little-endian), `utf16be`, `ascii`, `latin1`. A charset applies only to a text payload (`base64(bytes,charset=utf16)` is an
error). **Everything is strict**: malformed base64, an odd number of hex digits, a stray `%`, bytes that are not valid in the charset, or text the charset cannot represent
are errors with a message, never silent replacement characters. The payload's `inner` spec is then validated on the decoded text (`base64(json)` checks the JSON).
In the API: `Encodings.EncodeBytes/DecodeBytes` for opaque transports, `EncodeText/DecodeText` for text payloads.

Transports nest in lists and maps (`list(base64url)`); their output never contains the separator or escape characters, so no escaping is involved.

## Escaping

Inside a list or map, the escape character protects the separator, the pair character and itself:

| Elements | Encoded with `list(text)` |
|----------|---------------------------|
| `a;b`, `c\d`, `;` | `a\;b;c\\d;\;` |

- The escape character defaults to `\`, **except for paths**: a list whose items are all paths has no escape, because a backslash escape would eat
  the separators of a Windows path (`C:\a\b.dll;C:\c.dll` decodes unchanged). A path that itself contains the separator cannot be encoded
  there; `Encode` says so instead of producing something ambiguous. Give the list an explicit `esc='\'` if you need that.
- A dangling escape (a trailing `\`) is an error. Escaping a character that needs none yields that character.
- The empty string is the empty list; a list of one empty element cannot be represented.
- Maps split each entry on the first *unescaped* pair character, so values may contain `=` when escaped.

Every producer must use the codec (`Encodings.Encode`/`EncodeList`) rather than joining strings, and every consumer `Decode`/`DecodeList`:
`CheckOptions.Of` does, and the MSBuild targets' bare `;` join is safe precisely because path lists have no escape.

## What reads an encoding

- **Validation**: `Encodings.Validate` decodes and checks each scalar (`'b b' is not a valid code`); forms re-prompt on a problem.
- **Suggestions**: `path(assembly)` offers the loaded assemblies; `path(file,*.json)` offers matching files under the working directory; a list suggests
  like its item. `[Suggest("source")]` remains for custom sources and overrides the derived one.
- **Entry**: a list-encoded string with suggestions is built one element at a time (the file menu per element, `(none)` finishes) and encoded;
  without suggestions the whole value is typed at one prompt and validated by the codec.
- **Rules**: `REPL0304` an encoding that does not parse; `REPL0305` an encoding on an input that is not a string. A *project* rule can require
  every string input to declare one (built-in rules `REPL0306`/`REPL0307`, `REPL0308`/`REPL0309` for path-like names).
- **Command line**: a field behind a Mono.Options option carries `[Encoding]`, and `REPL commands` reports it (`commands.md`).

## Not covered

How a *file* is stored (a BOM, line endings) is the reading code's business, not this language's. A list spread over repeated command-line arguments
(`--rules a --rules b`) is represented by the option being repeatable, not by an encoding.
