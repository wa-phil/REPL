using REPL.Attributes;

namespace ReplApp;

/// <summary>A node is a user-defined type the REPL knows about; a [Verb] or [Command] method on it is something a user can run.</summary>
[Node]
public sealed class Greeter
{
    [Command]
    public string Greet([Encoding("text")] string name) => $"hello {name}";
}
