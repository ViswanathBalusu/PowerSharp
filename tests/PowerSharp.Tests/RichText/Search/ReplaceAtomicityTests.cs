// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using static PowerSharp.Tests.RichText.EditFixture;

using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText.Search;

[TestClass]
[Requirement("FR-TXT-301")]
public sealed class ReplaceAtomicityTests
{
    [TestMethod]
    public void ATimeoutChangesNothing()
    {
        // The first paragraph matches before the second one times out.
        using Presentation deck = LoadDeck(P(R("aa")) + P(R(new string('a', 40) + "b")));
        var options = new TextSearchOptions { UseRegex = true, RegexTimeout = TimeSpan.FromMilliseconds(50) };

        AssertUnchanged(deck, () => _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => deck.ReplaceText(@"^(a+)+\1$", "x", options)));
    }

    [TestMethod]
    public void MoreMatchesThanTheLimitChangeNothing()
    {
        using Presentation deck = LoadDeck(P(R("a a")) + P(R("a")));
        var options = new TextSearchOptions { MaxMatches = 2 };

        AssertUnchanged(deck, () =>
        {
            Assert.AreEqual(0, deck.ReplaceText("a", "x", options).Replaced);
            Assert.AreEqual(0, deck.HighlightText("a", null, options));
        });
    }

    [TestMethod]
    public void AResultAboveATextLimitChangesNothing()
    {
        using Presentation deck = LoadDeck(P(R("a a")));
        string long1 = new('y', 600_000);

        AssertUnchanged(deck, () => _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => deck.ReplaceText("a", long1)));
    }

    [TestMethod]
    public void AReplacementThatTextCannotHoldChangesNothing()
    {
        using Presentation deck = LoadDeck(P(R("a")));

        AssertUnchanged(deck, () => _ = Assert.ThrowsExactly<ArgumentException>(() => deck.ReplaceText("a", "\u0001")));
    }

    private static void AssertUnchanged(Presentation deck, Action act)
    {
        string before = Write(BodyOf(deck));
        long version = deck.Version;

        act();

        Assert.AreEqual(before, Write(BodyOf(deck)));
        Assert.AreEqual(version, deck.Version);
    }
}
