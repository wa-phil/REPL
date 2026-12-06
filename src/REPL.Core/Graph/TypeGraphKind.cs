namespace REPL.Core;

/// <summary>What a node declares: a noun (class with verbs), an immutable record, or an enum.</summary>
public enum TypeGraphKind
{
    Noun,
    Record,
    Enum,
}
