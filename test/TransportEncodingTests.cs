using System.Text;
using REPL.Core;

namespace REPL.Tests;

/// <summary>The byte and charset layer of the encoding language: base64, base64url, hex, percent, and UTF-8/16/ASCII/Latin-1 payloads.</summary>
public sealed class TransportEncodingTests
{
    private static string Canon(string spec) => EncodingSpec.Parse(spec).ToString();

    [Theory]
    [InlineData("base64", "base64")]
    [InlineData("base64(bytes)", "base64")]
    [InlineData("base64( bytes )", "base64")]
    [InlineData("base64url", "base64url")]
    [InlineData("hex", "hex")]
    [InlineData("percent", "percent")]
    [InlineData("base64(json)", "base64(json)")]
    [InlineData("base64(text,charset=utf8)", "base64(text)")]
    [InlineData("base64( text , charset = utf16 )", "base64(text,charset=utf16)")]
    [InlineData("hex(text,charset=utf16be)", "hex(text,charset=utf16be)")]
    [InlineData("percent(text)", "percent(text)")]
    [InlineData("base64(list(code),charset=latin1)", "base64(list(code),charset=latin1)")]
    [InlineData("list(base64)", "list(base64)")]
    [InlineData("map(code,base64url)", "map(code,base64url)")]
    public void TransportSpecs_HaveOneCanonicalSpelling(string written, string canonical)
    {
        Assert.Equal(canonical, Canon(written));
        Assert.Equal(canonical, Canon(canonical));
    }

    [Theory]
    [InlineData("bytes", "bytes is only valid inside a transport")]
    [InlineData("base64(bytes,charset=utf16)", "a charset applies only to a text payload")]
    [InlineData("base64(text,charset=klingon)", "charset 'klingon' must be utf8, utf16, utf16be, ascii or latin1")]
    [InlineData("base64(code,text)", "base64 takes an optional payload spec and charset")]
    [InlineData("hex(text,sep=';')", "hex takes an optional payload spec and charset")]
    [InlineData("list(code,charset=utf8)", "list needs one item spec")]
    [InlineData("map(code,int,charset=utf8)", "map needs a key spec and a value spec")]
    [InlineData("base64(nonsense)", "unknown encoding 'nonsense'")]
    public void BadTransportSpecs_AreRejectedWithAReason(string spec, string expected) =>
        Assert.Contains(expected, Assert.Throws<EncodingException>(() => EncodingSpec.Parse(spec)).Message);

    // ---- known answers (RFC 4648 section 10, and friends) ----

    [Theory]
    [InlineData("", "")]
    [InlineData("f", "Zg==")]
    [InlineData("fo", "Zm8=")]
    [InlineData("foo", "Zm9v")]
    [InlineData("foob", "Zm9vYg==")]
    [InlineData("fooba", "Zm9vYmE=")]
    [InlineData("foobar", "Zm9vYmFy")]
    public void Base64_MatchesTheRfcVectors(string text, string encoded)
    {
        Assert.Equal(encoded, Encodings.EncodeBytes("base64", Encoding.ASCII.GetBytes(text)));
        Assert.Equal(text, Encoding.ASCII.GetString(Encodings.DecodeBytes("base64", encoded)));
    }

    [Fact]
    public void OtherTransports_MatchKnownAnswers()
    {
        var data = new byte[] { 0xfb, 0xff, 0xde, 0xad };

        Assert.Equal("-__erQ", Encodings.EncodeBytes("base64url", data));
        Assert.Equal("+//erQ==", Encodings.EncodeBytes("base64", data));
        Assert.Equal("fbffdead", Encodings.EncodeBytes("hex", data));
        Assert.Equal("%FB%FF%DE%AD", Encodings.EncodeBytes("percent", data));
        Assert.Equal("a%20b%2F%C3%A9~", Encodings.EncodeText("percent(text)", "a b/é~"));
        Assert.Equal(data, Encodings.DecodeBytes("hex", "FBFFDEAD"));
        Assert.Equal(data, Encodings.DecodeBytes("base64url", "-__erQ"));
    }

