// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Import.Markdown.Parsing;
using PowerSharp.Import.Markdown.Tests.Conformance;
using PowerSharp.Testing;

namespace PowerSharp.Import.Markdown.Tests.Parsing;

// The generated WHATWG named character reference table (tools/HtmlEntitiesGen) and the reference reading of
// CommonMark 0.31.2 section 2.5 built on it.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-060")]
public sealed class HtmlEntitiesTests
{
    [TestMethod]
    public void Table_HasEveryNameOfTheStandard_SortedOrdinallyWithoutDuplicates()
    {
        Assert.AreEqual(2231, HtmlEntities.Count);
        int withSemicolon = 0;
        string? previous = null;
        for (int i = 0; i < HtmlEntities.Count; i++)
        {
            string name = HtmlEntities.GetName(i).ToString();
            if (previous is not null)
            {
                Assert.IsLessThan(0, string.CompareOrdinal(previous, name), $"{previous} must sort before {name}");
            }

            if (name.EndsWith(';'))
            {
                withSemicolon++;
            }
            else
            {
                // Every legacy name without a semicolon also exists with one, with the same characters.
                Assert.IsTrue(HtmlEntities.TryGetValue(name + ";", out ReadOnlySpan<char> withValue), name);
                Assert.IsTrue(HtmlEntities.TryGetValue(name, out ReadOnlySpan<char> legacyValue), name);
                Assert.AreEqual(withValue.ToString(), legacyValue.ToString(), name);
            }

            Assert.IsTrue(HtmlEntities.TryGetValue(name, out ReadOnlySpan<char> value), name);
            Assert.IsTrue(value.Length is >= 1 and <= 4, name);
            previous = name;
        }

        Assert.AreEqual(2125, withSemicolon);
    }

    [TestMethod]
    [DataRow("amp;", "&")]
    [DataRow("AElig;", "Æ")]
    [DataRow("AElig", "Æ")]
    [DataRow("nbsp;", "\u00A0")]
    [DataRow("ngE;", "\u2267\u0338")]
    [DataRow("Dcaron;", "Ď")]
    [DataRow("HilbertSpace;", "ℋ")]
    [DataRow("CounterClockwiseContourIntegral;", "∳")]
    [DataRow("Afr;", "\U0001D504")]
    [DataRow("zwnj;", "\u200C")]
    public void TryGetValue_KnownName_GivesTheCharacters(string name, string expected)
    {
        Assert.IsTrue(HtmlEntities.TryGetValue(name, out ReadOnlySpan<char> value));
        Assert.AreEqual(expected, value.ToString());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("amp")]
    [DataRow("AMP;x")]
    [DataRow("Amp;")]
    [DataRow("MadeUpEntity;")]
    [DataRow("ThisNameIsLongerThanAnyNameOfTheTable;")]
    public void TryGetValue_UnknownName_IsNotFound(string name)
    {
        bool found = HtmlEntities.TryGetValue(name, out _);

        Assert.AreEqual(name == "amp", found);
    }

    [TestMethod]
    [DataRow("&copy;", "©", 6)]
    [DataRow("&#35;", "#", 5)]
    [DataRow("&#X22;", "\"", 6)]
    [DataRow("&#0;", "\uFFFD", 4)]
    [DataRow("&#xD800;", "\uFFFD", 8)]
    [DataRow("&#1114112;", "\uFFFD", 10)]
    [DataRow("&#128512;", "\U0001F600", 9)]
    public void TryReadReference_ValidReference_ResolvesIt(string text, string expected, int length)
    {
        Assert.IsTrue(CharacterReferences.TryReadReference(text, 0, out string resolved, out int read));
        Assert.AreEqual(expected, resolved);
        Assert.AreEqual(length, read);
    }

    [TestMethod]
    [DataRow("&copy")]
    [DataRow("&AElig")]
    [DataRow("&#;")]
    [DataRow("&#x;")]
    [DataRow("&#12345678;")]
    [DataRow("&#abcdef0;")]
    [DataRow("&x;")]
    [DataRow("&MadeUpEntity;")]
    public void TryReadReference_NotAReference_IsLeftAlone(string text)
    {
        Assert.IsFalse(CharacterReferences.TryReadReference(text, 0, out _, out _));
    }

    [TestMethod]
    public void Parse_LegacyNameWithoutSemicolon_StaysText()
    {
        // CommonMark recognizes only names with the semicolon, although HTML also knows "&copy" and "&AElig".
        Assert.AreEqual("<p>&amp;copy &amp;AElig ©</p>\n", CommonMarkSpecExamplesTests.RenderCommonMark("&copy &AElig &copy;"));
    }

    [TestMethod]
    public void TryGetNamed_NameWithoutSemicolon_LooksUpTheSemicolonForm()
    {
        Assert.IsTrue(CharacterReferences.TryGetNamed("ouml", out string value));
        Assert.AreEqual("ö", value);
        Assert.IsFalse(CharacterReferences.TryGetNamed("ouml;", out _));
        Assert.IsFalse(CharacterReferences.TryGetNamed(string.Empty, out _));
    }
}
