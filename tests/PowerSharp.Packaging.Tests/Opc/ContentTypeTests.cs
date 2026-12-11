// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Packaging.Opc;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Opc;

/// <summary>
/// Media-type parsing and comparison of <see cref="ContentType"/> (T06.02.04, FR-PKG-135). The expected values come from the grammar of
/// RFC 9110 section 8.3.1 and section 5.6, not from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-135")]
public sealed class ContentTypeTests
{
    private static ContentType Parse(string text)
    {
        Assert.IsTrue(ContentType.TryParse(text, out ContentType parsed), "Expected a media type: " + text);
        return parsed;
    }

    [TestMethod]
    public void TryParse_TypeAndSubtype_HasNoParameters()
    {
        ContentType parsed = Parse("image/png");

        Assert.AreEqual("image", parsed.Type);
        Assert.AreEqual("png", parsed.Subtype);
        Assert.IsEmpty(parsed.Parameters);
        Assert.AreEqual("image/png", parsed.Original);
    }

    [TestMethod]
    public void TryParse_Parameter_IsKeptWithItsNameAsRead()
    {
        ContentType parsed = Parse("text/plain; Charset=utf-8");

        Assert.HasCount(1, parsed.Parameters);
        Assert.AreEqual("Charset", parsed.Parameters[0].Key);
        Assert.AreEqual("utf-8", parsed.Parameters[0].Value);
    }

    [TestMethod]
    public void TryParse_QuotedStringValue_IsUnquotedAndUnescaped()
    {
        ContentType parsed = Parse("text/plain;a=\"x \\\"y\\\" ; z\";b=c");

        Assert.HasCount(2, parsed.Parameters);
        Assert.AreEqual("x \"y\" ; z", parsed.Parameters[0].Value);
        Assert.AreEqual("c", parsed.Parameters[1].Value);
    }

    [TestMethod]
    public void TryParse_WhitespaceAroundSemicolonsAndTheText_IsAccepted()
    {
        ContentType parsed = Parse(" \tapplication/xml \t;  a=b\t; c=d ;  ");

        Assert.AreEqual("application", parsed.Type);
        Assert.AreEqual("xml", parsed.Subtype);
        Assert.HasCount(2, parsed.Parameters);
        Assert.AreEqual(" \tapplication/xml \t;  a=b\t; c=d ;  ", parsed.Original, "The text is kept as it was read.");
    }

    [TestMethod]
    public void TryParse_EmptyParameterBetweenSemicolons_IsSkipped()
    {
        ContentType parsed = Parse("a/b;;c=d");

        Assert.HasCount(1, parsed.Parameters);
        Assert.AreEqual("c", parsed.Parameters[0].Key);
    }

    [TestMethod]
    public void TryParse_StructuredSuffixAndDots_AreTokens()
    {
        ContentType parsed = Parse("application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml");

        Assert.AreEqual("vnd.openxmlformats-officedocument.presentationml.presentation.main+xml", parsed.Subtype);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("image")]
    [DataRow("/png")]
    [DataRow("image/")]
    [DataRow("image/png/x")]
    [DataRow("image/pn g")]
    [DataRow("ima ge/png")]
    [DataRow("image/png;x")]
    [DataRow("image/png; =v")]
    [DataRow("image/png; a=")]
    [DataRow("image/png; a=\"unterminated")]
    [DataRow("image/png; a=\"x\\")]
    [DataRow("image/png; a=b c")]
    [DataRow("image/png; a=\"d\"e")]
    [DataRow("image/png; a b=c")]
    [DataRow("image/png; a=\u0001")]
    [DataRow("image/péng")]
    [DataRow("image/png, text/plain")]
    public void TryParse_NotAMediaType_Fails(string text)
    {
        Assert.IsFalse(ContentType.TryParse(text, out ContentType parsed));
        Assert.AreEqual(default, parsed);
    }

    [TestMethod]
    public void TryParse_MoreThanSixtyFourParameters_Fails()
    {
        string within = "a/b" + string.Concat(Enumerable.Range(0, 64).Select(static i => ";p" + i + "=v"));
        string beyond = within + ";q=v";

        Assert.IsTrue(ContentType.TryParse(within, out _));
        Assert.IsFalse(ContentType.TryParse(beyond, out _));
    }

    [TestMethod]
    public void Equals_TypeSubtypeAndParameterNames_IgnoreAsciiCase()
    {
        ContentType left = Parse("Image/PNG; Charset=x");
        ContentType right = Parse("image/png;charset=x");

        Assert.AreEqual(left, right);
        Assert.AreEqual(left.GetHashCode(), right.GetHashCode());
        Assert.IsTrue(left == right);
    }

    [TestMethod]
    public void Equals_ParameterValues_AreCompared_ExactlyAndInOrder()
    {
        Assert.AreNotEqual(Parse("a/b;c=d"), Parse("a/b;c=D"));
        Assert.AreNotEqual(Parse("a/b;c=d"), Parse("a/b"));
        Assert.AreNotEqual(Parse("a/b;c=d"), Parse("a/b;c=d;e=f"));
        Assert.AreNotEqual(Parse("a/b;c=d"), Parse("a/b;e=d"));
        Assert.AreNotEqual(Parse("a/b"), Parse("a/c"));
        Assert.IsTrue(Parse("a/b;c=d") != Parse("a/b;c=e"));
    }

    [TestMethod]
    public void Equals_QuotedAndTokenSpellingOfTheSameValue_AreEqual()
    {
        Assert.AreEqual(Parse("a/b;c=d"), Parse("a/b;c=\"d\""));
    }

    [TestMethod]
    public void Equals_OriginalText_IsNotPartOfTheEquality()
    {
        Assert.AreEqual(Parse("a/b"), Parse(" A/B ;"));
    }

    [TestMethod]
    public void Default_HasNoTypeAndEqualsNoParsedContentType()
    {
        ContentType none = default;

        Assert.AreEqual(string.Empty, none.Original);
        Assert.AreNotEqual(Parse("a/b"), none);
        Assert.AreEqual(default, none);
        Assert.AreEqual(none.GetHashCode(), default(ContentType).GetHashCode());
    }

    [TestMethod]
    public void ToString_IsTheTextThatWasRead()
    {
        Assert.AreEqual("Image/PNG ; a=b", Parse("Image/PNG ; a=b").ToString());
    }
}
