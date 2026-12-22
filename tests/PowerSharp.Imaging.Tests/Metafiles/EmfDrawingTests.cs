// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Metafiles;

/// <summary>Tests of the drawing records and path brackets (T14.05.03, spec 14 sections 6.7.3 and 6.7.4), one case per record.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-398")]
[Requirement("FR-IMG-399")]
[Requirement("RR-IMG-007")]
[Requirement("RR-IMG-008")]
public sealed class EmfDrawingTests
{
    private const int Red = 0x0000FF;
    private const int Blue = 0xFF0000;

    private static EmfBuilder Filled(int width = 100)
    {
        return new EmfBuilder(width).NoPen().Brush(1, Red);
    }

    private static EmfBuilder Stroked(int width = 4)
    {
        return new EmfBuilder().Select(0x80000005).Pen(1, 0, width, Red);
    }

    private static short[] Short(params int[] values)
    {
        return [.. values.Select(v => (short)v)];
    }

    // Checks points that are painted and points that are not.
    private static void AssertPoints(EmfBuilder builder, float[] inside, float[] outside)
    {
        using var image = new MetafileSampler(builder.ToArray());
        for (int i = 0; i < inside.Length; i += 2)
        {
            Assert.AreEqual("FF0000", image.At(inside[i], inside[i + 1]), $"({inside[i]}, {inside[i + 1]})");
        }

        for (int i = 0; i < outside.Length; i += 2)
        {
            Assert.AreEqual("FFFFFF", image.At(outside[i], outside[i + 1]), $"({outside[i]}, {outside[i + 1]})");
        }
    }

    [TestMethod]
    public void Rectangle()
    {
        AssertPoints(Filled().Rectangle(10, 20, 50, 60), [11, 21, 49, 59], [9, 30, 51, 30]);
    }

    [TestMethod]
    public void RoundRect()
    {
        // The corner is an ellipse of 20 x 20: (12, 12) is 11.3 from its center (20, 20).
        AssertPoints(Filled().Record(44, 10, 10, 90, 90, 20, 20), [50, 11, 11, 50, 14, 14], [12, 12, 88, 88]);
    }

    [TestMethod]
    public void Ellipse()
    {
        AssertPoints(Filled().Record(42, 10, 30, 90, 70), [50, 31, 11, 50, 78, 63], [80, 66, 20, 35]);
    }

    [TestMethod]
    public void Polygon_FillModes()
    {
        // A square drawn twice around: the middle is outside in the alternate mode and inside in the winding mode.
        int[] points = [10, 10, 90, 10, 90, 90, 10, 90, 10, 10, 30, 30, 70, 30, 70, 70, 30, 70, 30, 30];
        AssertPoints(Filled().Record(19, 1).Bounded(3, 10, points), [15, 50], [50, 50]);
        AssertPoints(Filled().Record(19, 2).Bounded(3, 10, points), [15, 50, 50, 50], [5, 50]);
        AssertPoints(Filled().Record(19, 1).Bounded(86, 10, Short(points)), [15, 50], [50, 50]);
    }

    [TestMethod]
    public void Polyline_IsNotClosed()
    {
        int[] points = [10, 10, 90, 10, 90, 90];
        AssertPoints(Stroked().Bounded(4, 3, points), [50, 10, 90, 50], [50, 50]);
        AssertPoints(Stroked().Bounded(87, 3, Short(points)), [50, 10, 90, 50], [50, 50]);
    }

    [TestMethod]
    public void PolylineTo_And_LineTo_StartAtTheCurrentPosition_AndMoveIt()
    {
        AssertPoints(Stroked().Record(27, 10, 10).Bounded(6, 2, 90, 10, 90, 90).Record(54, 10, 90), [50, 10, 90, 50, 50, 90], [10, 50]);
        AssertPoints(Stroked().Record(27, 10, 10).Bounded(89, 2, Short(90, 10, 90, 90)).Record(54, 10, 90), [50, 10, 90, 50, 50, 90], [10, 50]);
    }

    [TestMethod]
    public void PolyBezier()
    {
        // The middle of the curve (10, 90), (10, 10), (90, 10), (90, 90) is y = 90/4 + 10 * 3/4 = 30.
        int[] points = [10, 90, 10, 10, 90, 10, 90, 90];
        AssertPoints(Stroked().Bounded(2, 4, points), [50, 30], [50, 90, 50, 10]);
        AssertPoints(Stroked().Bounded(85, 4, Short(points)), [50, 30], [50, 90, 50, 10]);
        AssertPoints(Stroked().Record(27, 10, 90).Bounded(5, 3, points[2..]), [50, 30], [50, 90]);
        AssertPoints(Stroked().Record(27, 10, 90).Bounded(88, 3, Short(points[2..])), [50, 30], [50, 90]);
    }

