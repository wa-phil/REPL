namespace REPL.Core;

/// <summary>
/// A rule violation. <see cref="ToString"/> uses MSBuild's canonical diagnostic format so an
/// <c>Exec</c> of <c>REPL validate</c> surfaces each one as a build error.
/// </summary>
[REPL.Attributes.Node]
public sealed record Violation(string Code, string Message)
{
    public override string ToString() => $"REPL : error {Code}: {Message}";
}
