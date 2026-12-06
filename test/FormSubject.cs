using REPL.Attributes;

namespace REPL.Tests.Forms;

[Node]
public enum Color { Red, Green, Blue }

[Node, Flags]
public enum Perm { None = 0, Read = 1, Write = 2, Exec = 4 }

[Node]
public sealed record Address(string City, int Zip);

public static class FormRules
{
    public static bool IsAdult(int age) => age >= 18;
}

[Node]
public sealed record Person
{
    [RegexConstraint("^[A-Z][a-z]+$")]
    public string Name { get; init; } = "";

    [SemanticValidation(typeof(FormRules), nameof(FormRules.IsAdult))]
    public int Age { get; init; }

    public bool Active { get; init; }
    public Color Favorite { get; init; }
    public Perm Access { get; init; }
    public Address Home { get; init; } = default!;
    public List<string> Tags { get; init; } = [];
    public DateTime? Since { get; init; }
}

[Node]
public sealed record Team
{
    public string Title { get; init; } = "";
    public Person[] Members { get; init; } = [];
}
