// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Shaping;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Shaping;

/// <summary>
/// The safe-to-break flags and the shaping limits of <see cref="TextShaper"/> (T12.04.07; FR-LYT-150, FR-LYT-153; chapter 12 sections
/// 3.4, 6.10.1 and 8.2).
/// </summary>
/// <remarks>
/// The flags are checked against their definition, not against the code that sets them: wherever the first glyph of a cluster has no
/// <see cref="GlyphFlags.UnsafeToBreak"/>, shaping the text before the cluster and the text from it on as two items gives the glyphs,
/// clusters and positions of the whole item. The faces (<see cref="ShapingTestFaces"/>) have ligatures, contextual substitution, pair
/// kerning that passes over marks, mark attachment, fallback mark positioning, the legacy <c>kern</c> table and hidden joiners.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SafeToBreakTests
{
    private const string Text = "abcab\u0301cxcabc\u0316 a\u0301b\u200Dcab cba\u0301\u0316cab xbc";

    [TestMethod]
    [Requirement("FR-LYT-150")]
    public void LayoutFeatures_ReshapingAtEverySafeBreak_GivesTheSameGlyphs()
    {
        FontFace face = LayoutFace();

        (int safe, int unsafeDiffering) = CheckEveryBreak(face, Text);

        Assert.IsGreaterThan(5, safe, "most boundaries are safe");
        Assert.IsGreaterThan(0, unsafeDiffering, "some boundaries flagged unsafe do shape differently when cut");
    }

    [TestMethod]
    [Requirement("FR-LYT-150")]
    public void LayoutFeatures_RightToLeft_ReshapingAtEverySafeBreak_GivesTheSameGlyphs()
    {
        FontFace face = LayoutFace();

        (int safe, _) = CheckEveryBreak(face, Text, TextDirection.RightToLeft);

        Assert.IsGreaterThan(5, safe);
    }

    [TestMethod]
    [Requirement("FR-LYT-150")]
    public void KernTableAndFallbackMarks_ReshapingAtEverySafeBreak_GivesTheSameGlyphs()
    {
        FontFace face = ShapingTestFaces.Build(
            ShapingTestFaces.LatinMap(space: true),
            kern: ShapingTestFaces.Kern((ShapingTestFaces.A, ShapingTestFaces.B, -40), (ShapingTestFaces.B, ShapingTestFaces.C, 25), (ShapingTestFaces.C, ShapingTestFaces.A, -10)));

        (int safe, int unsafeDiffering) = CheckEveryBreak(face, Text);

        Assert.IsGreaterThan(3, safe);
        Assert.IsGreaterThan(0, unsafeDiffering);
    }

    [TestMethod]
    [Requirement("FR-LYT-150")]
    public void Flags_MarkTheBoundariesALookupLookedAcross()
    {
        FontFace face = LayoutFace();

        // "ab" forms a ligature (one cluster); "c" before "a" becomes x by a contextual rule; (Lig, c) is kerned.
        ShapedText shaped = TextShaper.Shared.Shape("abcbca", 0, 6, ShapingTestFaces.Request(face));

        int[] clusters = [0, 2, 3, 4, 5];
        CollectionAssert.AreEqual(clusters, shaped.Clusters.ToArray());
        CollectionAssert.AreEqual(new ushort[] { ShapingTestFaces.Lig, ShapingTestFaces.C, ShapingTestFaces.B, ShapingTestFaces.X, ShapingTestFaces.A }, shaped.GlyphIds.ToArray());
        const GlyphFlags Unsafe = GlyphFlags.UnsafeToBreak | GlyphFlags.UnsafeToConcat;
        CollectionAssert.AreEqual(
            new[] { GlyphFlags.Ligature, Unsafe, Unsafe, GlyphFlags.UnsafeToConcat, Unsafe },
            shaped.Flags.ToArray(),
            "Lig|c kerned, c|b kerned, b|x only looked at (the ligature of b and the pair (b, c) failed), x|a substituted by context");
    }

    [TestMethod]
    [Requirement("FR-LYT-153")]
    public void RecursiveLookup_HitsTheOperationLimit_AndShapesWithoutFeatures()
    {
        // Lookup 0 is a context rule on 'a' whose eight records all apply lookup 0 again: 8^64 nested applications without the limit.
        (int, int)[] records = [.. Enumerable.Repeat((0, 0), 8)];
        byte[] gsub = LayoutTestData.LayoutTable([("ccmp", [0]), ("liga", [1])], [LayoutTestData.Lookup(5, 0, ShapingTestFaces.Context([[ShapingTestFaces.A]], records)), LayoutTestData.Lookup(4, 0, ShapingTestFaces.Ligature(ShapingTestFaces.A, ShapingTestFaces.Lig, ShapingTestFaces.B))]);
        var sink = new CollectingDiagnosticsSink();
        FontFace face = ShapingTestFaces.Build(ShapingTestFaces.LatinMap(), gsub: gsub, sink: sink);

        ShapedText shaped = TextShaper.Shared.Shape("ab\u0301c", 0, 4, ShapingTestFaces.Request(face));

        AssertUnshaped(face, shaped);
        IReadOnlyList<Diagnostic> limits = SfntTestFonts.Of(sink, "PS1220");
        Assert.HasCount(1, limits);
        Assert.AreEqual(DiagnosticSeverity.Warning, limits[0].Severity);
    }

    [TestMethod]
    [Requirement("FR-LYT-153")]
    public void MultipleSubstitutions_HitTheBufferLimit_AndShapeWithoutFeatures()
    {
        // Eight lookups each double every 'a': 256 glyphs for 'a', past Shaping.MaxBufferFactor (32) glyphs per code unit of the 4 of the item.
        Action<TableWriter, int>[] lookups = [.. Enumerable.Range(0, 8).Select(static _ => LayoutTestData.Lookup(2, 0, ShapingTestFaces.Multiple(ShapingTestFaces.A, ShapingTestFaces.A, ShapingTestFaces.A)))];
        byte[] gsub = LayoutTestData.LayoutTable([("ccmp", [.. Enumerable.Range(0, 8)])], lookups);
        var sink = new CollectingDiagnosticsSink();
        FontFace face = ShapingTestFaces.Build(ShapingTestFaces.LatinMap(), gsub: gsub, sink: sink);

        ShapedText shaped = TextShaper.Shared.Shape("ab\u0301c", 0, 4, ShapingTestFaces.Request(face));
        ShapedText again = TextShaper.Shared.Shape("ab\u0301c", 0, 4, ShapingTestFaces.Request(face));

        AssertUnshaped(face, shaped);
        CollectionAssert.AreEqual(shaped.Positions.ToArray(), again.Positions.ToArray(), "deterministic");
        IReadOnlyList<Diagnostic> limits = SfntTestFonts.Of(sink, "PS1220");
        Assert.HasCount(1, limits, "reported once per face and limit");
    }

    [TestMethod]
    [Requirement("FR-LYT-153")]
    public void ShapingWithinTheLimits_ReportsNothing()
    {
        var sink = new CollectingDiagnosticsSink();
        FontFace face = LayoutFace(sink);

        ShapedText shaped = TextShaper.Shared.Shape(Text, 0, Text.Length, ShapingTestFaces.Request(face));

        Assert.IsNotEmpty(shaped.GlyphIds.ToArray());
        Assert.IsEmpty(SfntTestFonts.Of(sink, "PS1220"));
    }

    /// <summary>
    /// GSUB: <c>liga</c> (a, b) to Lig; <c>calt</c> c before a to x. GPOS: <c>kern</c> (b, c) -30, (Lig, c) -20 and (c, b) -5 passing over
    /// marks; <c>mark</c> U+0301 on a and Lig. U+0316 has no GPOS anchor and is placed by fallback positioning.
    /// </summary>
    private static FontFace LayoutFace(CollectingDiagnosticsSink? sink = null)
    {
        ushort a = ShapingTestFaces.A;
        ushort b = ShapingTestFaces.B;
        ushort c = ShapingTestFaces.C;
        ushort lig = ShapingTestFaces.Lig;
        byte[] gsub = LayoutTestData.LayoutTable(
            [("liga", [0]), ("calt", [1])],
            [
                LayoutTestData.Lookup(4, 0, ShapingTestFaces.Ligature(a, lig, b)),
                LayoutTestData.Lookup(5, 0, ShapingTestFaces.Context([[c], [a]], (0, 2))),
                LayoutTestData.Lookup(1, 0, ShapingTestFaces.Single(c, ShapingTestFaces.X)),
            ]);
        byte[] gpos = LayoutTestData.LayoutTable(
            [("kern", [0, 1, 2]), ("mark", [3])],
            [
                LayoutTestData.Lookup(2, 8, ShapingTestFaces.PairAdjustment(b, c, -30)),
                LayoutTestData.Lookup(2, 8, ShapingTestFaces.PairAdjustment(lig, c, -20)),
                LayoutTestData.Lookup(2, 8, ShapingTestFaces.PairAdjustment(c, b, -5)),
                LayoutTestData.Lookup(4, 0, ShapingTestFaces.MarkToBase([(ShapingTestFaces.M1, 40, 0)], [(a, 250, 650), (lig, 300, 700)])),
            ]);
        return ShapingTestFaces.Build(ShapingTestFaces.LatinMap(space: true), gsub: gsub, gpos: gpos, sink: sink);
    }

    /// <summary>
    /// Shapes the text whole and, at every cluster boundary whose first glyph has no <see cref="GlyphFlags.UnsafeToBreak"/>, as two items;
    /// asserts that the two give the whole. Counts the safe boundaries and the unsafe ones where the two items do differ.
    /// </summary>
    private static (int Safe, int UnsafeDiffering) CheckEveryBreak(FontFace face, string text, TextDirection direction = TextDirection.LeftToRight)
    {
        ShapingRequest request = ShapingTestFaces.Request(face) with { Direction = direction };
        var whole = Logical.Of(TextShaper.Shared.Shape(text, 0, text.Length, request));
        int safe = 0;
        int unsafeDiffering = 0;
        for (int g = 1; g < whole.Glyphs.Length; g++)
        {
            if (whole.Clusters[g] == whole.Clusters[g - 1])
            {
                continue;
            }

            int cut = whole.Clusters[g];
            Logical joined = Logical.Of(TextShaper.Shared.Shape(text, 0, cut, request)).Then(Logical.Of(TextShaper.Shared.Shape(text, cut, text.Length - cut, request)));
            bool same = whole.Glyphs.SequenceEqual(joined.Glyphs) && whole.Clusters.SequenceEqual(joined.Clusters) && whole.Positions.SequenceEqual(joined.Positions);
            if ((whole.Flags[g] & GlyphFlags.UnsafeToBreak) == 0)
            {
                Assert.IsTrue(same, "breaking at " + cut + " (" + direction + ") is flagged safe but changes the shaping: " + Describe(whole) + " vs " + Describe(joined));
                Assert.AreEqual(GlyphFlags.None, whole.Flags[g] & GlyphFlags.UnsafeToConcat & GlyphFlags.UnsafeToBreak);
                safe++;
            }
            else
            {
                Assert.AreNotEqual(GlyphFlags.None, whole.Flags[g] & GlyphFlags.UnsafeToConcat, "unsafe to break implies unsafe to concatenate");
                unsafeDiffering += same ? 0 : 1;
            }
        }

        return (safe, unsafeDiffering);
    }

    private static string Describe(Logical shaped)
    {
        return string.Join(" ", shaped.Glyphs.Select((g, i) => g + "@" + shaped.Clusters[i] + shaped.Positions[i]));
    }

    /// <summary>Asserts the result of shaping without layout features: the glyphs of the <c>cmap</c>, default advances, every boundary unsafe.</summary>
    private static void AssertUnshaped(FontFace face, ShapedText shaped)
    {
        CollectionAssert.AreEqual(new ushort[] { ShapingTestFaces.A, ShapingTestFaces.B, ShapingTestFaces.M1, ShapingTestFaces.C }, shaped.GlyphIds.ToArray());
        int[] advances = [.. shaped.GlyphIds.ToArray().Select(g => face.GetGlyphMetrics(g).Advance)];
        CollectionAssert.AreEqual(new[] { advances[0], advances[1], 0, advances[3] }, shaped.Positions.ToArray().Select(static p => p.XAdvance).ToArray());
        const GlyphFlags Unsafe = GlyphFlags.UnsafeToBreak | GlyphFlags.UnsafeToConcat;
        CollectionAssert.AreEqual(new[] { GlyphFlags.None, Unsafe, Unsafe | GlyphFlags.Mark, Unsafe }, shaped.Flags.ToArray());
    }

    /// <summary>A shaped item in logical order.</summary>
    private sealed record Logical(ushort[] Glyphs, int[] Clusters, GlyphPosition[] Positions, GlyphFlags[] Flags)
    {
        public static Logical Of(ShapedText shaped)
        {
            ushort[] glyphs = shaped.GlyphIds.ToArray();
            int[] clusters = shaped.Clusters.ToArray();
            GlyphPosition[] positions = shaped.Positions.ToArray();
            GlyphFlags[] flags = shaped.Flags.ToArray();
            if (shaped.Direction == TextDirection.RightToLeft)
            {
                Array.Reverse(glyphs);
                Array.Reverse(clusters);
                Array.Reverse(positions);
                Array.Reverse(flags);
            }

            return new Logical(glyphs, clusters, positions, flags);
        }

        public Logical Then(Logical next)
        {
            return new Logical([.. Glyphs, .. next.Glyphs], [.. Clusters, .. next.Clusters], [.. Positions, .. next.Positions], [.. Flags, .. next.Flags]);
        }
    }
}