    [Fact]
    public void TextPayloads_AreEncodedWithTheirCharset()
    {
        Assert.Equal("aMOp", Encodings.EncodeText("base64(text)", "hé"));
        Assert.Equal("aADpAA==", Encodings.EncodeText("base64(text,charset=utf16)", "hé"));
        Assert.Equal("AGgA6Q==", Encodings.EncodeText("base64(text,charset=utf16be)", "hé"));
        Assert.Equal("aOk=", Encodings.EncodeText("base64(text,charset=latin1)", "hé"));
        Assert.Equal("hé", Encodings.DecodeText("base64(text,charset=latin1)", "aOk="));
    }

    // ---- strictness ----

    [Theory]
    [InlineData("base64", "Zm9vYg", "multiple of 4")]
    [InlineData("base64", "Zm9v!A==", "is not valid base64")]
    [InlineData("base64", "Zm9v Zm9v", "is not valid base64")]
    [InlineData("base64", "Zg=a", "is not valid base64")]
    [InlineData("base64url", "Zm9v+A", "is not valid base64url")]
    [InlineData("base64url", "Zg==", "no padding")]
    [InlineData("base64url", "Z", "is not valid base64url")]
    [InlineData("hex", "abc", "pairs of hex digits")]
    [InlineData("hex", "zz", "pairs of hex digits")]
    [InlineData("percent", "a%2", "followed by two hex digits")]
    [InlineData("percent", "%zz", "followed by two hex digits")]
    [InlineData("percent", "café", "is not ASCII")]
    public void Decoding_IsStrict_AndSaysWhatIsWrong(string spec, string text, string expected) =>
        Assert.Contains(expected, Assert.Single(Encodings.Validate(EncodingSpec.Parse(spec), text)));

    [Fact]
    public void Charsets_AreStrict_InvalidBytesAreErrorsNotReplacementCharacters()
    {
        var invalidUtf8 = Encodings.EncodeBytes("base64", [0xC3, 0x28]);
        var highByte = Encodings.EncodeBytes("base64", [0x68, 0xE9]);
        var oddUtf16 = Encodings.EncodeBytes("base64", [0x68]);

        Assert.Equal(new[] { "the bytes are not valid utf8 text" }, Encodings.Validate(EncodingSpec.Parse("base64(text)"), invalidUtf8));
        Assert.Equal(new[] { "the bytes are not valid ascii text" }, Encodings.Validate(EncodingSpec.Parse("base64(text,charset=ascii)"), highByte));
        Assert.Empty(Encodings.Validate(EncodingSpec.Parse("base64(text,charset=latin1)"), highByte));
        Assert.Equal(new[] { "the bytes are not valid utf16 text" }, Encodings.Validate(EncodingSpec.Parse("base64(text,charset=utf16)"), oddUtf16));
        Assert.Contains("cannot be represented in ascii", Assert.Throws<EncodingException>(() => Encodings.EncodeText("base64(text,charset=ascii)", "é")).Message);
        Assert.Contains("cannot be represented in utf8", Assert.Throws<EncodingException>(() => Encodings.EncodeText("base64(text)", "\ud800")).Message);
    }

    // ---- round trips ----

    [Fact]
    public void EveryTransport_RoundTripsRandomBytes()
    {
        var random = new Random(20261206);
        var specs = new[] { "base64", "base64url", "hex", "percent" };

        Enumerable.Range(0, 300).ToList().ForEach(_ =>
        {
            var data = new byte[random.Next(0, 70)];
            random.NextBytes(data);
            specs.ToList().ForEach(spec =>
            {
                var text = Encodings.EncodeBytes(spec, data);
                Assert.Equal(data, Encodings.DecodeBytes(spec, text));
                Assert.Empty(Encodings.Validate(EncodingSpec.Parse(spec), text));
            });
        });
    }

    [Fact]
    public void EveryCharset_RoundTripsRandomText_ThroughEveryTransport()
    {
        var random = new Random(20261207);
        string Text(int maxCodePoint) => string.Concat(Enumerable.Range(0, random.Next(0, 20)).Select(_ =>
        {
            var cp = random.Next(1, maxCodePoint);
            return cp is >= 0xD800 and <= 0xDFFF ? "x" : char.ConvertFromUtf32(cp);
        }));
        var cases = new[] { ("utf8", 0x10FFFF), ("utf16", 0x10FFFF), ("utf16be", 0x10FFFF), ("latin1", 0xFF), ("ascii", 0x7F) };

        Enumerable.Range(0, 100).ToList().ForEach(_ => cases.ToList().ForEach(c =>
            new[] { "base64", "base64url", "hex", "percent" }.ToList().ForEach(transport =>
            {
                var spec = $"{transport}(text,charset={c.Item1})";
                var text = Text(c.Item2);
                Assert.Equal(text, Encodings.DecodeText(spec, Encodings.EncodeText(spec, text)));
            })));
    }

