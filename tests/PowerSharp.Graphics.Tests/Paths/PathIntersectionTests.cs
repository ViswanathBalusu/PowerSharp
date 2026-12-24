// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics.Paths;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Paths;

/// <summary>Tests of <see cref="PathIntersection"/> (T31.16.07). With the tolerance 0.1 the grid step is 2^-8, so whole numbers come out unchanged.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-299")]
public sealed class PathIntersectionTests
{
    private const float Tolerance = 0.1f;

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void OverlappingRectangles_GiveTheirCommonPart(bool sameDirection)
    {
        Path second = sameDirection ? Polygon((20, 10), (60, 10), (60, 30), (20, 30)) : Polygon((20, 10), (20, 30), (60, 30), (60, 10));
        Assert.AreEqual("20,10 40,10 40,20 20,20", Text((Polygon((0, 0), (40, 0), (40, 20), (0, 20)), FillRule.NonZero), (second, FillRule.NonZero)));
    }

    [TestMethod]
    public void ThreeAreas_GiveWhatAllOfThemCover()
    {
        Assert.AreEqual("20,20 30,20 30,40 20,40", Text((Square(0, 0, 40), FillRule.NonZero), (Square(20, 0, 40), FillRule.NonZero), (Polygon((0, 20), (30, 20), (30, 60), (0, 60)), FillRule.EvenOdd)));
    }

    [TestMethod]
    public void AreasThatOnlyTouch_GiveNothing()
    {
        Assert.AreEqual("", Text((Square(0, 0, 20), FillRule.NonZero), (Square(20, 0, 20), FillRule.NonZero)));
        Assert.AreEqual("", Text((Square(0, 0, 20), FillRule.NonZero), (Square(50, 50, 20), FillRule.NonZero)));
        Assert.AreEqual("", Text((Square(0, 0, 20), FillRule.NonZero), (Path.Empty, FillRule.NonZero)));
    }

    [TestMethod]
    public void TheRuleOfEachArea_DecidesAboutItsHoles()
    {
        // Two squares in the same direction: a hole under the even-odd rule only.
        Path ring = Polygons([(0, 0), (60, 0), (60, 60), (0, 60)], [(20, 20), (40, 20), (40, 40), (20, 40)]);
        Path half = Polygon((0, 0), (30, 0), (30, 60), (0, 60));
        Assert.AreEqual("0,0 30,0 30,60 0,60", Text((ring, FillRule.NonZero), (half, FillRule.NonZero)));
        Assert.AreEqual("0,0 30,0 30,20 20,20 20,40 30,40 30,60 0,60", Text((ring, FillRule.EvenOdd), (half, FillRule.NonZero)));
    }

    [TestMethod]
    public void ATriangleAndABar_CutAtTheirCrossings()
    {
        // The sides of the triangle are y = 2x and y = 80 - 2x + 40.
        Assert.AreEqual("10,20 50,20 40,40 20,40", Text((Polygon((0, 0), (60, 0), (30, 60)), FillRule.NonZero), (Polygon((0, 20), (90, 20), (90, 40), (0, 40)), FillRule.NonZero)));
    }

    [TestMethod]
    public void TheTolerance_IsChecked()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PathIntersection.Intersect([(Square(0, 0, 1), FillRule.NonZero)], 0, CancellationToken.None));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PathIntersection.Intersect([(Square(0, 0, 1), FillRule.NonZero)], float.NaN, CancellationToken.None));
    }

    private static string Text(params (Path Path, FillRule Rule)[] areas)
    {
        Path common = PathIntersection.Intersect(areas, Tolerance, CancellationToken.None);
        List<string> contours = [];
        foreach (Subpath contour in common.EnumerateSubpaths())
        {
            contours.Add(string.Join(' ', contour.Points.ToArray().Select(static p => FormattableString.Invariant($"{p.X},{p.Y}"))));
        }

        return string.Join(" | ", contours);
    }

    private static Path Square(float x, float y, float size)
    {
        return Polygon((x, y), (x + size, y), (x + size, y + size), (x, y + size));
    }

    private static Path Polygon(params (float X, float Y)[] corners)
    {
        return Polygons(corners);
    }

    private static Path Polygons(params (float X, float Y)[][] contours)
    {
        var builder = new PathBuilder();
        foreach ((float X, float Y)[] corners in contours)
        {
            _ = builder.MoveTo(new Vector2(corners[0].X, corners[0].Y));
            foreach ((float x, float y) in corners.Skip(1))
            {
                _ = builder.LineTo(new Vector2(x, y));
            }

            _ = builder.Close();
        }

        return builder.ToPath();
    }
}
