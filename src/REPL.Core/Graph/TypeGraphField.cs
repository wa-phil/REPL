namespace REPL.Core;

/// <summary>A record field: name, canonical type, optional regex constraint optional semantic validator ("Type.Method"), and whether it has a non-init setter.</summary>
public sealed record TypeGraphField(string Name, string Type, string? Regex = null, string? Validator = null, bool Mutable = false);

/// <summary>A verb parameter in declared order; <see cref="Role"/> is Input or Out (never Return).</summary>
public sealed record TypeGraphParam(string Name, string Type, TypeGraphRole Role);
