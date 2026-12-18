// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Tables;
using PowerSharp.Text.Fonts.Variations;
using PowerSharp.Text.Tests.Fonts.OpenType;
using static PowerSharp.Text.Tests.Fonts.Variations.VariableFontTestData;

namespace PowerSharp.Text.Tests.Fonts.Variations;

/// <summary>
/// Outline variations through <c>gvar</c> (T12.15.02, FR-LYT-332): shared and private tuples, intermediate regions, packed point
/// numbers and deltas, inferred deltas of untouched points, composite offsets and phantom points. The fixture glyphs are written byte
/// by byte (<see cref="VariableFontTestData"/>) and every golden outline was worked out by hand from the OpenType 1.9.1 algorithms; the
/// arithmetic is in the comments.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class GvarTests
{
    // Glyph 1 has three tuples:
    //   T1 shared tuple 0, peak (wght 1, wdth 0), every point: x +10 and y +5 on all 13 points; phantoms x (0, 40, 0, 0), y (0, 0, 30, -10).
    //   T2 embedded peak (0, wdth 1), points 1, 3, 4, 6, 8: x (-8, 4, 10, 30, 5), y (6, -2, 0, 20, -5). Inferred deltas of T2:
    //     contour 0 (points 0-3): p0 (-8, -2), p1 (-8, 6), p2 (4, 6), p3 (4, -2)
    //       p2 lies after p1 and before p3: x 100 >= max(0, 100) takes the delta of the larger, p3 (4); y 100 >= max(100, 0) takes p1 (6).
    //       p0 wraps: preceding p3 (100, 0), following p1 (0, 100): x 0 <= min takes p1 (-8); y 0 <= min takes p3 (-2).
    //     contour 1 (points 4-6): p5 (300, 40) between p4 (200, 0) and p6 (400, 100): x 10 + 0.5 * 20 = 20, y 0 + 0.4 * 20 = 8.
    //     contour 2 (points 7-9): only p8 is listed, so every point takes (5, -5).
    //     contour 3 (points 10-12): nothing listed, nothing moves.
    //   T3 shared tuple 1, peak (wght 0.5, 0), intermediate from (0, 0) to (1, 0), point 0 only: (100, 0) on all of contour 0.
    private static readonly (double X, double Y)[] s_t1 = [.. Enumerable.Repeat((10.0, 5.0), 13)];

    private static readonly (double X, double Y)[] s_t2 =
        [(-8, -2), (-8, 6), (4, 6), (4, -2), (10, 0), (20, 8), (30, 20), (5, -5), (5, -5), (5, -5), (0, 0), (0, 0), (0, 0)];

    private static readonly (double X, double Y)[] s_t3 = [(100, 0), (100, 0), (100, 0), (100, 0), .. Enumerable.Repeat((0.0, 0.0), 9)];

    private static readonly int[] s_contourEnds = [3, 6, 9, 12];

    [TestMethod]
    [Requirement("FR-LYT-332")]
    [DataRow(One, 0, 1.0, 0.0, 0.0, DisplayName = "wght 1: T1 only (T3 ends at 1)")]
    [DataRow(OneHalf, OneHalf, 0.5, 0.5, 1.0, DisplayName = "wght 0.5, wdth 0.5: T3 at its peak")]
    [DataRow(12288, One, 0.75, 1.0, 0.5, DisplayName = "wght 0.75, wdth 1: T3 halfway down")]
    [DataRow(-OneHalf, 0, 0.0, 0.0, 0.0, DisplayName = "wght -0.5: no tuple applies")]
    public void SimpleGlyph_AtInstances_MatchesTheHandComputedOutline(int wght, int wdth, double s1, double s2, double s3)
    {
        FontFace face = Load(StandardGvar());
        var instance = VariationCoordinates.FromNormalized([wght, wdth]);

        // The scalars of the three tuples at the instance are worked out above each data row: T1 ramps from 0 to 1 on wght, T2 on
        // wdth, and T3 rises from wght 0 to its peak 0.5 and falls to 0 at 1.
        string expected = PathText(Glyph1(s1, s2, s3));

        Assert.AreEqual(expected, face.GetOutline(1, instance).Path.ToString());
    }

    [TestMethod]
    [Requirement("FR-LYT-332")]
    public void SimpleGlyph_AtTheDefaultInstance_IsTheGlyfOutline()
    {
        FontFace face = Load(StandardGvar());

        Assert.AreEqual(PathText(Glyph1(0, 0, 0)), face.GetOutline(1).Path.ToString());
        Assert.AreEqual(face.GetOutline(1).Path.ToString(), face.GetOutline(1, VariationCoordinates.Default).Path.ToString());
    }

    [TestMethod]
    [Requirement("FR-LYT-332")]
    public void SimpleGlyph_GoldenAtHalfAndHalf()
    {
        // The arithmetic of the second data row of the test above, written out: default + 0.5 T1 + 0.5 T2 + 1 T3.
        FontFace face = Load(StandardGvar());
        string golden =
            "M 101 1.5 L 101 105.5 L 207 105.5 L 207 1.5 Z "
            + "M 210 2.5 L 315 46.5 L 420 112.5 Z "
            + "M 507.5 0 L 607.5 0 L 557.5 80 Z "
            + "M 705 2.5 L 805 2.5 L 755 82.5 Z";

        Assert.AreEqual(golden, face.GetOutline(1, VariationCoordinates.FromNormalized([OneHalf, OneHalf])).Path.ToString());
    }

    [TestMethod]
    [Requirement("FR-LYT-332")]
    public void CompositeGlyph_DeltasMoveTheOffsetsBeforeTheyAreScaled()
    {
        FontFace face = Load(StandardGvar());
        var instance = VariationCoordinates.FromNormalized([One]);
        (double X, double Y)[][] glyph1 = Glyph1(1, 0, 0);

        // Glyph 2: component 0 (glyph 1 at (10, 20)) is not listed and keeps its offset; component 1 (glyph 1 scaled by 0.5, scaled
        // offset (300, 0)) gets (+20, +10) before scaling: (320, 10) * 0.5 = (160, 5).
        (double X, double Y)[][] expected = [.. Move(glyph1, 1, 10, 20), .. Move(glyph1, 0.5, 160, 5)];

        Assert.AreEqual(PathText(expected), face.GetOutline(2, instance).Path.ToString());
    }

    [TestMethod]
    [Requirement("FR-LYT-332")]
    public void CompositeGlyph_PointMatchedComponentIgnoresItsDeltas()
    {
        FontFace face = Load(StandardGvar());
        var instance = VariationCoordinates.FromNormalized([One]);
        (double X, double Y)[][] glyph1 = Glyph1(1, 0, 0);

        // Glyph 3: component 1 matches its point 0 (varied: (10, 5)) to point 2 of component 0 (varied: (110, 105)), so it moves by
        // (100, 100); the delta (999, 999) of the component is ignored.
        (double X, double Y)[][] expected = [.. glyph1, .. Move(glyph1, 1, 100, 100)];

        Assert.AreEqual(PathText(expected), face.GetOutline(3, instance).Path.ToString());
    }

    [TestMethod]
    [Requirement("FR-LYT-332")]
    public void SpecificationExample_CompositeOffsetsAndPhantomPoints()
    {
        // The composite example of the gvar chapter (two components, regions R1 (1, 0), R2 (0, 1), R3 (1, 1)) at (0.25, 0.75), where
        // the scalars are 0.25, 0.75 and 0.1875:
        //   component 1 x: 0.25 * 69 + 0.75 * 53 + 0.1875 * -8 = 55.5
        //   left side bearing point x: 0.25 * 58 + 0.75 * 38 + 0.1875 * -30 = 37.375
        //   right side bearing point x: 0.25 * 145 + 0.75 * 351 = 299.5 (R3 does not list it)
        byte[] data = GlyphVariationData(
            null,
            new TupleSpec([One, 0], 0, null, null, [0, 1, 2, 3], [0, 69, 58, 145], [0, 0, 0, 0]),
            new TupleSpec([0, One], 0, null, null, [0, 1, 2, 3], [0, 53, 38, 351], [0, 0, 0, 0]),
            new TupleSpec([One, One], 0, null, null, [0, 1, 2], [0, -8, -30], [0, 0, 0]));
        GvarTable gvar = Parse(Gvar(2, [], [data]), out _);
        double[] deltaX = new double[6];
        double[] deltaY = new double[6];

        Assert.IsTrue(gvar.TryGetDeltas(0, [4096, 12288], [], [], [], deltaX, deltaY));

        double[] expectedX = [0, 55.5, 37.375, 299.5, 0, 0];
        CollectionAssert.AreEqual(expectedX, deltaX);
        CollectionAssert.AreEqual(new double[6], deltaY);
    }

    [TestMethod]
    [Requirement("FR-LYT-332")]
    public void RepeatedPointNumbers_AddTheirDeltas()
    {
        // Point 1 is listed twice with x deltas 3 and 4; point 0 is the only other listed point of the contour.
        byte[] data = GlyphVariationData(null, new TupleSpec([One], 0, null, null, [0, 1, 1], [2, 3, 4], [0, 0, 0]));
        GvarTable gvar = Parse(Gvar(1, [], [data]), out _);
        double[] deltaX = new double[6];
        double[] deltaY = new double[6];

        Assert.IsTrue(gvar.TryGetDeltas(0, [One], [0, 100, 0, 0, 0, 0], [0, 0, 0, 0, 0, 0], [1], deltaX, deltaY));

        double[] expectedX = [2, 7, 0, 0, 0, 0];
        CollectionAssert.AreEqual(expectedX, deltaX);
    }

    [TestMethod]
    [Requirement("FR-LYT-332")]
    public void InferredDeltas_EqualCoordinatesTakeTheCommonDeltaOrZero()
    {
        // Points 0 and 2 are listed with the same x coordinate: point 1 takes their x delta when they agree and 0 when they differ.
        float[] x = [50, 80, 50];
        float[] y = [0, 10, 20];
        double[] agree = [6, 0, 6];
        double[] differ = [6, 0, 7];
        bool[] touched = [true, false, true];

        TupleVariations.InferDeltas(x, agree, touched, [2]);
        TupleVariations.InferDeltas(x, differ, touched, [2]);

        Assert.AreEqual(6, agree[1]);
        Assert.AreEqual(0, differ[1]);

        // In y the coordinates differ and 10 lies between them: 6 + (10 / 20) * (7 - 6) = 6.5.
        double[] inY = [6, 0, 7];
        TupleVariations.InferDeltas(y, inY, touched, [2]);
        Assert.AreEqual(6.5, inY[1]);
    }

    [TestMethod]
    [Requirement("FR-LYT-332")]
    public void PackedPointNumbers_ReadCountsRunsAndWords()
    {
        // Two-byte count 3 (0x80 0x03); run of two bytes (0x01: 5, +7 = 12); run of one word (0x80: +300 = 312).
        byte[] packed = [0x80, 0x03, 0x01, 5, 7, 0x80, 0x01, 0x2C];
        var reader = new FontDataReader(packed);

        Assert.IsTrue(TupleVariations.TryReadPointNumbers(ref reader, out int[]? points));
        int[] expected = [5, 12, 312];
        CollectionAssert.AreEqual(expected, points);
        Assert.IsTrue(reader.IsAtEnd);

        var all = new FontDataReader([0]);
        Assert.IsTrue(TupleVariations.TryReadPointNumbers(ref all, out int[]? none));
        Assert.IsNull(none);

        // A count that the data cannot hold, and a run past the count, are rejected.
        var huge = new FontDataReader([0xFF, 0xFF, 0x00, 1]);
        Assert.IsFalse(TupleVariations.TryReadPointNumbers(ref huge, out _));
        var overrun = new FontDataReader([2, 0x02, 1, 2, 3]);
        Assert.IsFalse(TupleVariations.TryReadPointNumbers(ref overrun, out _));
    }

    [TestMethod]
    [Requirement("FR-LYT-332")]
    public void PackedDeltas_ReadZeroWordAndByteRuns()
    {
        // 0x81: two zeros; 0x40: one word -300; 0x01: two bytes -1, 127; 0xC0: one zero (OpenType 1.9.1 has no longer kind of run).
        byte[] packed = [0x81, 0x40, 0xFE, 0xD4, 0x01, 0xFF, 0x7F, 0xC0];
        var reader = new FontDataReader(packed);
        int[] deltas = new int[6];

        Assert.IsTrue(TupleVariations.TryReadDeltas(ref reader, deltas));
        int[] expected = [0, 0, -300, -1, 127, 0];
        CollectionAssert.AreEqual(expected, deltas);

        var cut = new FontDataReader([0x41, 0x00]);
        Assert.IsFalse(TupleVariations.TryReadDeltas(ref cut, new int[2]));
        var overrun = new FontDataReader([0x03, 1, 2, 3, 4]);
        Assert.IsFalse(TupleVariations.TryReadDeltas(ref overrun, new int[2]));
    }

    [TestMethod]
    [Requirement("FR-LYT-332")]
    public void ShortOffsetsAndSharedPoints_AreRead()
    {
        // Short offsets (halved); the tuple uses shared point numbers 1 and 2 of a two-point contour plus phantoms.
        byte[] data = GlyphVariationData([1, 2], new TupleSpec([One], 0, null, null, null, [10, 20], [0, -4]));
        GvarTable gvar = Parse(Gvar(1, [], [[], data], longOffsets: false), out _);
        double[] deltaX = new double[6];
        double[] deltaY = new double[6];

        Assert.IsFalse(gvar.HasVariations(0));
        Assert.IsTrue(gvar.HasVariations(1));
        Assert.IsTrue(gvar.TryGetDeltas(1, [OneHalf], [], [], [], deltaX, deltaY));
        double[] expectedX = [0, 5, 10, 0, 0, 0];
        CollectionAssert.AreEqual(expectedX, deltaX);
        double[] expectedY = [0, 0, -2, 0, 0, 0];
        CollectionAssert.AreEqual(expectedY, deltaY);
    }

    [TestMethod]
    [Requirement("FR-LYT-332")]
    public void Table_ForAnotherAxisCountOrVersion_IsIgnored()
    {
        Assert.IsNull(GvarTable.Parse(Gvar(1, [], [[]]), 2, TableBytes.Context("gvar").Diagnostics));
        byte[] version2 = Gvar(2, [], [[]]);
        version2[1] = 2;
        version2[0] = 0;
        Assert.IsNull(Parse(version2, out CollectingDiagnosticsSink sink, expectNull: true));
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1202"));
    }

    [TestMethod]
    [Requirement("FR-LYT-332")]
    public void Face_WithoutGvar_AndStaticFaces_DoNotVary()
    {
        FontFace face = FontFace.Load(Font(false)).Single();
        var instance = VariationCoordinates.FromNormalized([One]);

        Assert.AreEqual(face.GetOutline(1).Path.ToString(), face.GetOutline(1, instance).Path.ToString());
        Assert.AreEqual(face.GetGlyphMetrics(1), face.GetGlyphMetrics(1, instance));
    }

    [TestMethod]
    [Requirement("FR-LYT-435")]
    public void DamagedTables_NeverReadOutsideTheirBytes()
    {
        byte[] table = StandardGvar();
        int[][] instances = [[One, 0], [OneHalf, OneHalf], [12288, One]];
        for (int length = 0; length <= table.Length; length++)
        {
            Exercise(table[..length], instances);
        }

        for (int position = 0; position + 1 < table.Length; position++)
        {
            byte[] damaged = [.. table];
            damaged[position] = 0xFF;
            damaged[position + 1] = 0xFF;
            Exercise(damaged, instances);
        }

        // A face whose gvar is damaged still loads its outlines, varied or not.
        byte[] broken = [.. table];
        broken[^3] = 0xFF;
        FontFace face = FontFace.Load(Font(false, ("gvar", broken))).Single();
        for (ushort glyph = 0; glyph < face.GlyphCount; glyph++)
        {
            _ = face.GetOutline(glyph, VariationCoordinates.FromNormalized([OneHalf, OneHalf]));
            _ = face.GetGlyphMetrics(glyph, VariationCoordinates.FromNormalized([OneHalf, OneHalf]));
        }
    }

    private static void Exercise(byte[] table, int[][] instances)
    {
        var gvar = GvarTable.Parse(table, 2, TableBytes.Context("gvar").Diagnostics);
        if (gvar is null)
        {
            return;
        }

        for (int glyph = 0; glyph <= gvar.GlyphCount; glyph++)
        {
            foreach (int[] instance in instances)
            {
                foreach (int points in new[] { 4, 17 })
                {
                    double[] deltaX = new double[points];
                    double[] deltaY = new double[points];
                    float[] coordinates = new float[points];
                    _ = gvar.TryGetDeltas(glyph, instance, coordinates, coordinates, points == 17 ? s_contourEnds : [], deltaX, deltaY);
                }
            }
        }
    }

    private static FontFace Load(byte[] gvar)
    {
        var sink = new CollectingDiagnosticsSink();
        FontFace face = FontFace.Load(Font(false, ("gvar", gvar)), new FontLoadOptions { Diagnostics = sink }).Single();
        _ = face.GetOutline(1, VariationCoordinates.FromNormalized([OneHalf, OneHalf]));
        _ = face.GetOutline(2, VariationCoordinates.FromNormalized([One]));
        Assert.IsEmpty(SfntTestFonts.Of(sink, "PS1202"), string.Join("; ", sink.Diagnostics.Select(static d => d.Message)));
        return face;
    }

    private static GvarTable Parse(byte[] table, out CollectingDiagnosticsSink sink)
    {
        return Parse(table, out sink, expectNull: false)!;
    }

    private static GvarTable? Parse(byte[] table, out CollectingDiagnosticsSink sink, bool expectNull)
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink created) = TableBytes.Context("gvar");
        sink = created;
        int axisCount = (table[4] << 8) | table[5];
        var gvar = GvarTable.Parse(table, axisCount, diagnostics);
        Assert.AreEqual(expectNull, gvar is null);
        return gvar;
    }

    // The points of glyph 1 at scalars s1, s2 and s3 of the tuples T1, T2 and T3, contour by contour.
    private static (double X, double Y)[][] Glyph1(double s1, double s2, double s3)
    {
        var contours = new List<(double X, double Y)[]>();
        int index = 0;
        foreach ((int X, int Y)[] contour in Glyph1Contours)
        {
            var points = new (double X, double Y)[contour.Length];
            for (int i = 0; i < contour.Length; i++, index++)
            {
                points[i] = (
                    contour[i].X + (s1 * s_t1[index].X) + (s2 * s_t2[index].X) + (s3 * s_t3[index].X),
                    contour[i].Y + (s1 * s_t1[index].Y) + (s2 * s_t2[index].Y) + (s3 * s_t3[index].Y));
            }

            contours.Add(points);
        }

        return [.. contours];
    }

    private static (double X, double Y)[][] Move((double X, double Y)[][] contours, double scale, double dx, double dy)
    {
        return [.. contours.Select(c => c.Select(p => ((scale * p.X) + dx, (scale * p.Y) + dy)).ToArray())];
    }

    // Every point is on the curve, so each contour is a move, lines to the other points and a close.
    private static string PathText((double X, double Y)[][] contours)
    {
        var text = new StringBuilder();
        foreach ((double X, double Y)[] contour in contours)
        {
            for (int i = 0; i < contour.Length; i++)
            {
                text.Append(text.Length == 0 ? string.Empty : " ").Append(i == 0 ? "M " : "L ")
                    .Append(((float)contour[i].X).ToString(CultureInfo.InvariantCulture)).Append(' ')
                    .Append(((float)contour[i].Y).ToString(CultureInfo.InvariantCulture));
            }

            text.Append(" Z");
        }

        return text.ToString();
    }
}
