using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace REPL.Core;

public enum FileEntryKind { Up, Directory, Assembly }

public sealed record FileEntry(string Label, string Path, FileEntryKind Kind);

/// <summary>
/// The file system as a menu: `../`, sub-directories, and the managed assemblies that use REPL's attributes. Reference assemblies, native
/// libraries and assemblies that never mention <c>[Node]</c> are left out (load those by explicit path).
/// </summary>
public static class FileSystemMenu
{
    public static IReadOnlyList<FileEntry> List(string directory)
    {
        var full = System.IO.Path.GetFullPath(directory);
        var up = Directory.GetParent(full) is { } parent ? [new FileEntry("../", parent.FullName, FileEntryKind.Up)] : Array.Empty<FileEntry>();
        var dirs = Directory.GetDirectories(full).Where(d => !System.IO.Path.GetFileName(d).StartsWith('.')).OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
            .Select(d => new FileEntry(System.IO.Path.GetFileName(d) + "/", d, FileEntryKind.Directory));
        var dlls = Directory.GetFiles(full, "*.dll").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).Where(IsCandidate)
            .Select(f => new FileEntry(System.IO.Path.GetFileName(f), f, FileEntryKind.Assembly));
        return up.Concat(dirs).Concat(dlls).ToArray();
    }

    /// <summary>Managed, not a reference assembly, and refers to <c>REPL.Attributes.NodeAttribute</c>.</summary>
    public static bool IsCandidate(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var pe = new PEReader(stream);
            if (!pe.HasMetadata) return false;
            var md = pe.GetMetadataReader();
            return md.IsAssembly && !IsReferenceAssembly(md) &&
                   md.TypeReferences.Select(md.GetTypeReference).Any(t => md.GetString(t.Name) == "NodeAttribute" && md.GetString(t.Namespace) == "REPL.Attributes");
        }
        catch (Exception ex) when (ex is BadImageFormatException or IOException or UnauthorizedAccessException) { return false; }
    }

    private static bool IsReferenceAssembly(MetadataReader md) =>
        md.GetAssemblyDefinition().GetCustomAttributes().Select(md.GetCustomAttribute).Any(a =>
            a.Constructor.Kind == HandleKind.MemberReference &&
            md.GetMemberReference((MemberReferenceHandle)a.Constructor).Parent is { Kind: HandleKind.TypeReference } parent &&
            md.GetString(md.GetTypeReference((TypeReferenceHandle)parent).Name) == "ReferenceAssemblyAttribute");

    private sealed record Browse(string Directory, string? Chosen, bool Cancelled);

    /// <summary>Lets the user walk the file system until they choose an assembly (returns its path) or cancel (null).</summary>
    public static string? Pick(IPrompter prompter, string start) =>
        Loop.Until(new Browse(start, null, false), b => Step(prompter, b), b => b.Chosen is not null || b.Cancelled) is { Chosen: { } chosen } ? chosen : null;

    private static Browse Step(IPrompter prompter, Browse state)
    {
        IReadOnlyList<FileEntry> entries;
        try { entries = List(state.Directory); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            prompter.Print($"cannot read {state.Directory}: {ex.Message}");
            return state with { Directory = Directory.GetParent(state.Directory)?.FullName ?? state.Directory, Cancelled = Directory.GetParent(state.Directory) is null };
        }
        var labels = entries.Select(e => e.Label).ToArray();
        if (labels.Length == 0) { prompter.Print($"{state.Directory}: nothing to open here"); return state with { Cancelled = true }; }
        var picked = prompter.Choose($"Load from {state.Directory}", labels, false);
        if (picked is null) return state with { Cancelled = true };
        var entry = entries.First(e => e.Label == picked[0]);
        return entry.Kind == FileEntryKind.Assembly ? state with { Chosen = entry.Path } : state with { Directory = entry.Path };
    }
}
