// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Text;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-062")]
[Requirement("FR-DLS-060")]
public sealed class ClusterMapTests
{
    // "office": o, the ligature "ffi", c, e.
    private const string Office = "office";

    // Devanagari KA + VOWEL SIGN I + TA: the vowel sign is drawn left of the consonant, so two glyphs share one cluster.
    private const string Devanagari = "कित";

    // Arabic SEEN, LAM, ALEF, MEEM: the lam-alef pair forms one ligature glyph.
    private const string Arabic = "سلام";

    // "a", GRINNING FACE (a surrogate pair), "b".
    private const string Emoji = "a😀b";

    private static ClusterMap OfficeMap()
    {
        return ClusterMap.Create(Office, 0, [new(0, 1), new(1, 3), new(4, 1), new(5, 1)]);
    }

    private static ClusterMap DevanagariMap()
    {
        // Visual order: the vowel sign glyph, the consonant glyph, then TA.
        return ClusterMap.Create(Devanagari, 0, [new(0, 2), new(0, 2), new(2, 1)]);
    }

    private static ClusterMap ArabicMap()
    {
        // Visual order is right to left: MEEM, the lam-alef ligature, SEEN.
        return ClusterMap.Create(Arabic, 1, [new(3, 1), new(1, 2), new(0, 1)]);
    }

    private static ClusterMap EmojiMap()
    {
        return ClusterMap.Create(Emoji, 0, [new(0, 1), new(1, 2), new(3, 1)]);
    }

    private static void AssertRange(int start, int end, Range actual)
    {
        Assert.AreEqual(new Range(start, end), actual, $"expected {start}..{end} but was {actual}");
    }

    [TestMethod]
    public void Create_LigatureHoldsManyCharactersInOneGlyph()
    {
        ClusterMap map = OfficeMap();

        Assert.AreEqual(4, map.GlyphCount);
        Assert.AreEqual(6, map.TextLength);
        Assert.AreEqual(0, map.BidiLevel);
        Assert.IsFalse(map.IsRightToLeft);
        Assert.AreEqual(new GlyphCluster(1, 3), map.GetCluster(1));
        Assert.AreEqual(4, map.Clusters.Length);
        AssertRange(1, 2, map.GetClusterGlyphRange(1));
    }

    [TestMethod]
    public void Queries_LigatureMapsBothWays()
    {
        ClusterMap map = OfficeMap();

        // Any one character of "ffi" selects the whole ligature glyph.
        AssertRange(1, 2, map.GetGlyphRange(1..2));
        AssertRange(1, 2, map.GetGlyphRange(2..3));
        AssertRange(1, 2, map.GetGlyphRange(3..4));
        AssertRange(0, 2, map.GetGlyphRange(0..2));
        AssertRange(1, 3, map.GetGlyphRange(3..5));
        AssertRange(0, 4, map.GetGlyphRange(0..6));
        AssertRange(3, 4, map.GetGlyphRange(^1..));

        AssertRange(1, 4, map.GetTextRange(1..2));
        AssertRange(0, 4, map.GetTextRange(0..2));
        AssertRange(4, 6, map.GetTextRange(2..4));
        AssertRange(0, 6, map.GetTextRange(..));
        AssertRange(5, 6, map.GetTextRange(^1..));
    }

    [TestMethod]
    public void Create_DecomposedDevanagariClusterIsOneToMany()
    {
        ClusterMap map = DevanagariMap();

        Assert.AreEqual(3, map.GlyphCount);
        AssertRange(0, 2, map.GetClusterGlyphRange(0));
        AssertRange(0, 2, map.GetClusterGlyphRange(1));
        AssertRange(2, 3, map.GetClusterGlyphRange(2));
    }

    [TestMethod]
    public void Queries_DecomposedClusterCannotBeSplit()
    {
        ClusterMap map = DevanagariMap();

        // Asking for the consonant alone or for the vowel sign alone gives both glyphs.
        AssertRange(0, 2, map.GetGlyphRange(0..1));
        AssertRange(0, 2, map.GetGlyphRange(1..2));
        AssertRange(2, 3, map.GetGlyphRange(2..3));
        AssertRange(0, 3, map.GetGlyphRange(..));

        // One glyph of the cluster still stands for the whole cluster text.
        AssertRange(0, 2, map.GetTextRange(0..1));
        AssertRange(0, 2, map.GetTextRange(1..2));
        AssertRange(0, 3, map.GetTextRange(1..3));
    }

