// The M3 consumer subject: a small, real compiled assembly that the reflection builder (M3)
// reflects over. `REPL validate` reflects over a consumer's compiled assembly the same way;
// here the test project *is* the consumer. The verbs below define the type graph M3 rebuilds.

namespace REPL.Tests.Sample;

/// <summary>A token in the sample domain.</summary>
public sealed record Token { }

/// <summary>Credentials, carrying a <see cref="Token"/>.</summary>
public sealed record Credentials(Token Token);

/// <summary>
/// The sample's user account. <see cref="Login"/> and <see cref="WhoAmI"/> are the verbs M3 turns
/// into the graph's edges — the grammar in <see cref="ReflectionGraphBuilderTests"/> describes them.
/// </summary>
public sealed class User
{
    public Session Login(Credentials credentials) => default!;
    public Credentials WhoAmI() => default!;
}

/// <summary>
/// The sample's session. <see cref="Save"/> matches the grammar's <c>Save</c> exactly: the
/// <c>ok</c> flag is an <c>out bool</c> (an Out edge) and the <c>id</c> is the return value
/// (a Return edge), so reflection and the grammar agree on the graph.
/// </summary>
public sealed class Session
{
    public Token Save(Session data, out bool ok)
    {
        ok = data is not null;
        return default!;
    }
}

/// <summary>The sample's role sum type.</summary>
public enum Role { Admin, Member }
