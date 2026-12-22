// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Conversion.Tests.Queries;

/// <summary>Frames are whole points (12700 EMU each), so that the expected page points are worked out by hand.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-107")]
public sealed class ShapePathConversionTests
{
    // 10 pt, 20 pt, 100 pt by 50 pt.
    private static readonly Rect2D s_frame = QueryDeck.Rect(127_000, 254_000, 1_270_000, 635_000);

    [TestMethod]
    public void CurvesAndMultipleFigures_ScaleIntoTheFrameAndComeBack()
    {
        var source = new GeometryPath(100, 50, PathFillMode.Normal, stroke: true, extrusionOk: true, [
            new MoveToCommand(At(0, 0)),
            new LineToCommand(At(100, 0)),
            new QuadraticBezierToCommand(At(100, 50), At(50, 50)),
            new CubicBezierToCommand(At(40, 40), At(20, 30), At(0, 50)),
            new CloseCommand(),
            new MoveToCommand(At(10, 10)),
            new LineToCommand(At(20, 20)),
        ]);

        Path page = ShapePathConversions.ToPathGeometry(source, s_frame);

        CollectionAssert.AreEqual(
            new[] { PathVerb.MoveTo, PathVerb.LineTo, PathVerb.QuadTo, PathVerb.CubicTo, PathVerb.Close, PathVerb.MoveTo, PathVerb.LineTo },
            page.Verbs.ToArray());
        CollectionAssert.AreEqual(
            new Vector2[] { new(10, 20), new(110, 20), new(110, 70), new(60, 70), new(50, 60), new(30, 50), new(10, 70), new(20, 30), new(30, 40) },
            page.Points.ToArray());

        GeometryPath back = ShapePathConversions.FromPathGeometry(page, s_frame);

        Assert.AreEqual(1_270_000L, back.Width);
        Assert.AreEqual(635_000L, back.Height);
        Assert.HasCount(7, back.Commands);
        Assert.AreEqual(new LineToCommand(At(1_270_000, 0)), back.Commands[1]);
        Assert.AreEqual(new QuadraticBezierToCommand(At(1_270_000, 635_000), At(635_000, 635_000)), back.Commands[2]);
        Assert.IsInstanceOfType<CloseCommand>(back.Commands[4]);
        Assert.AreEqual(page, ShapePathConversions.ToPathGeometry(back, s_frame));
    }

    [TestMethod]
    public void AnArc_BecomesCubicsBetweenItsEnds_AndRoundTrips()
    {
        // A quarter circle of radius 50 pt from its rightmost point (100, 0) clockwise to (50, 50) in frame coordinates.
        var source = new GeometryPath(0, 0, PathFillMode.Normal, stroke: true, extrusionOk: true, [
            new MoveToCommand(At(1_270_000, 0)),
            new ArcToCommand(GeometryValue.Of(635_000), GeometryValue.Of(635_000), GeometryValue.Of(0), GeometryValue.Of(5_400_000)),
        ]);

        Path page = ShapePathConversions.ToPathGeometry(source, s_frame);

        Assert.AreEqual(PathVerb.CubicTo, page.Verbs[^1]);
        Assert.IsLessThan(0.001f, Vector2.Distance(new Vector2(60, 70), page.Points[^1]));
        GeometryPath back = ShapePathConversions.FromPathGeometry(page, s_frame);
        // The way back is quantised to whole EMU.
        Path again = ShapePathConversions.ToPathGeometry(back, s_frame);
        CollectionAssert.AreEqual(page.Verbs.ToArray(), again.Verbs.ToArray());
        for (int i = 0; i < page.PointCount; i++)
        {
            Assert.IsLessThan(1f / 12700f, Vector2.Distance(page.Points[i], again.Points[i]));
        }
    }

    [TestMethod]
    public void GuidesOfTheGeometry_AreResolved_ForTheChosenPath()
    {
        var geometry = new CustomGeometry(
            [],
            [new GeometryGuide("mid", GuideFormula.Parse("*/ w 1 2"))],
            [],
            [],
            null,
            [
                new GeometryPath(0, 0, PathFillMode.Normal, true, true, [new MoveToCommand(At(0, 0))]),
                new GeometryPath(0, 0, PathFillMode.Normal, true, true, [
                    new MoveToCommand(At(0, 0)),
                    new LineToCommand(new GeometryPoint(GeometryValue.Guide("mid"), GeometryValue.Guide("h"))),
                ]),
            ]);

        Path page = ShapePathConversions.ToPathGeometry(geometry, 1, s_frame);

        Assert.AreEqual(new Vector2(60, 70), page.Points[1]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ShapePathConversions.ToPathGeometry(geometry, 2, s_frame));
    }

    private static GeometryPoint At(long x, long y)
    {
        return new GeometryPoint(GeometryValue.Of(x), GeometryValue.Of(y));
    }
}
