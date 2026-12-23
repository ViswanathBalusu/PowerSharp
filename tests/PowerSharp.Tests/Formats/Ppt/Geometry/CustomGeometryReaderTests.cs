// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Geometry;
using PowerSharp.Primitives;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using F = PowerSharp.Tests.Formats.Ppt.Drawing.DrawingFixture;

namespace PowerSharp.Tests.Formats.Ppt.Geometry;

/// <summary>
/// The geometry that a shape carries (T22.10.03). The shape is as large in EMU as its coordinate space, 21600 by 21600, so coordinates come out
/// as they went in. The text of a path has the end of each segment.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CustomGeometryReaderTests
{
    private const int Move = 0x4000;
    private const int Line = 0x0001;
    private const int Curve = 0x2001;
    private const int Close = 0x6001;
    private const int End = 0x8000;

    private static readonly int[] s_curve = [0, 0, 100, 0, 200, 100, 200, 200, 200, 300, 100, 400, 0, 400];
    private static readonly int[] s_arc = [3600, 3600, 18000, 18000, 21600, 10800, 10800, 21600];

    [TestMethod]
    [Requirement("SR-PPT-042")]
    [DataRow(0, "M 0 0 L 100 0 L 100 50")]
    [DataRow(1, "M 0 0 L 100 0 L 100 50 Z")]
    public void WithoutSegments_TheVerticesAreLines(int shapePath, string expected)
    {
        Assert.AreEqual(expected, Paths(Read([0, 0, 100, 0, 100, 50], null, (0x0144, shapePath))));
    }

    [TestMethod]
    [Requirement("SR-PPT-042")]
    [DataRow(2, "M 0 0 C 200 200 C 0 400")]
    [DataRow(3, "M 0 0 C 200 200 C 0 400 Z")]
    public void WithoutSegments_TheVerticesAreCurves(int shapePath, string expected)
    {
        Assert.AreEqual(expected, Paths(Read(s_curve, null, (0x0144, shapePath))));
    }

    [TestMethod]
    [Requirement("SR-PPT-042")]
    public void LinesCurvesAndClose_MakePaths()
    {
        CustomGeometry geometry = Read([0, 0, 100, 0, 100, 50, 0, 0, 0, 0, 9, 9, 7, 7, 8, 8], [Move, 0x0002, Curve, Close, End, Move, Line, 0xAA00, End]);

        Assert.AreEqual("M 0 0 L 100 0 L 100 50 C 9 9 Z | M 7 7 L 8 8", Paths(geometry));
        Assert.AreEqual(PathFillMode.Normal, geometry.Paths[0].Fill);
        Assert.AreEqual(PathFillMode.None, geometry.Paths[1].Fill);
        Assert.IsTrue(geometry.Paths[1].Stroke);
        Assert.IsFalse(Read([0, 0, 1, 1], [Move, Line, 0xAB00, End]).Paths[0].Stroke);
    }

    [TestMethod]
    [Requirement("SR-PPT-042")]
    [DataRow(0xA304, "M 0 0 L 18000 10800 C 10800 3600 C 3600 10800 C 10800 18000")]
    [DataRow(0xA404, "M 0 0 | M 18000 10800 C 10800 3600 C 3600 10800 C 10800 18000")]
    [DataRow(0xA504, "M 0 0 L 18000 10800 C 10800 18000")]
    [DataRow(0xA604, "M 0 0 | M 18000 10800 C 10800 18000")]
    public void ArcInABox_RunsBetweenTheRays(int segment, string expected)
    {
        Assert.AreEqual(expected.Replace(" |", string.Empty, StringComparison.Ordinal), Paths(Read([0, 0, .. s_arc], [Move, segment, End])));
    }

    [TestMethod]
    [Requirement("SR-PPT-042")]
    public void AngleEllipse_HasACenterRadiiAStartAndASwing()
    {
        // Counterclockwise angles: 30 degrees is above the center, 7200 cos 30 = 6235.383 to the right and 3600 sin 30 = 1800 up.
        int[] vertices = [10800, 10800, 7200, 3600, F.Fixed(30), F.Fixed(-60)];

        Assert.AreEqual("M 17035.38 9000 C 17035.38 12600", Paths(Read(vertices, [0xA203, End])));
    }

    [TestMethod]
    [Requirement("SR-PPT-042")]
    [DataRow(0xA702, "10800 0 21600 10800 10800 21600", "16764.68 0", "21600 16764.68")]
    [DataRow(0xA802, "10800 0 21600 10800 10800 21600", "10800 5964.68", "15635.32 10800")]
    public void EllipticalQuadrants_TakeTurnsBetweenTheAxes(int segment, string points, string first, string second)
    {
        // The control points of a quarter are 0.5522847 of the radius from its ends, along the axis on which the curve leaves.
        int[] vertices = [.. points.Split(' ').Select(static n => int.Parse(n, CultureInfo.InvariantCulture))];
        IReadOnlyList<EvaluatedSegment> segments = Evaluate(Read(vertices, [Move, segment, End])).Paths.Single().Segments;

        Assert.HasCount(3, segments);
        Assert.AreEqual(first, Pair(segments[1].X1, segments[1].Y1));
        Assert.AreEqual(second, Pair(segments[2].X1, segments[2].Y1));
        Assert.AreEqual("21600 10800", Pair(segments[1].X3, segments[1].Y3));
        Assert.AreEqual("10800 21600", Pair(segments[2].X3, segments[2].Y3));
    }

    [TestMethod]
    [Requirement("SR-PPT-042")]
    public void QuadraticBezier_HasOneControlPoint()
    {
        Assert.AreEqual("M 0 0 Q 100 100", Paths(Read([0, 0, 100, 0, 100, 100], [Move, 0xA902, End])));
    }

    [TestMethod]
    [Requirement("SR-PPT-042")]
    public void EditorEscapes_DrawNothing()
    {
        Assert.AreEqual("M 0 0 L 5 5", Paths(Read([0, 0, 5, 5], [Move, 0xAC01, 0xB001, 0xB401, Line, End])));
    }

    [TestMethod]
    [Requirement("SR-PPT-042")]
    public void MissingVertices_EndThePath()
    {
        CustomGeometry? geometry = CustomGeometryReader.Read(Properties([0, 0, 5, 5], [Move, 0x1FFF, End]), 21600, 21600, PptLimits.Default, out string? problem);

        Assert.AreEqual("M 0 0 L 5 5", Paths(geometry!));
        Assert.IsNotNull(problem);
    }

    [TestMethod]
    [Requirement("SR-PPT-042")]
    public void MoreCommandsThanTheLimit_AreMarked()
    {
        PptLimits limits = PptLimits.Default with { MaxGeometryPathCommands = 3, MaxGeometryPaths = 2 };
        CustomGeometry long1 = CustomGeometryReader.Read(Properties([0, 0, 1, 1, 2, 2, 3, 3, 4, 4], [Move, 4, End]), 21600, 21600, limits, out _)!;
        Assert.IsTrue(long1.ExceedsLimit);
        Assert.HasCount(3, long1.Paths.Single().Commands);
    }

    [TestMethod]
    [Requirement("SR-PPT-042")]
    public void CoordinateSpace_AndGuides_PlaceTheVertices()
    {
        // The space 1000 to 3000 by 500 to 1500 is drawn 21600 wide and high; the second vertex takes its x from the first formula.
        byte[] formulas = F.Array16(1, 8, [0, 0x20, 0x47, 0x01, 100, 0, 0, 0]);
        CustomGeometry geometry = Read(
            [1000, 500, int.MinValue, 1500],
            [Move, Line, End],
            (0x0140, 1000),
            (0x0141, 500),
            (0x0142, 3000),
            (0x0143, 1500),
            (0x0147, 1900),
            (0x0156, formulas));

        Assert.AreEqual("M 0 0 L 10800 21600", Paths(geometry));
        Assert.AreEqual("val 1900", geometry.AdjustValues.Single().Formula.ToString());
        Assert.AreEqual("+- adj1 100 0", geometry.Guides[0].Formula.ToString());
    }

    [TestMethod]
    [Requirement("SR-PPT-042")]
    public void ConnectionSites_ComeInFourKinds()
    {
        Assert.IsEmpty(Read([0, 0, 1, 1], null, (0x0158, 0)).ConnectionSites);
        Assert.AreEqual("0 0, 100 0, 100 50", Sites(Read([0, 0, 100, 0, 100, 50], null)));
        Assert.AreEqual("0 0, 200 200, 0 400", Sites(Read(s_curve, [Move, 0x2002, End])));
        Assert.AreEqual("18000 10800, 10800 3600, 3600 10800, 10800 18000", Sites(Read(s_arc, [0xA404, End])));
        Assert.AreEqual("21600 10800, 10800 21600, 0 10800, 10800 0", Sites(Read([0, 0, 1, 1], null, (0x0158, 3))));

        byte[] points = F.Array16(2, 8, F.Numbers(10, 20, 30, 40));
        byte[] angles = F.Array16(2, 4, F.Numbers(F.Fixed(90), F.Fixed(180)));
        EvaluatedGeometry custom = Evaluate(Read([0, 0, 1, 1], null, (0x0158, 2), (0x0151, points), (0x0152, angles)));
        Assert.AreEqual("10 20, 30 40", string.Join(", ", custom.ConnectionSites.Select(static s => Pair(s.X, s.Y))));
    }

    [TestMethod]
    [Requirement("SR-PPT-042")]
    public void TextRectangle_AndHandle_Map()
    {
        // The handle moves the first adjust value along the x axis between 100 and 20000, in the middle of the height.
        byte[] handle = F.Numbers(0x20, 0x100, 2, 0, 0, 100, 20000, int.MinValue, int.MaxValue);
        CustomGeometry geometry = Read(
            [0, 0, 1, 1],
            null,
            (0x0147, 5400),
            (0x0157, F.Array16(1, 16, F.Numbers(100, 200, 20000, 21000))),
            (0x0155, F.Array16(1, 36, handle)));
        EvaluatedRect text = Evaluate(geometry).TextRect;

        Assert.AreEqual((100, 200, 20000, 21000), (text.Left, text.Top, text.Right, text.Bottom));
        var made = (XYHandle)geometry.Handles.Single();
        Assert.AreEqual("adj1", made.GuideX);
        Assert.IsNull(made.GuideY);
        Assert.AreEqual((GeometryValue.Of(100), GeometryValue.Of(20000)), (made.MinX!.Value, made.MaxX!.Value));
        Assert.AreEqual("5400 10800", Pair(Evaluate(geometry).Handles.Single().X, Evaluate(geometry).Handles.Single().Y));
    }

    [TestMethod]
    [Requirement("SR-PPT-042")]
    public void EmptySpace_AndNoVertices_AreNoGeometry()
    {
        Assert.IsNull(CustomGeometryReader.Read(Properties([0, 0, 1, 1], null, (0x0142, 0)), 100, 100, PptLimits.Default, out string? problem));
        Assert.IsNotNull(problem);
        Assert.IsNull(CustomGeometryReader.Read(F.Format(0, false).Properties, 100, 100, PptLimits.Default, out problem));
        Assert.IsNull(problem);
    }

    [TestMethod]
    [Requirement("SR-PPT-041")]
    [DataRow(8, "M 0 0 L 5400 21600 L 16200 21600 L 21600 0 Z")]
    [DataRow(74, null)]
    [DataRow(19, null)]
    [DataRow(23, null)]
    [DataRow(182, null)]
    public void ShapeTypesWithoutAPreset_AreDrawn(int type, string? expected)
    {
        CustomGeometry geometry = LegacyPresetGeometry.Create((ushort)type, static _ => null)!;

        Assert.IsNotEmpty(geometry.Paths);
        Assert.IsNotEmpty(geometry.ConnectionSites);
        if (expected is not null)
        {
            Assert.AreEqual(expected, Paths(geometry));
        }
    }

    private static PowerSharp.Formats.Ppt.Drawing.OfficeArtProperties Properties(int[] vertices, int[]? segments, params (ushort Id, object Value)[] more)
    {
        var properties = new List<(ushort, object)> { (0x0145, F.Array16(vertices.Length / 2, 8, F.Numbers(vertices))) };
        if (segments is not null)
        {
            properties.Add((0x0146, F.Array16(segments.Length, 2, [.. segments.SelectMany(static s => (byte[])[(byte)s, (byte)(s >> 8)])])));
        }

        return F.Format(0, false, [.. properties, .. more]).Properties;
    }

    private static CustomGeometry Read(int[] vertices, int[]? segments, params (ushort Id, object Value)[] more)
    {
        CustomGeometry? geometry = CustomGeometryReader.Read(Properties(vertices, segments, more), 21600, 21600, PptLimits.Default, out string? problem);
        Assert.IsNull(problem);
        return geometry!;
    }

    private static EvaluatedGeometry Evaluate(CustomGeometry geometry)
    {
        return GeometryEvaluator.Evaluate(geometry, new Length(21600), new Length(21600));
    }

    private static string Paths(CustomGeometry geometry)
    {
        return string.Join(" | ", Evaluate(geometry).Paths.Select(static p => string.Join(' ', p.Segments.Select(static s => s.Kind switch
        {
            SegmentKind.MoveTo => "M " + Pair(s.X1, s.Y1),
            SegmentKind.LineTo => "L " + Pair(s.X1, s.Y1),
            SegmentKind.QuadTo => "Q " + Pair(s.X2, s.Y2),
            SegmentKind.CubicTo => "C " + Pair(s.X3, s.Y3),
            _ => "Z",
        }))));
    }

    private static string Sites(CustomGeometry geometry)
    {
        return string.Join(", ", Evaluate(geometry).ConnectionSites.Select(static s => Pair(s.X, s.Y)));
    }

    private static string Pair(double x, double y)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Math.Round(x, 2) + 0.0:0.##} {Math.Round(y, 2) + 0.0:0.##}");
    }
}