    [TestMethod]
    public void Create_ArabicRightToLeftRunDecreases()
    {
        ClusterMap map = ArabicMap();

        Assert.AreEqual(1, map.BidiLevel);
        Assert.IsTrue(map.IsRightToLeft);
        Assert.AreEqual(3, map.GlyphCount);
        Assert.AreEqual(new GlyphCluster(1, 2), map.GetCluster(1));
    }

    [TestMethod]
    public void Queries_ArabicMapsLogicalTextToVisualGlyphs()
    {
        ClusterMap map = ArabicMap();

        AssertRange(2, 3, map.GetGlyphRange(0..1));
        AssertRange(1, 2, map.GetGlyphRange(1..3));
        AssertRange(1, 2, map.GetGlyphRange(2..3));
        AssertRange(0, 1, map.GetGlyphRange(3..4));
        AssertRange(0, 3, map.GetGlyphRange(..));
        AssertRange(1, 3, map.GetGlyphRange(0..2));

        AssertRange(1, 4, map.GetTextRange(0..2));
        AssertRange(0, 1, map.GetTextRange(2..3));
        AssertRange(0, 4, map.GetTextRange(..));
    }

    [TestMethod]
    public void Create_RightToLeftRunRejectsIncreasingClusters()
    {
        Assert.ThrowsExactly<ArgumentException>(() => ClusterMap.Create(Arabic, 1, [new(0, 1), new(1, 2), new(3, 1)]));
        Assert.ThrowsExactly<ArgumentException>(() => ClusterMap.Create(Arabic, 0, [new(3, 1), new(1, 2), new(0, 1)]));
        _ = ClusterMap.Create(Arabic, 2, [new(0, 1), new(1, 2), new(3, 1)]);
        _ = ClusterMap.Create(Arabic, 3, [new(3, 1), new(1, 2), new(0, 1)]);
    }

    [TestMethod]
    public void Create_SurrogatePairEmojiIsOneCluster()
    {
        ClusterMap map = EmojiMap();

        Assert.AreEqual(4, map.TextLength);
        AssertRange(1, 2, map.GetGlyphRange(1..3));
        AssertRange(1, 2, map.GetGlyphRange(2..3));
        AssertRange(1, 3, map.GetTextRange(1..2));
    }

    [TestMethod]
    public void Create_RangeThatSplitsASurrogatePairIsRejected()
    {
        // Each glyph covers one code unit of the pair.
        Assert.ThrowsExactly<ArgumentException>(() => ClusterMap.Create(Emoji, 0, [new(0, 1), new(1, 1), new(2, 1), new(3, 1)]));

        // The end of the first glyph and the start of the second lie inside the pair.
        Assert.ThrowsExactly<ArgumentException>(() => ClusterMap.Create(Emoji, 0, [new(0, 2), new(2, 2)]));

        // Only the start of the second glyph lies inside the pair (the text between is uncovered, but the split is reported).
        Assert.ThrowsExactly<ArgumentException>(() => ClusterMap.Create(Emoji, 0, [new(0, 1), new(2, 2)]));

        // A right-to-left run whose first glyph in text order ends inside the pair.
        Assert.ThrowsExactly<ArgumentException>(() => ClusterMap.Create(Emoji, 1, [new(2, 2), new(0, 2)]));
    }

    [TestMethod]
    public void Create_LoneSurrogatesAreNotSplitPairs()
    {
        _ = ClusterMap.Create("\uD83Dx\uDE00", 0, [new(0, 1), new(1, 1), new(2, 1)]);
        _ = ClusterMap.Create("\uDE00\uD83D", 0, [new(0, 1), new(1, 1)]);
    }

