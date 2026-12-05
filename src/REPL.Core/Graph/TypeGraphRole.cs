namespace REPL.Core;

/// <summary>
/// The role an edge plays relative to the node it is attached to.
/// </summary>
public enum TypeGraphRole
{
    /// <summary>An input parameter flowing into the verb's receiver node.</summary>
    Input,

    /// <summary>The verb's return type, leaving the receiver node.</summary>
    Return,

    /// <summary>A verb's out parameter, leaving the receiver node.</summary>
    Out,
}
