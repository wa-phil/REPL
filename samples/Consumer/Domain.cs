using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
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

    // Library types (Task, CancellationToken) and an external type (HttpClient) must not trip REPL0001.
    [Command]
    public Task<Session> LoginAsync(Credentials credentials, CancellationToken cancellation) => Task.FromResult(new Session());

    [Verb]
    public void UseClient(HttpClient client) { }
}
