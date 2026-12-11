// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations.Latex;

/// <summary>Tests of the LaTeX tokenizer (T19.06.01, FR-MTH-110, FR-MTH-121, chapter 19 section 6.3).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-110")]
public sealed class LatexTokenizerTests
{
    private static List<LatexToken> ReadAllMath(string text)
    {
        var tokenizer = new LatexTokenizer(text);
        var tokens = new List<LatexToken>();
        while (true)
        {
            LatexToken token = tokenizer.ReadMath();
            if (token.Kind == LatexTokenKind.EndOfInput)
            {
                return tokens;
            }

            tokens.Add(token);
        }
    }

    [TestMethod]
    public void MathMode_SplitsEveryKindOfToken()
    {
        List<LatexToken> tokens = ReadAllMath(@"\frac{a}^_&$#\,x'~");

        LatexTokenKind[] kinds =
        [
            LatexTokenKind.ControlWord, LatexTokenKind.BeginGroup, LatexTokenKind.Character, LatexTokenKind.EndGroup, LatexTokenKind.Superscript,
            LatexTokenKind.Subscript, LatexTokenKind.AlignmentTab, LatexTokenKind.MathShift, LatexTokenKind.Parameter, LatexTokenKind.ControlSymbol,
            LatexTokenKind.Character, LatexTokenKind.Character, LatexTokenKind.Character,
        ];
        CollectionAssert.AreEqual(kinds, tokens.Select(static token => token.Kind).ToArray());
        Assert.AreEqual(new LatexToken(LatexTokenKind.ControlWord, 0, 5), tokens[0]);
        Assert.AreEqual(new LatexToken(LatexTokenKind.ControlSymbol, 13, 2, ','), tokens[9]);
        Assert.AreEqual('\'', tokens[11].CodePoint);
    }

    [TestMethod]
    public void MathMode_SkipsWhiteSpaceAndComments()
    {
        List<LatexToken> tokens = ReadAllMath(" a % comment \\x {\r\n\t b%\r%\n");

        Assert.HasCount(2, tokens);
        Assert.AreEqual(new LatexToken(LatexTokenKind.Character, 1, 1, 'a'), tokens[0]);
        Assert.AreEqual(new LatexToken(LatexTokenKind.Character, 21, 1, 'b'), tokens[1]);
    }

    [TestMethod]
    public void ControlWord_StopsAtTheFirstNonLetter()
    {
        var tokenizer = new LatexTokenizer(@"\alpha2\beta");
        LatexToken alpha = tokenizer.ReadMath();

        Assert.AreEqual("alpha", tokenizer.NameOf(alpha).ToString());
        Assert.AreEqual('2', tokenizer.ReadMath().CodePoint);
        Assert.AreEqual("beta", tokenizer.NameOf(tokenizer.ReadMath()).ToString());
    }

    [TestMethod]
    [DataRow("\\ ")]
    [DataRow("\\\t")]
    [DataRow("\\\n")]
    public void BackslashBeforeWhiteSpace_IsAControlSpace(string text)
    {
        var tokenizer = new LatexTokenizer(text);
        LatexToken token = tokenizer.ReadMath();

        Assert.IsTrue(token.IsControlSymbol(' '));
        Assert.AreEqual(" ", tokenizer.NameOf(token).ToString());
    }

    [TestMethod]
    public void SurrogatePairs_AreOneCodePoint()
    {
        List<LatexToken> tokens = ReadAllMath("𝑥\\𝔸");

        Assert.AreEqual(new LatexToken(LatexTokenKind.Character, 0, 2, 0x1D465), tokens[0]);
        Assert.AreEqual(new LatexToken(LatexTokenKind.ControlSymbol, 2, 3, 0x1D538), tokens[1]);
    }

    [TestMethod]
    [DataRow("a", 0xD800, "b", 1)]
    [DataRow("a", 0xDC00, "", 1)]
    [DataRow("ab", 0x0001, "", 2)]
    [DataRow("", 0x007F, "", 0)]
    [DataRow("a", '\\', "", 1)]
    public void InvalidInput_FailsWithPsa1901AtItsPosition(string before, int unit, string after, int position)
    {
        // A lone surrogate does not survive the attribute metadata, so the input is assembled here.
        string text = before + (char)unit + after;
        MathParseException error = Assert.Throws<MathParseException>(() => ReadAllMath(text));

        Assert.AreEqual(LatexErrorCodes.Syntax, error.Code);
        Assert.AreEqual(position, error.Position);
        Assert.AreEqual(1, error.Length);
    }

    [TestMethod]
    public void Peek_DoesNotConsume()
    {
        var tokenizer = new LatexTokenizer("  x y");

        LatexToken peeked = tokenizer.PeekMath();
        Assert.AreEqual(0, tokenizer.Position);
        Assert.AreEqual(peeked, tokenizer.PeekMath());
        Assert.AreEqual(peeked, tokenizer.ReadMath());
        Assert.AreEqual(3, tokenizer.Position);
        Assert.AreEqual('y', tokenizer.ReadMath().CodePoint);
        Assert.AreEqual(LatexTokenKind.EndOfInput, tokenizer.ReadMath().Kind);
        Assert.AreEqual(LatexTokenKind.EndOfInput, tokenizer.ReadMath().Kind);
    }

    [TestMethod]
    public void TextMode_KeepsWhiteSpaceRunsAndSkipsSpaceAfterControlWords()
    {
        var tokenizer = new LatexTokenizer("a  \\foo   b %c\n   d");

        Assert.AreEqual('a', tokenizer.ReadText().CodePoint);
        Assert.AreEqual(new LatexToken(LatexTokenKind.Whitespace, 1, 2), tokenizer.ReadText());
        Assert.AreEqual(LatexTokenKind.ControlWord, tokenizer.ReadText().Kind);
        Assert.AreEqual('b', tokenizer.ReadText().CodePoint);
        Assert.AreEqual(LatexTokenKind.Whitespace, tokenizer.ReadText().Kind);
        Assert.AreEqual(new LatexToken(LatexTokenKind.Character, 18, 1, 'd'), tokenizer.ReadText());
        Assert.AreEqual(LatexTokenKind.EndOfInput, tokenizer.ReadText().Kind);
    }

    [TestMethod]
    public void ReadRaw_HonoursBracesAndEscapes()
    {
        var tokenizer = new LatexTokenizer(@"{a{b}\}c}x");
        _ = tokenizer.ReadMath();

        (int start, string value) = tokenizer.ReadRaw('}');

        Assert.AreEqual(1, start);
        Assert.AreEqual(@"a{b}\}c", value);
        Assert.AreEqual('x', tokenizer.ReadMath().CodePoint);
    }

    [TestMethod]
    [DataRow("[a{]", ']', 4)]
    [DataRow("[a}]", ']', 2)]
    public void ReadRaw_FailsOnUnbalancedInput(string text, char close, int position)
    {
        var tokenizer = new LatexTokenizer(text);
        _ = tokenizer.ReadMath();

        MathParseException error = Assert.Throws<MathParseException>(() => tokenizer.ReadRaw(close));

        Assert.AreEqual(position, error.Position);
    }

    [TestMethod]
    [DataRow("x", "'x'")]
    [DataRow(" ", "U+0020")]
    [DataRow(" ", "U+00A0")]
    [DataRow("​", "U+200B")]
    [DataRow("𝑥", "'𝑥'")]
    public void DescribeCodePoint_QuotesVisibleCharacters(string character, string expected)
    {
        Assert.AreEqual(expected, LatexTokenizer.DescribeCodePoint(char.ConvertToUtf32(character, 0)));
    }
}
