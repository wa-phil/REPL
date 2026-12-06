using REPL.Attributes;

namespace REPL.Tests.Mutable;

[Node]
public sealed record Loose
{
    public int Counter { get; set; }
    public int Frozen { get; init; }
}
