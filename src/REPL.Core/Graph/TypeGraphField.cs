namespace REPL.Core;

/// <summary>A record field: its name, canonical type name, and optional syntactic regex constraint.</summary>
public sealed record TypeGraphField(string Name, string Type, string? Regex = null);

/// <summary>A verb parameter in declared order; <see cref="Role"/> is Input or Out (never Return).</summary>
public sealed record TypeGraphParam(string Name, string Type, TypeGraphRole Role);
