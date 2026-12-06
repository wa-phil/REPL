using System.Text.Json;
using System.Text.RegularExpressions;

namespace REPL.Core;

public abstract record JNode(int Start, int End);

public sealed record JAtom(int Start, int End) : JNode(Start, End);

public sealed record JProp(string Key, int KeyStart, JNode Value);

public sealed record JObject(int Start, int End, IReadOnlyList<JProp> Props) : JNode(Start, End)
{
    public JProp? Prop(string key) => Props.FirstOrDefault(p => p.Key == key);
}

public sealed record JArray(int Start, int End, IReadOnlyList<JNode> Items) : JNode(Start, End);

/// <summary>
/// Position-aware JSON editing: every operation splices the original text and touches nothing else, so an edited
/// file keeps its formatting and diffs show only the change. Each insert has an exact inverse remove.
/// </summary>
public static class JsonText
{
    private static readonly Regex Atom = new(@"\G(?:""(?:[^""\\]|\\.)*""|[^\s,\]\}:]+)", RegexOptions.Compiled);

    public static JNode Parse(string text) => Value(text, Skip(text, 0)).Node;

    private static readonly Regex Space = new(@"\G\s*", RegexOptions.Compiled);

    private static int Skip(string s, int i) => i + Space.Match(s, i).Length;

    private static (JNode Node, int Next) Value(string s, int i) =>
        s[i] == '{' ? Object(s, i)
        : s[i] == '[' ? Array(s, i)
        : Atom.Match(s, i) is { Success: true } m ? (new JAtom(i, i + m.Length), i + m.Length)
        : throw new JsonException($"unexpected character '{s[i]}' at {i}");

    private static (JNode, int) Object(string s, int start)
    {
        var props = Members(s, Skip(s, start + 1), []);
        return (new JObject(start, props.End + 1, props.Props), props.End + 1);
    }

    private static (IReadOnlyList<JProp> Props, int End) Members(string s, int i, List<JProp> acc)
    {
        if (s[i] == '}') return (acc, i);
        var key = Atom.Match(s, i);
        var colon = Skip(s, i + key.Length);
        var (value, next) = Value(s, Skip(s, colon + 1));
        acc.Add(new JProp(JsonSerializer.Deserialize<string>(key.Value)!, i, value));
        var after = Skip(s, next);
        return Members(s, s[after] == ',' ? Skip(s, after + 1) : after, acc);
    }

    private static (JNode, int) Array(string s, int start)
    {
        var items = Elements(s, Skip(s, start + 1), []);
        return (new JArray(start, items.End + 1, items.Items), items.End + 1);
    }

    private static (IReadOnlyList<JNode> Items, int End) Elements(string s, int i, List<JNode> acc)
    {
        if (s[i] == ']') return (acc, i);
        var (value, next) = Value(s, i);
        acc.Add(value);
        var after = Skip(s, next);
        return Elements(s, s[after] == ',' ? Skip(s, after + 1) : after, acc);
    }

    public static string Quote(string value) => JsonSerializer.Serialize(value);

    public static string Text(string s, JNode node) => s[node.Start..node.End];

    private static string Splice(string s, int start, int end, string text) => s[..start] + text + s[end..];

    public static string AppendItem(string s, JArray array, string itemText) =>
        array.Items.Count == 0
            ? Splice(s, array.Start + 1, array.End - 1, itemText)
            : Splice(s, array.Items[^1].End, array.Items[^1].End, ", " + itemText);

    public static string RemoveItem(string s, JArray array, int index) =>
        array.Items.Count == 1 ? Splice(s, array.Start + 1, array.End - 1, "")
        : index == array.Items.Count - 1 ? Splice(s, array.Items[index - 1].End, array.Items[index].End, "")
        : Splice(s, array.Items[index].Start, array.Items[index + 1].Start, "");

    public static string InsertProperty(string s, JObject obj, string key, string valueText)
    {
        var property = $"{Quote(key)}: {valueText}";
        if (obj.Props.Count == 0) return Splice(s, obj.Start + 1, obj.End - 1, $" {property} ");
        var last = obj.Props[^1];
        var multiline = s[obj.Start..obj.End].Contains('\n');
        var lineStart = s.LastIndexOf('\n', last.KeyStart) + 1;
        var separator = multiline ? ",\n" + s[lineStart..last.KeyStart] : ", ";
        return Splice(s, last.Value.End, last.Value.End, separator + property);
    }

    public static string RemoveProperty(string s, JObject obj, string key)
    {
        var index = obj.Props.ToList().FindIndex(p => p.Key == key);
        return obj.Props.Count == 1 ? Splice(s, obj.Start + 1, obj.End - 1, "")
            : index == obj.Props.Count - 1 ? Splice(s, obj.Props[index - 1].Value.End, obj.Props[index].Value.End, "")
            : Splice(s, obj.Props[index].KeyStart, obj.Props[index + 1].KeyStart, "");
    }
}
