using REPL.Core;

namespace REPL.Tests;

public sealed class TypeNamesTests
{
    [Theory]
    [InlineData(typeof(int), "int")]
    [InlineData(typeof(string), "string")]
    [InlineData(typeof(int[]), "int[]")]
    [InlineData(typeof(int?), "int?")]
    [InlineData(typeof(List<string>), "List<string>")]
    [InlineData(typeof(Dictionary<string, int[]>), "Dictionary<string,int[]>")]
    [InlineData(typeof(DateTime), "DateTime")]
    public void NameOf_IsCanonical(Type type, string expected) =>
        Assert.Equal(expected, TypeNames.NameOf(type));

    [Fact]
    public void Identifiers_SplitsCompositeNames() =>
        Assert.Equal(new[] { "Dictionary", "string", "Token" }, TypeNames.Identifiers("Dictionary<string,Token[]>"));
}
