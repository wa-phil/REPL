namespace REPL.Core;

/// <summary>Annotation hygiene shared by every graph: distinct, ordinal-sorted, and `encoding:` specs in canonical spelling so equal encodings are equal.</summary>
internal static class AnnotationText
{
    public static string[] Canonical(IEnumerable<string>? annotations) =>
        (annotations ?? []).Select(Canonicalize).Distinct().OrderBy(a => a, StringComparer.Ordinal).ToArray();

    private static string Canonicalize(string annotation) =>
        annotation.StartsWith("encoding:") && annotation.IndexOf('=') is var eq and > 0 && EncodingSpec.TryParse(annotation[(eq + 1)..], out var spec, out _)
            ? annotation[..(eq + 1)] + spec
            : annotation;
}
