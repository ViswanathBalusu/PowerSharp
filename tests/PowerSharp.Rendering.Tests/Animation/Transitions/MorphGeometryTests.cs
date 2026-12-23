// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Scene;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Tests.Animation.Transitions;

/// <summary>T20.23.02: the geometry between two shapes.</summary>
[TestClass]
[TestCategory("req:FR-ANI-572")]
public sealed class MorphGeometryTests
{
    // Read from a video that PowerPoint 16.0 build 20625 exported: a square of 150 points becomes a triangle, seen where 0.493 of the way is done.
    // The vertices are in points from the corner of the box; a pixel of the video has 3 points.
    [TestMethod]
    public void SquareToTriangle_HasTheVerticesOfPowerPoint()
    {
        Vector2[] measured = [new(2, 78), new(106, 20), new(115, 27), new(131, 113), new(100, 149), new(55, 149)];

        Vector2[] vertices = Vertices(PresetShape.Rectangle, PresetShape.Triangle, 0.493);

        Assert.HasCount(measured.Length, vertices);
        for (int i = 0; i < measured.Length; i++)
        {
            Assert.IsLessThan(5, Vector2.Distance(measured[i], vertices[i]), $"vertices {string.Join(' ', vertices)}");
        }
    }

    [TestMethod]
    public void SquareToTriangle_GivesEachSideAnEqualShare()
    {
        // The square has breaks at 0, 1/4, 1/2 and 3/4 of the way and the triangle at 0, 1/3 and 2/3. In the middle of the morph each vertex is
        // half way between the two points at its break, for example (100, 0) and three quarters up the left side of the triangle for the second one.
        Vector2[] expected = [new(0, 50), new((100 + 37.5f) / 2, 12.5f), new((100 + 50) / 2f, 100 / 6f), new((100 + 75) / 2f, 75), new((100 + (100 / 3f)) / 2, 100), new(75 / 2f, 100)];
        Vector2[] vertices = Vertices(PresetShape.Rectangle, PresetShape.Triangle, 0.5, 100);
        Assert.HasCount(expected.Length, vertices);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.IsLessThan(0.01, Vector2.Distance(expected[i], vertices[i]), $"vertices {string.Join(' ', vertices)}");
        }
    }

    [TestMethod]
    public void Ends_AreTheTwoOutlines()
    {
        foreach (PresetShape other in (PresetShape[])[PresetShape.Ellipse, PresetShape.Star5, PresetShape.Heart, PresetShape.Hexagon, PresetShape.RoundRectangle])
        {
            var from = PresetGeometry.Create(PresetShape.Rectangle);
            var to = PresetGeometry.Create(other);
            var size = new SizeF(200, 100);
            MorphGeometry way = MorphGeometry.Between(from, size, to, size)!;
            Assert.IsFalse(way.HasSingles);
            AssertSame(ShapeOutline.Of(from, size).Whole, ShapeOutline.Of(way.Mix(0).Outgoing, size).Whole);
            AssertSame(ShapeOutline.Of(to, size).Whole, ShapeOutline.Of(way.Mix(1).Incoming, size).Whole);
        }
    }

    [TestMethod]
    public void EqualGeometries_StayAsTheyAre()
    {
        var geometry = PresetGeometry.Create(PresetShape.RoundRectangle);
        MorphGeometry way = MorphGeometry.Between(geometry, new SizeF(100, 100), PresetGeometry.Create(PresetShape.RoundRectangle), new SizeF(300, 100))!;
        Assert.AreEqual(geometry, way.Mix(0.3).Outgoing);
        Assert.AreEqual(geometry, way.Mix(0.3).Incoming);
    }

    [TestMethod]
    public void ThePathsHaveToCorrespond()
    {
        var size = new SizeF(100, 100);
        Assert.IsNull(MorphGeometry.Between(PresetGeometry.Create(PresetShape.Rectangle), size, PresetGeometry.Create(PresetShape.Line), size));
        Assert.IsNull(MorphGeometry.Between(PresetGeometry.Create(PresetShape.Rectangle), size, PresetGeometry.Create(PresetShape.Cube), size));
    }

    [TestMethod]
    public void AHole_GrowsWhileTheLooksAreCrossFaded()
    {
        using var probe = new MorphProbe();
        AutoShape first = AnimatedSceneProbe.AddFilled(probe.First, 100, 100, 200, 200);
        AutoShape second = AnimatedSceneProbe.AddFilled(probe.Second, 100, 100, 200, 200);
        first.Name = second.Name = "!!same";
        second.Geometry = PresetGeometry.Create(PresetShape.Donut);

        // The ring of the donut has a quarter of its box, so its hole has a radius of 50 points; in the middle of the way it has 25 and is half filled.
        using RasterImage image = probe.Draw(MorphProbe.Middle);
        Assert.AreEqual(0.5, image.AlphaOfRed(200, 200), 0.02);
        Assert.AreEqual(0.5, image.AlphaOfRed(222, 200), 0.02);
        Assert.AreEqual(1, image.AlphaOfRed(229, 200), 0.02);
        Assert.AreEqual(1, image.AlphaOfRed(200, 120), 0.02);
    }

    private static Vector2[] Vertices(PresetShape from, PresetShape to, double s, float side = 150)
    {
        var size = new SizeF(side, side);
        MorphGeometry way = MorphGeometry.Between(PresetGeometry.Create(from), size, PresetGeometry.Create(to), size)!;
        return ShapeOutline.Of(way.Mix(s).Outgoing, size).Whole.Points.ToArray();
    }

    // The two cover each other: the area of either and of both together is the same.
    private static void AssertSame(Graphics.Paths.Path expected, Graphics.Paths.Path actual)
    {
        using RasterImage first = Draw(expected);
        using RasterImage second = Draw(actual);
        for (int y = 0; y < first.Height; y++)
        {
            for (int x = 0; x < first.Width; x++)
            {
                Assert.AreEqual(first.At(x, y).Red, second.At(x, y).Red, 26, $"at {x}, {y}");
            }
        }

        static RasterImage Draw(Graphics.Paths.Path path)
        {
            var builder = new DisplayListBuilder(new SizeF(200, 100));
            builder.FillPath(builder.AddPath(path), builder.AddPaint(new SolidPaint(new ColorF(0, 0, 0, 1))));
            return MorphProbe.Draw(builder.Build());
        }
    }
}
