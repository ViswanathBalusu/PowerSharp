// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Reference;

/// <summary>Antialiased coverage of random polygons against exact areas (TR-RAS-001, RR-RAS-002, T25.14.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-RAS-001")]
[Requirement("RR-RAS-002")]
public sealed class CoverageReferenceTests
{
    // 10,000 simple polygons: 1,000 for each seed.
    private const int PolygonsPerSeed = 1000;

    // The vertices lie on the 1/256 grid of spec 25 section 6.3 step 1, so the area of the reference is that of the polygon drawn.
    private static double Snap(double value)
    {
        return Math.Round(value * 256.0) / 256.0;
    }

    private static List<(double X, double Y)> Simple(Random random)
    {
        int n = random.Next(3, 65);
        bool convex = random.Next(2) == 0;

        // Sizes from 0.1 to 500 px, log-uniform.
        double radius = 0.05 * Math.Pow(5000, random.NextDouble());
        double cx = radius + 1 + random.NextDouble();
        double cy = radius + 1 + random.NextDouble();
        var points = new List<(double X, double Y)>(n);
        for (int i = 0; i < n; i++)
        {
            // Strictly increasing angles with gaps below half a turn: the polygon is simple.
            double angle = 2 * Math.PI * (i + (random.NextDouble() * 0.45)) / n;
            double r = convex ? radius : radius * (0.2 + (0.8 * random.NextDouble()));
            points.Add((Snap(cx + (r * Math.Cos(angle))), Snap(cy + (r * Math.Sin(angle)))));
        }

        return points;
    }

    private static void AssertCoverage(List<(double X, double Y)> polygon, FillRule rule, string name, double tolerance)
    {
        double right = 0;
        double bottom = 0;
        var path = new PathBuilder();
        for (int i = 0; i < polygon.Count; i++)
        {
            var point = new Vector2((float)polygon[i].X, (float)polygon[i].Y);
            _ = i == 0 ? path.MoveTo(point) : path.LineTo(point);
            right = Math.Max(right, point.X);
            bottom = Math.Max(bottom, point.Y);
        }

        int width = (int)Math.Ceiling(right) + 1;
        int height = (int)Math.Ceiling(bottom) + 1;
        var builder = new DisplayListBuilder(new SizeF(width, height));
        builder.FillPath(builder.AddPath(path.Close().ToPath()), builder.AddPaint(new SolidPaint(new ColorF(1f, 1f, 1f, 1f))), rule);
        byte[] pixels = RasterScene.Render(builder.Build(), width, height);
        double[] areas = ExactCoverage.Grid(polygon, width, height);
        for (int i = 0; i < areas.Length; i++)
        {
            int expected = (int)Math.Round(ExactCoverage.Coverage(areas[i], rule == FillRule.EvenOdd) * 255.0, MidpointRounding.AwayFromZero);
            int actual = pixels[(i * 4) + 3];
            if (Math.Abs(expected - actual) > tolerance)
            {
                Assert.Fail($"{name}, {rule}, pixel ({i % width}, {i / width}): expected {expected}, got {actual}.");
            }
        }
    }

    [TestMethod]
    [Timeout(600_000)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    [DataRow(7)]
    [DataRow(8)]
    [DataRow(9)]
    [DataRow(10)]
    public void RandomSimplePolygons_AreWithinOneStepOfTheExactArea(int seed)
    {
        var random = new Random(seed);
        for (int i = 0; i < PolygonsPerSeed; i++)
        {
            List<(double X, double Y)> polygon = Simple(random);
            AssertCoverage(polygon, (i & 1) == 0 ? FillRule.NonZero : FillRule.EvenOdd, $"seed {seed}, polygon {i}", 1);
        }
    }

    [TestMethod]
    [DataRow(101)]
    [DataRow(102)]
    public void SelfOverlappingPolygons_FollowTheClampedSum(int seed)
    {
        var random = new Random(seed);
        for (int i = 0; i < 100; i++)
        {
            int n = random.Next(4, 13);
            var polygon = new List<(double X, double Y)>(n);
            for (int v = 0; v < n; v++)
            {
                polygon.Add((Snap(1 + (random.NextDouble() * 40)), Snap(1 + (random.NextDouble() * 40))));
            }

            AssertCoverage(polygon, (i & 1) == 0 ? FillRule.NonZero : FillRule.EvenOdd, $"self-overlapping, seed {seed}, polygon {i}", 1);
        }
    }
}
