namespace REPL.Attributes;

/// <summary>Marks a public type (class, record or enum) as a node of the type graph.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Enum, Inherited = false)]
public sealed class NodeAttribute : Attribute;

/// <summary>Marks a method as a verb on its type; optional semantic aliases resolve to the same verb.</summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class VerbAttribute(params string[] aliases) : Attribute
{
    public string[] Aliases { get; } = aliases;
}

/// <summary>Marks a verb as a user-exposed command (implies <see cref="VerbAttribute"/>).</summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class CommandAttribute : Attribute;

/// <summary>Head of the named flow: a type, or the method invoked first.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Method, AllowMultiple = true, Inherited = false)]
public sealed class FlowStartAttribute(string flow) : Attribute
{
    public string Flow { get; } = flow;
}

/// <summary>Tail of the named flow: a type, or the method invoked last.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Method, AllowMultiple = true, Inherited = false)]
public sealed class FlowTailAttribute(string flow) : Attribute
{
    public string Flow { get; } = flow;
}

/// <summary>The type is a process-wide singleton; exclusive with <see cref="StateFlowContextAttribute"/>.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public sealed class StateSingletonAttribute : Attribute;

/// <summary>The type is context for the named flows; it must name every flow it belongs to.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public sealed class StateFlowContextAttribute(params string[] flows) : Attribute
{
    public string[] Flows { get; } = flows;
}

/// <summary>Syntactic constraint on a record field: input must match the regular expression.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter, Inherited = false)]
public sealed class RegexConstraintAttribute(string pattern) : Attribute
{
    public string Pattern { get; } = pattern;
}

/// <summary>Semantic validation of a record field by the named static method on <paramref name="type"/>.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter, Inherited = false)]
public sealed class SemanticValidationAttribute(Type type, string method) : Attribute
{
    public Type Type { get; } = type;
    public string Method { get; } = method;
}

/// <summary>A free-form marker (<c>[Tag("audited")]</c>) that becomes the graph annotation <c>tag:audited</c>, for rules to key on.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Enum | AttributeTargets.Method, AllowMultiple = true, Inherited = false)]
public sealed class TagAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}
