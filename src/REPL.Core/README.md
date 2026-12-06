# REPL.Core

The `REPL.Core` library: the canonical type graph model, the grammar JSON schema (POCOs), and the
vendored `Mono.Options` namespace.

| File / Directory | Summary |
|------------------|---------|
| [Graph/](Graph/) | The canonical type graph: `TypeGraph`, `TypeGraphNode`, `TypeGraphEdge`, `TypeGraphRole`, the `TypeGraphBuilder`, `TypeGraphVerb`/`Field`/`Param`, `TypeNames`, `ReflectionGraphBuilder`, `AssemblyInspector` (MetadataLoadContext), `GraphDiff`, `InspectReport`, and the deterministic `TypeGraphSerializer`. |
| [Validation/](Validation/) | Rule engine and validators (commands, flows, state, forms), `FlowAnalysis`, `Violation`. |
| [Domain/](Domain/) | The tool described as REPL nouns and verbs (`Workbench`, `CheckOptions`, verbs on `TypeGraph`/`GrammaticalFile`); flows `check`, `diff`, `extract`, `author`. |
| [Interactive/](Interactive/) | The terminal UI as pure state machines: `MenuModel`, `LineEditor`, `History`, `Completer`, `FormRunner`, `Session` (a workspace of `LoadedProgram`s), `FileSystemMenu`, prompters. |
| [Runtime/](Runtime/) | Execution support: `RuntimeLoader`, `RuntimeModel`, `ReflectionDispatcher`, `StateStore`, value parsing/formatting. |
| [Generation/](Generation/) | `CodeGenerator`: compilable, attribute-annotated C# from a grammar. |
| [Grammar/](Grammar/) | The grammar JSON schema as POCOs — `GrammaticalFile`, `GrammarVerb`, `GrammarParameter`, `GrammarRecord`, `GrammarField`, `GrammarEnum` — plus `GrammarValidator`, `GrammarGraphBuilder` and the reverse `GrammarFromGraphBuilder`. |

## Sub-directories
| Directory | Summary |
|-----------|---------|
| [`Graph/`](Graph/) | The canonical node/edge/graph model (design §4.1) with equality and deterministic JSON. |
| [`Grammar/`](Grammar/) | The grammar-file POCOs for `REPL grammar` (design §6). |
