# REPL.Core

The `REPL.Core` library: the canonical type graph model, the grammar JSON schema (POCOs), and the
vendored `Mono.Options` namespace.

| File / Directory | Summary |
|------------------|---------|
| [Graph/](Graph/) | The canonical type graph: `TypeGraph`, `TypeGraphNode`, `TypeGraphEdge`, `TypeGraphRole`, the `TypeGraphBuilder`, and the deterministic `TypeGraphSerializer`. |
| [Grammar/](Grammar/) | The grammar JSON schema as POCOs — `GrammaticalFile`, `GrammarVerb`, `GrammarParameter`, `GrammarRecord`, `GrammarField`, `GrammarEnum`. |

## Sub-directories
| Directory | Summary |
|-----------|---------|
| [`Graph/`](Graph/) | The canonical node/edge/graph model (design §4.1) with equality and deterministic JSON. |
| [`Grammar/`](Grammar/) | The grammar-file POCOs for `REPL grammar` (design §6). |
