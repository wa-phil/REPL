REPL SDK

A C# implementation (.Net 10) of a REPL (Read, Evaluate, Print, Loop) library and set of tools that features:
* Typed Grammar
* Type Graph
* Commands
* Flows
* State
* Menus
* Forms
* History
* Tab Completion

The REPL SDK produces a NuGet package that contains:
* #REPL# - The tool that reads assemblies from a project via reflection and produces the type graph, and is also
responsible for enforcing properties and rules that enable features of a REPL to exist.  #REPL# is to be used as part
of a project's build system as a post-compilation step to enforce that various properties hold true.  Rule failures or
property violations are then/therefore treated as build errors.  This enables agentic systems to, via a tight inner-loop,
iterate on ensuring that all rules and property invariants hold true without relying on explicit context window
management on the part of a system's/project's maintainer.

# REPL Tool #
#REPL# is a single, multi-mode executable that consolidates the tooling that would otherwise be a separate
"REPL Definition" tool:
* `#REPL# grammar` - takes as input a typed grammar (JSON) and produces a type graph (`--grammar g.json --out graph.json`), or
extracts the grammar from a compiled implementation (`--assembly a.dll --out spec.json`).
* `#REPL# diff` - compares a grammar (the specification) with a compiled assembly (the implementation) in both directions and
exits non-zero on drift (`--ignore-nullability` for specs written before nullable annotations).
* `#REPL# generate` - generates compilable C# from a grammar: types, a catalog for tab completion and forms, and a compiled
dispatcher (`--emit types,catalog,dispatcher` selects parts).
* `#REPL# validate` - reads a project's compiled assembly, builds the type graph, and enforces the properties/rules.
Exits non-zero (build error) on any violation. Rules are extensible: JSON templates, plugin assemblies, `[Tag]` markers (see docs/rules.md).
* `#REPL#` / `#REPL# interactive` - the default mode, the runtime REPL: a session that offers commands with menus, forms, history and tab
completion. `load` browses the file system from the working directory to add assemblies (or `--assembly a.dll`; works on piped input too).
REPL is itself a REPL project: `REPL interactive --assembly REPL.dll` drives REPL with REPL, and every build validates the tool against its own rules.
* `#REPL# inspect` - non-interactive introspection of the graph and CRUD of flows in the grammar file
(`inspect flows`, `inspect flow show|add|update|remove NAME --from X --to Y`).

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
All user-exposed commands are defined as C# attributes on methods on a type.  All input parameter types, and all ouptut 
parameter, or return value types must either be built-in/library provided types or another type covered by the typegraph.

# Flows #
A flow is the minimal path/walk from some node and method in the type graph to some other, specified node, in the graph.
A flow is denoted in the assembly via two attributes: one on the type/method denoting the start of a flow, and the other,
an attribute on a type or method denoting the tail of a flow.  Note that a flow tail attribute on a method denotes that method
being invoked at the end of the flow. The REPL tool enables introspection and CRUD semantics of flows on the tyepgraph. 
Flows can be declared/specified by the user (e.g. from A.B to C) via the REPL tool.  All interstitial types in the typegraph
in between the head and tail of a flow must be implemented and reachable, else an "incomplete implementation" typegraph 
error is raised from the REPL tool at build time.  An "incomplete implementation" typegraph error names the types and methods
whose implementation is missing in a topologically sorted list (from head-to-tail order) for each flow for which the violation
of the rule holds.

# State #
State is the set of nodes in the graph that represent either process-wide singletons, or flow-specific context.  Such nodes in
the typegraph must have these specific attributes applied to their respective types in the type graph.  A node can be a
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
restrictions via regular expression encoded via an attribute, and semantic validation is defined also via an attribute which 
names the semantic validation method.

# History #
History of previously typed commands / text is available at all times via the up/down arrow, when/where/as appropriate.

# Tab Completion #
Known/defined nouns/verbs/types/commands, etc. will be reachable via tab completion to reduce the amount of typing that a
human has to perform to achieve various ends.

# Project Layout #
| File | Summary |
|------|---------|
| [CLAUDE.md](CLAUDE.md) | Guidance for Claude Code when working with this repository (architecture, build-time rules). |
| [README.md](README.md) | This document: feature overview and the core concepts behind the REPL SDK. |
| [REPL.slnx](REPL.slnx) | Solution file at the repo root, referencing the project(s) in `src/`. |
| [.gitignore](.gitignore) | Files and patterns to exclude from version control (build artifacts, IDE settings, secrets). |

## Sub-directories
| Directory | Summary |
|-----------|---------|
| [docs/](docs/) | Design and planning documents. Contains `design.md` (implementation plan) and `README.md` (index of the documents). |
| [src/](src/) | All implementation code: the REPL SDK core library, the attribute library, and the single `REPL` executable, plus the `.targets` build integration. |
| [test/](test/) | All tests. |
