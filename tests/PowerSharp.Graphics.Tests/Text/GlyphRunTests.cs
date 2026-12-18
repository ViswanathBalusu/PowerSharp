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
[Requirement("FR-DLS-060")]
[Requirement("FR-DLS-065")]
[Requirement("FR-DLS-063")]
public sealed class GlyphRunTests
{
    private const string Text = "Hello";

    private static readonly BoxGlyphFontFace s_face = BoxGlyphFontFace.Default;

    private static uint[] Ids()
    {
        return [10u, 11u, 12u, 13u, 14u];
    }

    private static GlyphCluster[] Clusters()
    {
        return [new(0, 1), new(1, 1), new(2, 1), new(3, 1), new(4, 1)];
    }

    private static GlyphPositions Positions()
    {
        return GlyphPositions.Create(
            [7.2f, 7.2f, 7.2f, 7.2f, 7.2f],
            [new PointF(0f, 0f), new PointF(0f, -1f), new PointF(0.5f, 0f), new PointF(0f, 0f), new PointF(0f, 0.25f)]);
    }

    private static GlyphRun Make(
        IFontFaceRef? face = null,
        float emSize = 12f,
        uint[]? glyphIds = null,
        GlyphPositions? positions = null,
        PointF? origin = null,
        GlyphOrientation orientation = GlyphOrientation.Horizontal,
        int bidiLevel = 0,
        string? language = "en-US",
        string text = Text,
        GlyphCluster[]? clusters = null,
        SyntheticStyle style = default)
    {
        return GlyphRun.Create(
            face ?? s_face,
            emSize,
            glyphIds ?? Ids(),
            positions ?? Positions(),
            origin ?? new PointF(72f, 100f),
            orientation,
            bidiLevel,
            language,
            text,
            clusters ?? Clusters(),
            new VerticalGlyphForm[(glyphIds ?? Ids()).Length],
            style);
    }

    [TestMethod]
    public void Create_ValidRunStoresEveryField()
    {
        GlyphRun run = Make(bidiLevel: 1, orientation: GlyphOrientation.Vertical);

        Assert.AreSame(s_face, run.Face);
        Assert.AreEqual(12f, run.EmSize);
        Assert.AreEqual(5, run.GlyphCount);
        CollectionAssert.AreEqual(Ids(), run.GlyphIds.ToArray());
        Assert.AreEqual(14u, run.GetGlyphId(4));
        Assert.AreEqual(new PointF(72f, 100f), run.Origin);
        Assert.AreEqual(GlyphOrientation.Vertical, run.Orientation);
        Assert.AreEqual(1, run.BidiLevel);
        Assert.IsTrue(run.IsRightToLeft);
        Assert.AreEqual("en-US", run.Language);
        Assert.AreEqual(Text, run.SourceText);
        CollectionAssert.AreEqual(Clusters(), run.Clusters.ToArray());
        Assert.AreEqual(new GlyphCluster(3, 1), run.GetCluster(3));
        Assert.AreEqual(5, run.Positions.Count);
        Assert.AreEqual(7.2f, run.Positions.GetAdvance(2));
        Assert.AreEqual(new PointF(0.5f, 0f), run.Positions.GetOffset(2));
    }

    [TestMethod]
    public void Create_EvenBidiLevelIsLeftToRight()
    {
        Assert.IsFalse(Make(bidiLevel: 0).IsRightToLeft);
        Assert.IsFalse(Make(bidiLevel: 2).IsRightToLeft);
        Assert.IsTrue(Make(bidiLevel: 125).IsRightToLeft);
    }

    [TestMethod]
    public void Create_RunWithoutGlyphsIsValid()
    {
        var run = GlyphRun.Create(s_face, 10f, [], GlyphPositions.Empty, default, GlyphOrientation.Horizontal, 0, null, string.Empty, []);

        Assert.AreEqual(0, run.GlyphCount);
        Assert.IsNull(run.Language);
        Assert.AreEqual(string.Empty, run.SourceText);
        Assert.IsTrue(run.Clusters.IsEmpty);
    }

