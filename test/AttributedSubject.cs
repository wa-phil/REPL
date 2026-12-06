// Fixture exercising attribute-driven discovery: overloads, generics, statics, properties, annotations.
using REPL.Attributes;

namespace REPL.Tests.Attributed;

[Node, StateSingleton]
public sealed class Settings { }

[Node]
public enum Level { Low, High }

public static class Rules
{
    public static bool Check(int age) => age >= 0;
}

[Node]
public sealed record Account(
    [property: RegexConstraint("^[a-z]+$")] string Name,
    [property: SemanticValidation(typeof(Rules), nameof(Rules.Check))] int Age,
    List<Level> Levels,
    int? Maybe,
    string[] Tags);

[Node, StateFlowContext("signup", "reset"), FlowStart("signup")]
public sealed class Wizard
{
    public string Property { get; set; } = "";

    [Command, FlowStart("signup")]
    public Account Begin(string name) => default!;

    [Verb("Go", "Execute")]
    public int Run(int x) => x;

    [Verb]
    public int Run(string x) => x.Length;

    [Verb]
    public static Wizard Create() => new();

    [Verb, FlowTail("signup")]
    public bool Try(Dictionary<string, int> map, out Level level)
    {
        level = Level.Low;
        return map.Count > 0;
    }

    public int NotAVerb() => 0;
}

/// <summary>Public but without [Node]: must not appear in the graph.</summary>
public sealed class Ignored
{
    [Verb]
    public int Nope() => 0;
}