    [TestMethod]
    public void PolyPolygon_And_PolyPolyline()
    {
        int[] points = [10, 10, 40, 10, 40, 40, 60, 60, 90, 60, 90, 90];
        AssertPoints(Filled().Bounded(8, 2, 6, 3, 3, points), [35, 20, 85, 70], [15, 35, 50, 50]);
        AssertPoints(Filled().Bounded(91, 2, 6, 3, 3, Short(points)), [35, 20, 85, 70], [15, 35, 50, 50]);
        AssertPoints(Stroked().Bounded(7, 2, 6, 3, 3, points), [25, 10, 40, 25, 75, 60], [50, 50, 25, 25]);
        AssertPoints(Stroked().Bounded(90, 2, 6, 3, 3, Short(points)), [25, 10, 40, 25, 75, 60], [50, 50, 25, 25]);
    }

    [TestMethod]
    public void PolyDraw_MovesLinesCurvesAndCloses()
    {
        // Move 6, line 2, line 2 | 1 to close; then move, three curve points 4.
        int[] points = [10, 10, 40, 10, 40, 40, 50, 90, 50, 50, 90, 50, 90, 90];
        byte[] types = [6, 2, 3, 6, 4, 4, 4];
        AssertPoints(Stroked().Bounded(56, 7, points, types), [25, 10, 40, 25, 25, 25, 70, 60], [70, 90]);
        AssertPoints(Stroked().Bounded(92, 7, Short(points), types), [25, 10, 40, 25, 25, 25, 70, 60], [70, 90]);
    }

    // The circle has its center at (50, 50) and a radius of 40. The radials go right and up.
    [TestMethod]
    [DataRow(45, false)]
    [DataRow(46, true)]
    [DataRow(47, true)]
    public void Arcs_GoAgainstTheClock(int record, bool closed)
    {
        using var image = new MetafileSampler(Stroked().Record(record, 10, 10, 90, 90, 95, 50, 50, 5).ToArray());
        const float Diagonal = 28.28f;
        Assert.AreEqual("FF0000", image.At(50 + Diagonal, 50 - Diagonal));
        Assert.AreEqual("FFFFFF", image.At(50 - Diagonal, 50 + Diagonal));
        Assert.AreEqual(record == 46 ? "FF0000" : "FFFFFF", image.At(70, 30), "chord");
        Assert.AreEqual(record == 47 ? "FF0000" : "FFFFFF", image.At(70, 50), "radial");
        Assert.AreEqual(closed, record != 45);
    }

    [TestMethod]
    public void SetArcDirection_TurnsTheArc()
    {
        AssertPoints(Stroked().Record(57, 2).Record(45, 10, 10, 90, 90, 95, 50, 50, 5), [22, 78, 22, 22], [78, 22]);
    }

    // The page is mirrored upwards. GDI plays enhanced metafiles in the advanced graphics mode, so the arc is mirrored with it.
    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [Requirement("TR-IMG-010")]
    public void Arcs_AreMirroredWithTheTransform(int direction)
    {
        EmfBuilder mirrored = Stroked().Record(17, 8).Record(9, 100, 100).Record(11, 100, -100).Record(12, 0, 100).Record(57, direction);

        // From the right to the logical point (50, 5), which is at the bottom: a quarter for the direction 1, the rest for 2.
        using var image = new MetafileSampler(mirrored.Record(45, 10, 10, 90, 90, 95, 50, 50, 5).ToArray());
        Assert.AreEqual(direction == 1 ? "FF0000" : "FFFFFF", image.At(78, 78));
        Assert.AreEqual(direction == 2 ? "FF0000" : "FFFFFF", image.At(22, 22));
    }

    [TestMethod]
    public void ArcTo_JoinsTheCurrentPosition_AndMovesIt()
    {
        // From (50, 90) to the start (90, 50), along the arc to (50, 10), and on to (10, 10).
        AssertPoints(Stroked().Record(27, 50, 90).Record(55, 10, 10, 90, 90, 95, 50, 50, 5).Record(54, 10, 10), [70, 70, 78, 22, 30, 10], [22, 78]);
    }

    [TestMethod]
    public void AngleArc_GoesAgainstTheClockFromTheXAxis()
    {
        AssertPoints(Stroked().Record(27, 50, 50).Record(41, 50, 50, 40, 0f, 90f), [70, 50, 78, 22], [22, 22, 78, 78]);
    }

    [TestMethod]
    public void SetPixel_FillsOnePixel()
    {
        AssertPoints(new EmfBuilder().Record(15, 10, 20, Red), [10.5f, 20.5f], [11.5f, 20.5f, 9.5f, 20.5f]);
    }