    [TestMethod]
    public void Create_AcceptsLigatureDecompositionAndGlyphWithoutText()
    {
        // "ffi" as one ligature glyph, a cluster of two glyphs for one character, and an inserted glyph without text.
        var run = GlyphRun.Create(
            s_face,
            12f,
            [1u, 2u, 3u, 4u],
            GlyphPositions.FromAdvances([10f, 5f, 5f, 3f]),
            default,
            GlyphOrientation.Horizontal,
            0,
            null,
            "ffie",
            [new(0, 3), new(3, 1), new(3, 1), new(4, 0)]);

        Assert.AreEqual(4, run.GlyphCount);
        Assert.AreEqual(new GlyphCluster(0, 3), run.GetCluster(0));
        Assert.AreEqual(4, run.GetCluster(3).End);
    }

    [TestMethod]
    public void Create_CopiesTheArrays()
    {
        uint[] ids = Ids();
        GlyphCluster[] clusters = Clusters();
        float[] advances = [1f, 2f, 3f, 4f, 5f];
        var offsets = new PointF[5];
        var positions = GlyphPositions.Create(advances, offsets);
        GlyphRun run = Make(glyphIds: ids, clusters: clusters, positions: positions);

        ids[0] = 99u;
        clusters[0] = new GlyphCluster(4, 1);
        advances[0] = 50f;
        offsets[0] = new PointF(9f, 9f);

        Assert.AreEqual(10u, run.GetGlyphId(0));
        Assert.AreEqual(new GlyphCluster(0, 1), run.GetCluster(0));
        Assert.AreEqual(1f, run.Positions.GetAdvance(0));
        Assert.AreEqual(default, run.Positions.GetOffset(0));
    }

    [TestMethod]
    public void Create_MismatchedLengthsAreRejected()
    {
        var shortPositions = GlyphPositions.FromAdvances([1f, 2f, 3f, 4f]);
        var longPositions = GlyphPositions.FromAdvances([1f, 2f, 3f, 4f, 5f, 6f]);

        Assert.ThrowsExactly<ArgumentException>(() => Make(positions: shortPositions));
        Assert.ThrowsExactly<ArgumentException>(() => Make(positions: longPositions));
        Assert.ThrowsExactly<ArgumentException>(() => Make(clusters: Clusters()[..4]));
        Assert.ThrowsExactly<ArgumentException>(() => Make(clusters: [.. Clusters(), new GlyphCluster(0, 1)]));
        Assert.ThrowsExactly<ArgumentException>(() => Make(glyphIds: [1u, 2u, 3u]));
    }

    [TestMethod]
    public void Positions_MismatchedAdvancesAndOffsetsAreRejected()
    {
        Assert.ThrowsExactly<ArgumentException>(() => GlyphPositions.Create([1f, 2f], [new PointF(0f, 0f)]));
        Assert.ThrowsExactly<ArgumentException>(() => GlyphPositions.Create([1f], [new PointF(0f, 0f), new PointF(1f, 1f)]));
    }

    [TestMethod]
    [DataRow(float.NaN)]
    [DataRow(float.PositiveInfinity)]
    [DataRow(float.NegativeInfinity)]
    public void Positions_NonFiniteValuesAreRejected(float bad)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => GlyphPositions.FromAdvances([1f, bad]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => GlyphPositions.Create([1f], [new PointF(bad, 0f)]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => GlyphPositions.Create([1f], [new PointF(0f, bad)]));
    }