    [TestMethod]
    public void Create_TextLeftUncoveredIsRejected()
    {
        Assert.ThrowsExactly<ArgumentException>(() => ClusterMap.Create("abc", 0, [new(0, 1), new(2, 1)]), "gap in the middle");
        Assert.ThrowsExactly<ArgumentException>(() => ClusterMap.Create("abc", 0, [new(1, 1), new(2, 1)]), "gap at the start");
        Assert.ThrowsExactly<ArgumentException>(() => ClusterMap.Create("abc", 0, [new(0, 1), new(1, 1)]), "gap at the end");
        Assert.ThrowsExactly<ArgumentException>(() => ClusterMap.Create("abc", 1, [new(2, 1), new(0, 1)]), "gap in a right-to-left run");
        Assert.ThrowsExactly<ArgumentException>(() => ClusterMap.Create("abc", 0, []), "text without glyphs");
    }

    [TestMethod]
    public void Create_OverlappingOrOutOfOrderClustersAreRejected()
    {
        Assert.ThrowsExactly<ArgumentException>(() => ClusterMap.Create("abc", 0, [new(0, 2), new(1, 2)]), "overlap");
        Assert.ThrowsExactly<ArgumentException>(() => ClusterMap.Create("abc", 0, [new(0, 3), new(1, 1)]), "nested");
        Assert.ThrowsExactly<ArgumentException>(() => ClusterMap.Create("abc", 0, [new(0, 1), new(2, 1), new(1, 1)]), "out of order");
        Assert.ThrowsExactly<ArgumentException>(() => ClusterMap.Create("abc", 0, [new(0, 1), new(1, 1), new(0, 1), new(2, 1)]), "range repeated later");
        Assert.ThrowsExactly<ArgumentException>(() => ClusterMap.Create("abc", 0, [new(0, 1), new(1, 1), new(2, 1), new(1, 1)]), "range repeated at the end");
    }

