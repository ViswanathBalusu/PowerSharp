// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using static PowerSharp.Tests.RichText.EditFixture;

using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText.Search;

[TestClass]
[Requirement("FR-TXT-300")]
public sealed class TextHighlighterTests
{
    private const string Yellow = "<a:highlight><a:srgbClr val=\"FFFF00\"/></a:highlight>";

    [TestMethod]
    public void ExactlyTheMatchedCharactersAreHighlightedAcrossRuns()
    {
        using Presentation deck = LoadDeck(P(R("xab", "b=\"1\""), R("cdy")));
        long version = deck.Version;

        Assert.AreEqual(1, deck.HighlightText("abcd", ColorSpec.FromSrgb(255, 255, 0)));

        Assert.AreEqual(
            P(R("x", "b=\"1\""), "<a:r><a:rPr b=\"1\">" + Yellow + "</a:rPr><a:t>ab</a:t></a:r>", "<a:r><a:rPr>" + Yellow + "</a:rPr><a:t>cd</a:t></a:r>", R("y")),
            Write(BodyOf(deck)));
        Assert.AreEqual(version + 1, deck.Version);

        Assert.AreEqual(1, BodyOf(deck).HighlightText("abcd", null));

        Assert.IsFalse(Write(BodyOf(deck)).Contains("highlight", System.StringComparison.Ordinal));
    }
}