    [TestMethod]
    [DataRow(float.NaN)]
    [DataRow(float.PositiveInfinity)]
    [DataRow(float.NegativeInfinity)]
    [DataRow(0f)]
    [DataRow(-0f)]
    [DataRow(-1f)]
    public void Create_InvalidEmSizeIsRejected(float emSize)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Make(emSize: emSize));
    }

    [TestMethod]
    [DataRow(float.NaN, 0f)]
    [DataRow(0f, float.NaN)]
    [DataRow(float.PositiveInfinity, 0f)]
    [DataRow(0f, float.NegativeInfinity)]
    public void Create_NonFiniteOriginIsRejected(float x, float y)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Make(origin: new PointF(x, y)));
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(126)]
    [DataRow(int.MaxValue)]
    [DataRow(int.MinValue)]
    public void Create_InvalidBidiLevelIsRejected(int level)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Make(bidiLevel: level));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(64)]
    [DataRow(125)]
    public void Create_ValidBidiLevelsAreAccepted(int level)
    {
        Assert.AreEqual(level, Make(bidiLevel: level).BidiLevel);
    }

    [TestMethod]
    public void Create_UndefinedOrientationIsRejected()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Make(orientation: (GlyphOrientation)7));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("en_US")]
    [DataRow("e")]
    [DataRow(" en")]
    [DataRow("0409")]
    public void Create_IllFormedLanguageIsRejected(string language)
    {
        Assert.ThrowsExactly<ArgumentException>(() => Make(language: language));
    }

    [TestMethod]
    [DataRow("en")]
    [DataRow("ar-SA")]
    [DataRow("zh-Hant-TW")]
    [DataRow("x-private")]
    public void Create_WellFormedLanguageIsKeptAsGiven(string language)
    {
        Assert.AreEqual(language, Make(language: language).Language);
    }

    [TestMethod]
    public void Create_NullArgumentsAreRejected()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => GlyphRun.Create(null!, 12f, [], GlyphPositions.Empty, default, GlyphOrientation.Horizontal, 0, null, string.Empty, []));
        Assert.ThrowsExactly<ArgumentNullException>(() => GlyphRun.Create(s_face, 12f, [], null!, default, GlyphOrientation.Horizontal, 0, null, string.Empty, []));
        Assert.ThrowsExactly<ArgumentNullException>(() => GlyphRun.Create(s_face, 12f, [], GlyphPositions.Empty, default, GlyphOrientation.Horizontal, 0, null, null!, []));
    }

    [TestMethod]
    public void Create_GlyphIdBeyondTheFaceIsRejected()
    {
        uint[] ids = Ids();
        ids[2] = (uint)BoxGlyphFontFace.GlyphCountValue;

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Make(glyphIds: ids));
        ids[2] = (uint)BoxGlyphFontFace.GlyphCountValue - 1;
        Assert.AreEqual(65535u, Make(glyphIds: ids).GetGlyphId(2));
    }

    [TestMethod]
    public void Create_ClusterOutsideTheSourceTextIsRejected()
    {
        foreach (GlyphCluster bad in new GlyphCluster[] { new(-1, 1), new(0, -1), new(5, 1), new(4, 2), new(6, 0), new(int.MaxValue, 1), new(1, int.MaxValue) })
        {
            GlyphCluster[] clusters = Clusters();
            clusters[3] = bad;
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Make(clusters: clusters), bad.ToString());
        }

        GlyphCluster[] edge = Clusters();
        edge[4] = new GlyphCluster(5, 0);
        edge[3] = new GlyphCluster(0, 5);
        Assert.AreEqual(new GlyphCluster(0, 5), Make(clusters: edge).GetCluster(3));
    }

    [TestMethod]
    public void Indexers_RejectOutOfRangeIndexes()
    {
        GlyphRun run = Make();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => run.GetGlyphId(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => run.GetGlyphId(5));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => run.GetCluster(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => run.GetCluster(5));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => run.Positions.GetAdvance(5));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => run.Positions.GetOffset(-1));
    }

    [TestMethod]
    public void Equality_EqualRunsFromDifferentArraysAndFacesAreEqualWithEqualHashCodes()
    {
        GlyphRun first = Make();
        GlyphRun second = Make(
            face: new BoxGlyphFontFace(),
            glyphIds: [10u, 11u, 12u, 13u, 14u],
            positions: Positions(),
            language: new string("en-US".ToCharArray()),
            text: new string("Hello".ToCharArray()),
            clusters: Clusters());

        Assert.AreNotSame(first, second);
        Assert.AreNotSame(first.Face, second.Face);
        Assert.IsTrue(first.Equals(second));
        Assert.IsTrue(first == second);
        Assert.IsFalse(first != second);
        Assert.IsTrue(first.Equals((object)second));
        Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
        Assert.AreEqual(first.Positions.GetHashCode(), second.Positions.GetHashCode());
    }

    [TestMethod]
    public void Equality_NegativeZeroEqualsZero()
    {
        GlyphRun first = Make(origin: new PointF(0f, 0f), positions: GlyphPositions.Create([0f, 1f, 2f, 3f, 4f], new PointF[5]));
        GlyphRun second = Make(
            origin: new PointF(-0f, -0f),
            positions: GlyphPositions.Create([-0f, 1f, 2f, 3f, 4f], [new PointF(-0f, -0f), default, default, default, default]));

        Assert.AreEqual(first, second);
        Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
        Assert.AreEqual(0, BitConverter.SingleToInt32Bits(second.Origin.X));
        Assert.AreEqual(0, BitConverter.SingleToInt32Bits(second.Positions.GetAdvance(0)));
    }

    [TestMethod]
    public void Equality_EachFieldAloneBreaksEquality()
    {
        GlyphRun baseline = Make();
        uint[] otherIds = Ids();
        otherIds[4] = 15u;
        GlyphCluster[] otherClusters = Clusters();
        otherClusters[0] = new GlyphCluster(0, 2);
        var otherAdvance = GlyphPositions.Create(
            [7.2f, 7.2f, 7.2f, 7.2f, 7.3f],
            [new PointF(0f, 0f), new PointF(0f, -1f), new PointF(0.5f, 0f), new PointF(0f, 0f), new PointF(0f, 0.25f)]);
        var otherOffset = GlyphPositions.Create(
            [7.2f, 7.2f, 7.2f, 7.2f, 7.2f],
            [new PointF(0f, 0f), new PointF(0f, -1f), new PointF(0.5f, 0f), new PointF(0f, 0f), new PointF(0f, 0.5f)]);
        GlyphRun[] others =
        [
            Make(face: new BoxGlyphFontFace("Other Family")),
            Make(face: new BoxGlyphFontFace(weight: 700)),
            Make(emSize: 12.5f),
            Make(glyphIds: otherIds),
            Make(positions: otherAdvance),
            Make(positions: otherOffset),
            Make(origin: new PointF(72f, 101f)),
            Make(origin: new PointF(73f, 100f)),
            Make(orientation: GlyphOrientation.Vertical),
            Make(bidiLevel: 2),
            Make(language: "en-GB"),
            Make(language: null),
            Make(language: "EN-US"),
            Make(text: "hellO"),
            Make(clusters: otherClusters),
            Make(style: new SyntheticStyle(0.02f, 0f)),
            Make(style: new SyntheticStyle(0f, 0.2f)),
        ];

        foreach (GlyphRun other in others)
        {
            Assert.IsFalse(baseline.Equals(other), other.ToString());
            Assert.IsTrue(baseline != other, other.ToString());
        }

        Assert.IsFalse(baseline.Equals(null));
        Assert.IsFalse(baseline.Equals((object)"x"));
        Assert.IsFalse(baseline == null);
        Assert.IsTrue((GlyphRun?)null == null);
    }

    [TestMethod]
    public void SyntheticStyle_DefaultsToNoneAndIsKeptAsGiven()
    {
        Assert.AreEqual(SyntheticStyle.None, Make().SyntheticStyle);
        Assert.IsTrue(Make().SyntheticStyle.IsNone);

        var style = new SyntheticStyle(0.04f, 0.2f);
        GlyphRun run = Make(style: style);

        Assert.AreEqual(0.04f, run.SyntheticStyle.BoldWidth);
        Assert.AreEqual(0.2f, run.SyntheticStyle.ObliqueAngle);
        Assert.AreEqual(style, run.SyntheticStyle);

        // The overloads without a style give a run without one, also when forms are given.
        var forms = new VerticalGlyphForm[5];
        Assert.AreEqual(SyntheticStyle.None, GlyphRun.Create(s_face, 12f, Ids(), Positions(), default, GlyphOrientation.Horizontal, 0, null, Text, Clusters()).SyntheticStyle);
        Assert.AreEqual(SyntheticStyle.None, GlyphRun.Create(s_face, 12f, Ids(), Positions(), default, GlyphOrientation.Horizontal, 0, null, Text, Clusters(), forms).SyntheticStyle);
    }

    [TestMethod]
    public void SyntheticStyle_IsValidatedWithTheRest()
    {
        // A style cannot be built outside its range through its constructor; the run rejects what the constructor of the style rejects.
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Make(style: new SyntheticStyle(-0.01f, 0f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Make(style: new SyntheticStyle(float.NaN, 0f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Make(style: new SyntheticStyle(0f, MathF.PI / 2f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Make(style: new SyntheticStyle(0f, float.PositiveInfinity)));

        // The widest valid style is accepted: an angle just inside the limit and a large width.
        GlyphRun run = Make(style: new SyntheticStyle(1f, MathF.BitDecrement(MathF.PI / 2f)));
        Assert.AreEqual(1f, run.SyntheticStyle.BoldWidth);
        Assert.IsTrue(run.SyntheticStyle.IsOblique);

        // Negative zero is stored as zero, so a run with -0 equals one with 0.
        Assert.AreEqual(Make(), Make(style: new SyntheticStyle(-0f, -0f)));
    }

    [TestMethod]
    public void Equality_TheSyntheticStyleIsPartOfTheRun()
    {
        var style = new SyntheticStyle(0.04f, 0.2f);
        GlyphRun first = Make(style: style);
        GlyphRun second = Make(face: new BoxGlyphFontFace(), style: new SyntheticStyle(0.04f, 0.2f));

        Assert.AreEqual(first, second);
        Assert.AreEqual(first.GetHashCode(), second.GetHashCode());

        GlyphRun[] others =
        [
            Make(),
            Make(style: new SyntheticStyle(0.05f, 0.2f)),
            Make(style: new SyntheticStyle(0.04f, 0.21f)),
            Make(style: new SyntheticStyle(0.04f, -0.2f)),
            Make(style: new SyntheticStyle(0.04f, 0f)),
        ];
        foreach (GlyphRun other in others)
        {
            Assert.AreNotEqual(first, other, other.SyntheticStyle.ToString());
            Assert.IsFalse(first == other);
        }

        Assert.AreNotEqual(Make().GetHashCode(), first.GetHashCode());
    }

    [TestMethod]
    public void ToString_NamesTheSyntheticStyleOnlyWhenThereIsOne()
    {
        string plain = Make().ToString();
        string styled = Make(style: new SyntheticStyle(0.04f, 0.2f)).ToString();

        Assert.IsFalse(plain.Contains("bold", StringComparison.Ordinal));
        Assert.AreEqual(plain[..^1] + ", bold 0.04 oblique 0.2)", styled);
    }

    [TestMethod]
    public void Equality_ClusterBoundariesMatterNotOnlyTheirSum()
    {
        var first = GlyphRun.Create(s_face, 12f, [1u, 2u], GlyphPositions.FromAdvances([1f, 1f]), default, GlyphOrientation.Horizontal, 0, null, "abc", [new(0, 1), new(1, 2)]);
        var second = GlyphRun.Create(s_face, 12f, [1u, 2u], GlyphPositions.FromAdvances([1f, 1f]), default, GlyphOrientation.Horizontal, 0, null, "abc", [new(0, 2), new(2, 1)]);

        Assert.AreNotEqual(first, second);
    }

    [TestMethod]
    public void ToString_UsesTheInvariantCulture()
    {
        TestGlobalization.RequireCultureData();
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            string text = Make(emSize: 12.5f, origin: new PointF(72.25f, 100f)).ToString();

            StringAssert.StartsWith(text, "GlyphRun(5 glyphs, PowerSharp Box Glyph ");
            StringAssert.Contains(text, "12.5pt, Horizontal, level 0, en-US, 5 chars at (72.25, 100))");
            Assert.AreEqual("GlyphPositions(5 glyphs, advance 36)", Positions().ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [TestMethod]
    [Requirement("IR-DLS-001")]
    public void Types_AreImmutable()
    {
        ImmutabilityAssert.IsImmutable(typeof(GlyphRun));
        ImmutabilityAssert.IsImmutable(typeof(GlyphPositions));
        ImmutabilityAssert.IsImmutable(typeof(GlyphCluster));
        ImmutabilityAssert.IsImmutable(typeof(GlyphOrientation));
    }

    [TestMethod]
    public void DecorationsAreNotPartOfTheType()
    {
        foreach (System.Reflection.PropertyInfo property in typeof(GlyphRun).GetProperties())
        {
            Assert.IsFalse(property.Name.Contains("Underline", StringComparison.OrdinalIgnoreCase), property.Name);
            Assert.IsFalse(property.Name.Contains("Strike", StringComparison.OrdinalIgnoreCase), property.Name);
            Assert.IsFalse(property.Name.Contains("Highlight", StringComparison.OrdinalIgnoreCase), property.Name);
            Assert.IsFalse(property.Name.Contains("Decoration", StringComparison.OrdinalIgnoreCase), property.Name);
        }
    }
}