    [TestMethod]
    public void Create_RangeOutsideTheTextIsRejected()
    {
        foreach (GlyphCluster bad in new GlyphCluster[] { new(-1, 1), new(0, -1), new(3, 1), new(2, 2), new(4, 0), new(int.MaxValue, 1), new(1, int.MaxValue) })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ClusterMap.Create("abc", 0, [new(0, 1), bad, new(2, 1)]), bad.ToString());
        }
    }

    [TestMethod]
    public void Create_BadArgumentsAreRejected()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ClusterMap.Create(null!, 0, []));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ClusterMap.Create("a", -1, [new(0, 1)]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ClusterMap.Create("a", 126, [new(0, 1)]));
        Assert.ThrowsExactly<ArgumentNullException>(() => ClusterMap.ForRun(null!));
        _ = ClusterMap.Create("a", 125, [new(0, 1)]);
    }

    [TestMethod]
    public void Create_EmptyTextWithoutGlyphsIsValid()
    {
        var map = ClusterMap.Create(string.Empty, 0, []);

        Assert.AreEqual(0, map.GlyphCount);
        Assert.AreEqual(0, map.TextLength);
        AssertRange(0, 0, map.GetGlyphRange(..));
        AssertRange(0, 0, map.GetTextRange(..));
    }

    [TestMethod]
    public void Create_GlyphsWithoutTextSitBetweenClusters()
    {
        // "ab" with a hyphen glyph inserted between the two letters and another after the last one.
        var map = ClusterMap.Create("ab", 0, [new(0, 1), new(1, 0), new(1, 1), new(2, 0)]);

        Assert.AreEqual(4, map.GlyphCount);
        AssertRange(1, 2, map.GetClusterGlyphRange(1));

        // A glyph without text is part of a range only when it lies strictly inside it.
        AssertRange(0, 3, map.GetGlyphRange(0..2));
        AssertRange(2, 3, map.GetGlyphRange(1..2));
        AssertRange(0, 1, map.GetGlyphRange(0..1));
        AssertRange(0, 3, map.GetGlyphRange(..));

        // Glyphs with empty ranges give an empty text range at their position.
        AssertRange(1, 1, map.GetTextRange(1..2));
        AssertRange(2, 2, map.GetTextRange(3..4));
        AssertRange(0, 1, map.GetTextRange(0..1));
        AssertRange(0, 2, map.GetTextRange(..));
    }

    [TestMethod]
    public void Create_EmptyGlyphAtTheEdgesAndRepeatsAreValid()
    {
        _ = ClusterMap.Create("ab", 0, [new(0, 0), new(0, 0), new(0, 1), new(1, 1)]);
        _ = ClusterMap.Create("ab", 1, [new(1, 1), new(0, 1), new(0, 0)]);
    }

    [TestMethod]
    public void Queries_EmptyRangesAndBadRangesAreHandled()
    {
        ClusterMap map = OfficeMap();

        AssertRange(0, 0, map.GetGlyphRange(2..2));
        AssertRange(0, 0, map.GetTextRange(2..2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => map.GetGlyphRange(0..7));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => map.GetGlyphRange(4..2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => map.GetTextRange(0..5));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => map.GetTextRange(^6..));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => map.GetCluster(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => map.GetCluster(4));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => map.GetClusterGlyphRange(4));
    }

    [TestMethod]
    public void Create_CopiesTheClusters()
    {
        GlyphCluster[] clusters = [new(0, 1), new(1, 1)];
        var map = ClusterMap.Create("ab", 0, clusters);

        clusters[0] = new GlyphCluster(1, 1);

        Assert.AreEqual(new GlyphCluster(0, 1), map.GetCluster(0));
    }

    [TestMethod]
    public void ForRun_UsesTheSourceTextBidiLevelAndClustersOfTheRun()
    {
        var run = GlyphRun.Create(
            BoxGlyphFontFace.Default,
            12f,
            [30u, 20u, 10u],
            GlyphPositions.FromAdvances([7f, 9f, 7f]),
            new PointF(10f, 20f),
            GlyphOrientation.Horizontal,
            1,
            "ar",
            Arabic,
            [new(3, 1), new(1, 2), new(0, 1)]);

        var map = ClusterMap.ForRun(run);

        Assert.AreEqual(ArabicMap(), map);
        AssertRange(1, 2, map.GetGlyphRange(2..3));
    }

    [TestMethod]
    public void ForRun_RejectsARunWhoseClustersDoNotFormAMap()
    {
        // The run accepts any ranges inside its text; the cluster map insists on a tiling.
        var run = GlyphRun.Create(
            BoxGlyphFontFace.Default,
            12f,
            [1u, 2u],
            GlyphPositions.FromAdvances([7f, 7f]),
            default,
            GlyphOrientation.Horizontal,
            0,
            null,
            "abc",
            [new(0, 1), new(2, 1)]);

        Assert.ThrowsExactly<ArgumentException>(() => ClusterMap.ForRun(run));
    }

    [TestMethod]
    public void Equality_IsStructural()
    {
        ClusterMap first = OfficeMap();
        var same = ClusterMap.Create(new string(Office.ToCharArray()), 0, [new(0, 1), new(1, 3), new(4, 1), new(5, 1)]);

        Assert.IsTrue(first.Equals(same));
        Assert.IsTrue(first == same);
        Assert.IsFalse(first != same);
        Assert.IsTrue(first.Equals((object)same));
        Assert.AreEqual(first.GetHashCode(), same.GetHashCode());

        Assert.AreNotEqual(first, ClusterMap.Create(Office, 2, [new(0, 1), new(1, 3), new(4, 1), new(5, 1)]));
        Assert.AreNotEqual(first, ClusterMap.Create(Office, 0, [new(0, 1), new(1, 3), new(4, 2)]));
        Assert.AreNotEqual(first, ClusterMap.Create("offices", 0, [new(0, 1), new(1, 3), new(4, 1), new(5, 1), new(6, 1)]));
        Assert.IsFalse(first.Equals(null));
        Assert.IsFalse(first.Equals((object)"x"));
        Assert.IsFalse(first == null);
        Assert.IsTrue((ClusterMap?)null == null);
    }

    [TestMethod]
    public void ToString_UsesTheInvariantCulture()
    {
        TestGlobalization.RequireCultureData();
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ar-SA");

            Assert.AreEqual("ClusterMap(3 glyphs, 4 chars, level 1)", ArabicMap().ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [TestMethod]
    [Requirement("IR-DLS-001")]
    public void Type_IsImmutable()
    {
        ImmutabilityAssert.IsImmutable(typeof(ClusterMap));
    }
}
