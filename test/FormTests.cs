using REPL.Core;
using REPL.Tests.Forms;

namespace REPL.Tests;

public sealed class FormTests
{
    private static readonly System.Reflection.Assembly Asm = typeof(Person).Assembly;
    private static readonly FormContext Context = new(ReflectionGraphBuilder.Build(Asm, "REPL.Tests.Forms"), Asm);

    private static (FormResult Result, string Output) Run(Type type, params object[] script)
    {
        var term = new ScriptedTerminal(Keys.Script(script));
        var result = new FormRunner(new TerminalPrompter(term), Context).Read(type, "value");
        return (result, term.Output.ToString());
    }

    private static (FormResult Result, string Output) RunPlain(Type type, string input)
    {
        var output = new StringWriter();
        var result = new FormRunner(new PlainPrompter(new StringReader(input), output), Context).Read(type, "value");
        return (result, output.ToString());
    }

    [Theory]
    [InlineData(typeof(int), "42", 42)]
    [InlineData(typeof(double), "2.5", 2.5)]
    [InlineData(typeof(bool), "true", true)]
    [InlineData(typeof(string), "hi there", "hi there")]
    [InlineData(typeof(Color), "green", Color.Green)]
    [InlineData(typeof(Perm), "Read, Exec", Perm.Read | Perm.Exec)]
    [InlineData(typeof(Perm), "Read|Write", Perm.Read | Perm.Write)]
    public void Parser_AcceptsValidText(Type type, string text, object expected)
    {
        Assert.True(ValueParser.TryParse(type, text, out var value, out _));
        Assert.Equal(expected, value);
    }

    [Fact]
    public void Parser_Guid_DateTime_Uri_Nullable()
    {
        Assert.True(ValueParser.TryParse(typeof(Guid), "d3b07384-d9a1-4c1f-8f5e-0a7b7d6c1e11", out var g, out _));
        Assert.True(ValueParser.TryParse(typeof(DateTime), "2026-12-05", out var d, out _));
        Assert.Equal(new DateTime(2026, 12, 5), d);
        Assert.True(ValueParser.TryParse(typeof(Uri), "https://example.com/x", out _, out _));
        Assert.True(ValueParser.TryParse(typeof(int?), "", out var none, out _));
        Assert.Null(none);
        Assert.True(ValueParser.TryParse(typeof(int?), "7", out var seven, out _));
        Assert.Equal(7, seven);
        Assert.NotNull(g);
    }

    [Theory]
    [InlineData(typeof(int), "abc", "'abc' is not a valid int")]
    [InlineData(typeof(bool), "maybe", "is not a valid bool")]
    [InlineData(typeof(Color), "pink", "'pink' is not a Color; choose from Red, Green, Blue")]
    [InlineData(typeof(Color), "Red,Green", "is not a valid Color")]
    [InlineData(typeof(Perm), "Read,Nope", "'Nope' is not a Perm")]
    public void Parser_RejectsInvalidText_WithAReadableReason(Type type, string text, string expected)
    {
        Assert.False(ValueParser.TryParse(type, text, out _, out var error));
        Assert.Contains(expected, error);
    }

    [Fact]
    public void Scalar_RePromptsUntilValid()
    {
        var (result, output) = Run(typeof(int), "x", Keys.Enter, "12", Keys.Enter);

        Assert.True(result.Ok);
        Assert.Equal(12, result.Value);
        Assert.Contains("'x' is not a valid int", output);
    }

    [Fact]
    public void EndOfInput_CancelsTheForm()
    {
        var (result, _) = Run(typeof(int), Keys.Ctrl(ConsoleKey.D));

        Assert.False(result.Ok);
    }

    [Fact]
    public void Bool_And_Enum_UseMenus()
    {
        Assert.Equal(false, Run(typeof(bool), Keys.Down, Keys.Enter).Result.Value);
        Assert.Equal(Color.Blue, Run(typeof(Color), "bl", Keys.Enter).Result.Value);
        Assert.False(Run(typeof(Color), Keys.Esc).Result.Ok);
    }

    [Fact]
    public void FlagsEnum_IsAMultiSelect()
    {
        var (result, _) = Run(typeof(Perm), Keys.Down, Keys.Space, Keys.Down, Keys.Down, Keys.Space, Keys.Enter);

        Assert.Equal(Perm.Read | Perm.Exec, result.Value);
    }

