using REPL.Attributes;
using REPL.Core;

namespace REPL.Tests;

/// <summary>Declarative JSON rules, [Tag] annotations, and code plugins driven through the real CLI.</summary>
public sealed class RuleExtensionTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("repl-rules").FullName;
    private static readonly string Repl = Path.Combine(AppContext.BaseDirectory, "REPL.dll");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static TypeGraph Graph() => GrammarGraphBuilder.Build(GrammaticalFile.Deserialize("""
    { "nouns": ["user", "Order"],
      "records": [ { "name": "Line", "fields": [ { "name": "qty", "type": "int" }, { "name": "Price", "type": "int" } ] } ],
      "enums": [ { "name": "Kind", "values": ["Big", "small"] } ],
      "annotations": { "Order": ["tag:audited"] },
      "verbs": [
        { "name": "place", "on": "Order", "annotations": ["command"], "inputs": [ { "name": "a", "type": "int" }, { "name": "b", "type": "int" }, { "name": "c", "type": "object" } ] },
        { "name": "Cancel", "on": "Order", "annotations": ["command", "tag:audited"] } ] }
    """));

    private static string[] Run(string rule) =>
        RuleSet.Default.With(JsonRules.Parse($$"""{ "rules": [ {{rule}} ] }""").ToArray()).Run(new RuleContext(Graph(), Graph(), null)).Select(v => v.ToString()).ToArray();

    [Fact]
    public void NamePattern_Nodes() =>
        Assert.Equal(["REPL : error ORG001: user: node name 'user' does not match ^[A-Z]"],
            Run("""{ "id": "n", "code": "ORG001", "kind": "name-pattern", "target": "node", "pattern": "^[A-Z]" }"""));

    [Fact]
    public void NamePattern_FieldsOfRecordsOnly() =>
        Assert.Equal(["REPL : error ORG001: Line.qty: field name 'qty' does not match ^[A-Z]"],
            Run("""{ "id": "n", "code": "ORG001", "kind": "name-pattern", "target": "field", "pattern": "^[A-Z]", "nodeKind": "record" }"""));

    [Fact]
    public void NamePattern_VerbsParamsAndEnumValues()
    {
        Assert.Equal(["REPL : error ORG001: Order.place(int,int,object): verb name 'place' does not match ^[A-Z]"], Run("""{ "id": "n", "code": "ORG001", "kind": "name-pattern", "target": "verb", "pattern": "^[A-Z]" }"""));
        Assert.Equal(3, Run("""{ "id": "n", "code": "ORG001", "kind": "name-pattern", "target": "param", "pattern": "^[A-Z]" }""").Length);
        Assert.Equal(["REPL : error ORG001: Kind.small: enum-value name 'small' does not match ^[A-Z]"], Run("""{ "id": "n", "code": "ORG001", "kind": "name-pattern", "target": "enum-value", "pattern": "^[A-Z]" }"""));
    }

    [Fact]
    public void RequireAnnotation_WithAWhenClause_AndWildcards()
    {
        Assert.Equal(["REPL : error ORG002: Order.place(int,int,object): requires annotation 'tag:audited'"],
            Run("""{ "id": "a", "code": "ORG002", "kind": "require-annotation", "select": "verbs", "when": "command", "require": "tag:audited" }"""));
        Assert.Empty(Run("""{ "id": "a", "code": "ORG002", "kind": "require-annotation", "select": "verbs", "when": "command", "require": "tag:*", "nodeKind": "record" }"""));
        Assert.Equal(["REPL : error ORG002: user: requires annotation 'tag:audited'", "REPL : error ORG002: Line: requires annotation 'tag:audited'", "REPL : error ORG002: Kind: requires annotation 'tag:audited'"],
            Run("""{ "id": "a", "code": "ORG002", "kind": "require-annotation", "select": "nodes", "require": "tag:audited" }""").OrderByDescending(x => x.Contains("user")).ThenByDescending(x => x.Contains("Line")));
    }

    [Fact]
    public void ForbidType_AndMaxParameters_AndMessageOverride()
    {
        Assert.Equal(["REPL : error ORG003: Order.place(int,int,object) 'c': uses forbidden type 'object'"], Run("""{ "id": "f", "code": "ORG003", "kind": "forbid-type", "types": ["object"] }"""));
        Assert.Equal(["REPL : error ORG004: Order.place(int,int,object): has 3 parameters; at most 2 allowed"], Run("""{ "id": "m", "code": "ORG004", "kind": "max-parameters", "max": 2 }"""));
        Assert.Equal(["REPL : error ORG004: Order.place(int,int,object) is too wide (has 3 parameters; at most 2 allowed)"],
            Run("""{ "id": "m", "code": "ORG004", "kind": "max-parameters", "max": 2, "message": "{where} is too wide ({detail})" }"""));
    }

    [Fact]
    public void ConfigurationErrors_AreAllReportedAtOnce()
    {
        var errors = Assert.Throws<RuleConfigurationException>(() => JsonRules.Parse("""
        { "rules": [
          { "code": "A1", "kind": "name-pattern" },
          { "id": "b", "code": "B1", "kind": "wat" },
          { "id": "c", "code": "C1", "kind": "name-pattern", "target": "nope", "pattern": "(" },
          { "id": "d", "code": "D1", "kind": "max-parameters", "max": -1 },
          { "id": "e", "code": "E1", "kind": "forbid-type" },
          { "id": "f", "code": "F1", "kind": "require-annotation", "select": "verbs" } ] }
        """)).Errors;

        Assert.Equal(7, errors.Count);
        Assert.Contains(errors, e => e.Contains("missing \"id\""));
        Assert.Contains(errors, e => e.Contains("unknown kind 'wat'"));
        Assert.Contains(errors, e => e.Contains("\"target\" must be one of"));
        Assert.Contains(errors, e => e.Contains("not a valid regular expression"));
        Assert.Contains(errors, e => e.Contains("\"max\" must be a non-negative integer"));
        Assert.Contains(errors, e => e.Contains("\"types\" must be a non-empty array"));
        Assert.Contains(errors, e => e.Contains("missing \"require\""));
        Assert.Contains("\"rules\" array", Assert.Throws<RuleConfigurationException>(() => JsonRules.Parse("{}")).Errors.Single());
    }

    [Fact]
    public void JsonRuleCodes_AreSubjectToTheSameHygiene() =>
        Assert.Contains("reserved", Assert.Throws<RuleConfigurationException>(() => RuleSet.Default.With(JsonRules.Parse("""{ "rules": [ { "id": "x", "code": "REPL0500", "kind": "max-parameters", "max": 1 } ] }""").ToArray())).Errors.Single());

    // ---- [Tag] ----

    [Fact]
    public void Tag_BecomesAnAnnotation_AndRoundTripsThroughCodeGeneration()
    {
        var dll = TestCompiler.Compile(_dir, "Tagged", "using REPL.Attributes; namespace T; [Node, Tag(\"audited\"), Tag(\"pii\")] public sealed class C { [Verb, Tag(\"slow\")] public int M() => 1; }");
        var reflected = TestCompiler.Reflect(dll, "T");

        Assert.Equal(new[] { "tag:audited", "tag:pii" }, reflected.NodeByName("C")!.Annotations);
        Assert.Equal(new[] { "tag:slow" }, reflected.NodeByName("C")!.Verbs.Single().Annotations);
        var regenerated = TestCompiler.Compile(_dir, "TaggedRegen", CodeGenerator.Generate(GrammarFromGraphBuilder.Build(reflected), "T").Select(f => (f.Name, f.Content)));
        Assert.Empty(GraphDiff.Compare(reflected, TestCompiler.Reflect(regenerated, "T")));
    }

    // ---- plugins through the CLI ----

    private const string Plugin = """
    using System.Collections.Generic; using System.Linq; using REPL.Core;
    namespace P;
    public sealed class SmallNodes : IRule
    {
        public string Id => "org.small"; public string Description => "at most 2 verbs"; public IReadOnlyList<string> Codes => ["ORG100"];
        public IEnumerable<Violation> Check(RuleContext c) => c.Actual.Nodes.Where(n => n.Verbs.Count > 2).Select(n => new Violation("ORG100", $"{n.Name}: too many verbs ({n.Verbs.Count})"));
    }
    public sealed class Hidden { }
    """;

    private string Subject() => TestCompiler.Compile(_dir, "Big", "using REPL.Attributes; namespace B; [Node] public sealed class Big { [Verb] public int A() => 1; [Verb] public int B() => 1; [Verb] public int C() => 1; }");

    private string PluginDll() => TestCompiler.Compile(_dir, "Plug", [("P.cs", Plugin)], TestCompiler.ToolDll);

    [Fact]
    public void Cli_PluginRule_FailsValidationWithItsOwnCodeAndText()
    {
        var (code, output, error) = ProcessRunner.Dotnet([Repl, "validate", "--assembly", Subject(), "--rules", PluginDll()]);

        Assert.Equal(1, code);
        Assert.Contains("REPL : error ORG100: Big: too many verbs (3)", error);
        Assert.Contains("1 violation(s)", output);
    }

    [Fact]
    public void Cli_DisableSwitchesARuleOff_AndIsPrintedEveryRun()
    {
        var (code, output, _) = ProcessRunner.Dotnet([Repl, "validate", "--assembly", Subject(), "--rules", PluginDll(), "--disable", "ORG100"]);

        Assert.Equal(0, code);
        Assert.Contains("disabled ORG100", output);
        Assert.Contains("10 rules, no violations", output);
    }

    [Fact]
    public void Cli_UnknownDisableCode_IsAnError()
    {
        var (code, _, error) = ProcessRunner.Dotnet([Repl, "validate", "--assembly", Subject(), "--disable", "NOPE"]);

        Assert.Equal(2, code);
        Assert.Contains("REPL : error REPL0902: unknown code 'NOPE' cannot be disabled", error);
    }

    [Fact]
    public void Cli_ListRules_ShowsBuiltInsAndPlugins()
    {
        var (code, output, _) = ProcessRunner.Dotnet([Repl, "validate", "--list-rules", "--rules", PluginDll()]);

        Assert.Equal(0, code);
        Assert.Contains("commands", output);
        Assert.Contains("REPL0100,REPL0101,REPL0102", output);
        Assert.Contains("org.small", output);
    }

    [Fact]
    public void Cli_JsonRuleFile_Works_AndBadFilesExitTwo()
    {
        var good = Path.Combine(_dir, "rules.json");
        File.WriteAllText(good, """{ "rules": [ { "id": "m", "code": "ORG004", "kind": "max-parameters", "max": 0 }, { "id": "v", "code": "ORG005", "kind": "name-pattern", "target": "verb", "pattern": "^[a-z]" } ] }""");
        var (code, _, error) = ProcessRunner.Dotnet([Repl, "validate", "--assembly", Subject(), "--rules", good]);
        Assert.Equal(1, code);
        Assert.Contains("ORG005: Big.A(): verb name 'A' does not match ^[a-z]", error);

        var bad = Path.Combine(_dir, "bad.json");
        File.WriteAllText(bad, """{ "rules": [ { "id": "x", "code": "X1", "kind": "wat" } ] }""");
        Assert.Equal(2, ProcessRunner.Dotnet([Repl, "validate", "--assembly", Subject(), "--rules", bad]).Code);
        Assert.Equal(2, ProcessRunner.Dotnet([Repl, "validate", "--assembly", Subject(), "--rules", Path.Combine(_dir, "missing.json")]).Code);
        Assert.Equal(2, ProcessRunner.Dotnet([Repl, "validate", "--assembly", Subject(), "--rules", Subject()]).Code);
    }
}
