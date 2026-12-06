using REPL.Attributes;

namespace Consumer;

/// <summary>Not a [Node]: using it in a command signature violates REPL0001.</summary>
public sealed class Foo { }

[Node]
public sealed class Service
{
    [Command]
    public Foo Bad() => new();
}