    [Fact]
    public void Record_ReadsEveryFieldInOrder_ValidatingRegexAndSemantics()
    {
        var (result, output) = Run(typeof(Person),
            "bob", Keys.Enter,                  // fails regex ^[A-Z][a-z]+$
            "Bob", Keys.Enter,
            "12", Keys.Enter,                   // fails IsAdult
            "30", Keys.Enter,
            Keys.Enter,                         // Active: True
            Keys.Down, Keys.Enter,              // Favorite: Green
            Keys.Down, Keys.Space, Keys.Enter,  // Access: Read
            "Paris", Keys.Enter, "75001", Keys.Enter,
            "a", Keys.Enter, "b", Keys.Enter, Keys.Enter,
            "2026-01-02", Keys.Enter);

        var person = Assert.IsType<Person>(result.Value);
        Assert.Equal("Bob", person.Name);
        Assert.Equal(30, person.Age);
        Assert.True(person.Active);
        Assert.Equal(Color.Green, person.Favorite);
        Assert.Equal(Perm.Read, person.Access);
        Assert.Equal(new Address("Paris", 75001), person.Home);
        Assert.Equal(new[] { "a", "b" }, person.Tags);
        Assert.Equal(new DateTime(2026, 1, 2), person.Since);
        Assert.Contains("'bob' does not match ^[A-Z][a-z]+$", output);
        Assert.Contains("'12' failed FormRules.IsAdult", output);
    }

    [Fact]
    public void NullableField_AcceptsBlankAsNone()
    {
        var (result, _) = Run(typeof(Person), "Al", Keys.Enter, "Alan", Keys.Enter, "20", Keys.Enter, Keys.Enter, Keys.Enter, Keys.Down, Keys.Space, Keys.Enter, "X", Keys.Enter, "1", Keys.Enter, Keys.Enter, Keys.Enter);

        Assert.Null(((Person)result.Value!).Since);
    }

    [Fact]
    public void PlainPrompter_DrivesTheSameForm_WithNumberedChoices()
    {
        var (result, output) = RunPlain(typeof(Address), "Rome\n00100\n");

        Assert.Equal(new Address("Rome", 100), result.Value);
        Assert.Contains("City (string): ", output);
        var choice = RunPlain(typeof(Color), "2\n");
        Assert.Equal(Color.Green, choice.Result.Value);
        Assert.Contains("  3) Blue", choice.Output);
    }

    [Fact]
    public void Collection_OfRecords_CancelsWhenAnInnerFormIsCancelled()
    {
        var (result, _) = RunPlain(typeof(Team), "Core\ny\nRome\n0\n");

        Assert.False(result.Ok);
    }

    [Fact]
    public void ComplexCollection_AddsItemsUntilDeclined()
    {
        var (result, _) = RunPlain(typeof(List<Address>), "y\nRome\n10\ny\nOslo\n20\nn\n");

        Assert.Equal(new[] { new Address("Rome", 10), new Address("Oslo", 20) }, (List<Address>)result.Value!);
    }

    [Fact]
    public void UnsupportedTypes_AreReportedAndCancel()
    {
        var (result, output) = RunPlain(typeof(Dictionary<string, int>), "");

        Assert.False(result.Ok);
        Assert.Contains("cannot enter a value of type Dictionary<string,int>", output);
    }

    [Fact]
    public void Formatter_RendersRecordsEnumsAndCollections()
    {
        var person = new Person { Name = "Bob", Age = 30, Favorite = Color.Green, Access = Perm.Read | Perm.Write, Home = new Address("Paris", 75001), Tags = ["a", "b"] };

        Assert.Equal(
            new[] { "Name: Bob", "Age: 30", "Active: False", "Favorite: Green", "Access: Read, Write", "Home:", "  City: Paris", "  Zip: 75001", "Tags:", "  [0] a", "  [1] b", "Since: (none)" },
            ValueFormatter.Lines(person));
        Assert.Equal(new[] { "(empty)" }, ValueFormatter.Lines(new List<int>()));
        Assert.Equal(new[] { "(none)" }, ValueFormatter.Lines(null));
    }

    [Fact]
    public void FlagsEnums_AreAnnotated_AndRejectedWhenNotConsecutiveBits()
    {
        Assert.Contains("flags", ReflectionGraphBuilder.Build(Asm, "REPL.Tests.Forms").NodeByName("Perm")!.Annotations);
        var dir = Directory.CreateTempSubdirectory("repl-flags").FullName;
        try
        {
            var dll = TestCompiler.Compile(dir, "BadFlags", "using System; using REPL.Attributes; namespace F; [Node, Flags] public enum P { None = 0, A = 1, C = 4, All = 5 }");
            var ex = Assert.Throws<GraphBuildException>(() => TestCompiler.Reflect(dll));
            Assert.Equal(2, ex.Errors.Count);
            Assert.Contains("P.C: [Flags] members must be consecutive single bits (expected 2, found 4)", ex.Errors[0]);
        }
        finally { Directory.Delete(dir, true); }
    }

    private sealed class Summarised { public override string ToString() => "Summary(3)"; public int Hidden { get; } = 9; }

    [Fact]
    public void Formatter_UsesAnOwnToString_ButNotARecordsSynthesizedOne()
    {
        Assert.Equal(new[] { "Summary(3)" }, ValueFormatter.Lines(new Summarised()));
        Assert.Equal(new[] { "REPL : error X1: boom" }, ValueFormatter.Lines(new Violation("X1", "boom")));
        Assert.Equal(new[] { "City: Paris", "Zip: 1" }, ValueFormatter.Lines(new Address("Paris", 1)));
        Assert.Equal(new[] { "[0] Summary(3)" }, ValueFormatter.Lines(new[] { new Summarised() }));
    }
}