    // ---- nesting and validation of the payload ----

    [Fact]
    public void PayloadsAreValidatedByTheirInnerSpec()
    {
        Assert.Empty(Encodings.Validate(EncodingSpec.Parse("base64(json)"), Encodings.EncodeText("base64", """{"a":[1,2]}""")));
        Assert.Equal(new[] { "'{nope' is not a valid json" }, Encodings.Validate(EncodingSpec.Parse("base64(json)"), Encodings.EncodeText("base64", "{nope")));
        Assert.Equal(new[] { "'b b' is not a valid code" }, Encodings.Validate(EncodingSpec.Parse("hex(list(code))"), Encodings.EncodeText("hex", "A1;b b")));
        Assert.Empty(Encodings.Validate(EncodingSpec.Parse("hex(list(code))"), Encodings.EncodeText("hex", "A1;B2")));
    }

    [Fact]
    public void Transports_NestInsideListsAndMaps()
    {
        var spec = EncodingSpec.Parse("list(base64(text))");
        var items = new[] { "one; two", @"back\slash", "ü" };
        var encoded = Encodings.EncodeList("list(base64(text))", items.Select(i => Encodings.EncodeText("base64(text)", i)));

        Assert.DoesNotContain(@"\", encoded);
        Assert.Equal(items, Encodings.DecodeList("list(base64(text))", encoded).Select(i => Encodings.DecodeText("base64(text)", i)));
        Assert.Empty(Encodings.Validate(spec, encoded));
        Assert.Equal(new[] { "'!!' is not valid base64: use the standard alphabet A-Z a-z 0-9 + / with = padding to a multiple of 4" },
            Encodings.Validate(spec, encoded + ";!!"));
        Assert.Empty(Encodings.Validate(EncodingSpec.Parse("map(code,base64url)"), "a=" + Encodings.EncodeBytes("base64url", [1, 2, 3]) + ";b=-__erQ"));
    }

    [Fact]
    public void Decode_NestsTheValueShape()
    {
        var value = Encodings.Decode(EncodingSpec.Parse("base64(list(int,sep=','))"), Encodings.EncodeText("base64", "1,2,3"));

        var items = Assert.IsType<EncodedValue.Items>(Assert.IsType<EncodedValue.Wrapped>(value).Inner);
        Assert.Equal(3, items.Values.Count);
        Assert.IsType<EncodedValue.Binary>(Encodings.Decode(EncodingSpec.Parse("hex"), "00ff"));
    }

    // ---- graph, rules, generation, forms ----

    [Fact]
    public void Annotations_AreCanonical_AndBadOnesAreFlagged()
    {
        var graph = GrammarGraphBuilder.Build(GrammaticalFile.Deserialize("""{ "nouns": ["A"], "verbs": [ { "name": "V", "on": "A", "annotations": ["encoding:x=base64( text , charset = utf16 )"], "inputs": [ { "name": "x", "type": "string" } ] } ] }"""));
        Assert.Equal("encoding:x=base64(text,charset=utf16)", graph.NodeByName("A")!.Verbs.Single().Annotations.Single());

        var bad = new TypeGraphBuilder().AddNode("A").AddVerb("A", new TypeGraphVerb("V", [new TypeGraphParam("x", "string", TypeGraphRole.Input)], null, annotations: ["encoding:x=base64(bytes,charset=utf16)"])).Build();
        Assert.Contains(RuleEngine.Run(bad), v => v.Code == "REPL0304" && v.Message.Contains("a charset applies only to a text payload"));
    }

    [Fact]
    public void FormsRejectMalformedTransportText_AndAcceptTheRightOne()
    {
        var output = new StringWriter();
        var forms = new FormRunner(new PlainPrompter(new StringReader("not base64!\naGk=\n"), output), new FormContext(new TypeGraphBuilder().Build(), typeof(int).Assembly));

        var result = forms.Read(typeof(string), "payload", encoding: "base64(text)");

        Assert.Equal("aGk=", result.Value);
        Assert.Contains("is not valid base64", output.ToString());
        Assert.Equal("hi", Encodings.DecodeText("base64(text)", (string)result.Value!));
    }
}
