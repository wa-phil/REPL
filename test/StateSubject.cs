using REPL.Attributes;

namespace REPL.Tests.State;

[Node, StateSingleton]
public sealed class Config { public int N; }

[Node, StateFlowContext("shop")]
public sealed record Cart(int Items);

[Node, StateFlowContext("shop", "refund")]
public sealed record Receipt(string Id);

[Node]
public sealed class Plain { }

[Node]
public sealed record NoCtor(int X);