    [TestMethod]
    public void RegionRecords()
    {
        byte[] region = EmfBuilder.Region(10, 10, 40, 40, 60, 60, 90, 90);
        AssertPoints(Filled().Brush(2, Blue).Bounded(71, region.Length, 1, region), [20, 20, 80, 80], [50, 50]);
        AssertPoints(Filled().Bounded(74, region.Length, region), [20, 20, 80, 80], [50, 50]);
        AssertPoints(Filled().Bounded(72, region.Length, 1, 4, 8, region), [12, 25, 25, 15, 38, 25], [15, 25, 25, 19, 50, 50]);

        using var inverted = new MetafileSampler(Filled().Rectangle(0, 0, 100, 100).Bounded(73, region.Length, region).ToArray());
        Assert.AreEqual("00FFFF", inverted.At(20, 20));
        Assert.AreEqual("FF0000", inverted.At(50, 50));
    }

    private static EmfBuilder Bracket(EmfBuilder start)
    {
        return start.Record(59).Record(27, 10, 10).Record(54, 90, 10).Record(54, 90, 90).Record(61).Record(60);
    }

    [TestMethod]
    public void PathBracket_FillsWhatWasRecorded()
    {
        AssertPoints(Bracket(Filled()).Bounded(62), [80, 20], [20, 80]);
        AssertPoints(Bracket(Stroked()).Bounded(64), [50, 10, 50, 50], [70, 30]);
        AssertPoints(Bracket(new EmfBuilder().Brush(1, Red).Pen(2, 0, 4, Red)).Bounded(63), [80, 20, 50, 10], [20, 80]);

        // The path is used up, and an aborted one is never drawn.
        AssertPoints(Bracket(Filled()).Record(68).Bounded(62), [], [80, 20]);
        AssertPoints(Bracket(Filled()).Bounded(62).Brush(3, Blue).Bounded(62), [80, 20], []);
    }

    [TestMethod]
    public void PathBracket_RecordsInDeviceSpace()
    {
        // The transform of the time of recording counts, not that of the time of filling.
        AssertPoints(
            Filled().Record(35, 0.5f, 0f, 0f, 0.5f, 0f, 0f).Record(59).Rectangle(20, 20, 100, 100).Record(60).Record(36, 0f, 0f, 0f, 0f, 0f, 0f, 1).Bounded(62),
            [11, 11, 49, 49], [51, 51, 9, 9]);
    }

    /// <summary>GDI takes the pen of the start of the path, not the one that is selected later (measured).</summary>
    [TestMethod]
    public void WidenPath_FillsTheOutlineOfThePen()
    {
        AssertPoints(
            new EmfBuilder().Brush(1, Red).Pen(2, 0, 20, Blue).Record(59).Record(27, 20, 50).Record(54, 80, 50).Pen(3, 0, 40, Blue).Record(60).Record(66).NoPen().Bounded(62),
            [50, 41, 50, 59, 11, 50], [50, 39, 9, 50]);
    }

    [TestMethod]
    public void FlattenPath_KeepsTheShape()
    {
        AssertPoints(Filled().Record(59).Record(42, 10, 10, 90, 90).Record(60).Record(65).Bounded(62), [50, 11, 78, 78, 22, 22], [80, 80]);
    }

    [TestMethod]
    public void SelectClipPath_ClipsWithTheFigure()
    {
        AssertPoints(Filled().Record(59).Record(42, 10, 10, 90, 90).Record(60).Record(67, 5).Rectangle(0, 0, 100, 100), [50, 50, 22, 23], [15, 15]);
    }

    // 1 R2_BLACK, 6 R2_NOT, 7 R2_XORPEN, 11 R2_NOP, 13 R2_COPYPEN, 16 R2_WHITE over a blue ground.
    [TestMethod]
    [DataRow(1, "000000", false)]
    [DataRow(6, "FFFF00", false)]
    [DataRow(7, "FF0000", true)]
    [DataRow(11, "0000FF", false)]
    [DataRow(13, "FF0000", false)]
    [DataRow(16, "FFFFFF", false)]
    [Requirement("FR-IMG-408")]
    public void BinaryRasterOperations(int operation, string expected, bool isReported)
    {
        byte[] data = new EmfBuilder().NoPen().Brush(1, Blue).Rectangle(0, 0, 100, 100).Brush(2, Red).Record(20, operation)
            .Rectangle(10, 10, 50, 50).Rectangle(60, 60, 70, 70).ToArray();
        using var image = new MetafileSampler(data);
        Assert.AreEqual(expected, image.At(30, 30));
        Assert.AreEqual(isReported ? "PS1409" : "", string.Join(" ", image.Codes));
    }
}
