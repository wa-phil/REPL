using REPL.Attributes;

namespace Consumer;

[Node]
public sealed record Credentials(string User, string Password);

[Node]
public sealed class Session { }

[Node]
public sealed class Account
{
    [Command]
    public Session Login(Credentials credentials) => new();
}
