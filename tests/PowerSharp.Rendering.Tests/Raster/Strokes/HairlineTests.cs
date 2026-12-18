// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paths;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Strokes;

/// <summary>
/// Hairlines (T25.02.02, FR-RAS-111, RR-RAS-006, FR-RAS-114): strokes of width 0 drawn as bands one device pixel wide whatever the
/// transform, with flat caps and miter joins. Expected values come from the geometry of a one-pixel band: its exact area per pixel,
/// one pixel of area per unit of device length, and the corner square that a miter adds.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-111")]
[Requirement("RR-RAS-006")]
[Requirement("FR-RAS-114")]
public sealed class HairlineTests
{
    private static Path Line(params Vector2[] points)
    {
        return StrokeSurface.Line(points);
    }

    // ------------------------------------------------------------------ width

    [TestMethod]
    [DataRow(0.0)]
    [DataRow(0.25)]
    [DataRow(0.5)]
    public void AHorizontalHairline_CoversOnePixelInEveryColumn(double offset)
    {
        using var surface = new StrokeSurface();
        float y = 50f + (float)offset;

        surface.Draw(StrokeSurface.Page(Line(new Vector2(20f, y), new Vector2(80f, y)), StrokeStyle.Hairline));

        // The band is [20, 80] x [y - 0.5, y + 0.5]: one pixel of area in every column it crosses, none outside its end points.
        for (int x = 20; x < 80; x++)
        {
            Assert.AreEqual(255, surface.ColumnSum(x), 2, $"column {x}");
            for (int row = 45; row < 56; row++)
            {
                double expected = StrokeSurface.ExactCoverage(x, row, 20.0, y - 0.5, 80.0, y + 0.5);
                Assert.AreEqual(expected, surface.Alpha(x, row), 1.0, $"{x},{row}");
            }
        }

        Assert.AreEqual(0, surface.ColumnSum(19), "nothing before the start point");
        Assert.AreEqual(0, surface.ColumnSum(80), "nothing beyond the end point");
    }

    [TestMethod]
    public void AThirtyDegreeHairline_HasOnePixelOfAreaPerUnitOfLength()
    {
        using var surface = new StrokeSurface();
        var start = new Vector2(15.3f, 20.1f);
        var end = new Vector2(start.X + (70f * MathF.Cos(MathF.PI / 6f)), start.Y + (70f * MathF.Sin(MathF.PI / 6f)));

        surface.Draw(StrokeSurface.Page(Line(start, end), StrokeStyle.Hairline));

        double length = Vector2.Distance(start, end);
        Assert.AreEqual(length, surface.TotalCoverage(), length * 0.01);
    }

    [TestMethod]
    public void ACircularHairline_HasOnePixelOfAreaPerUnitOfCircumference()
    {
        using var surface = new StrokeSurface();
        var circle = new PathBuilder()
            .MoveTo(new Vector2(80f, 50f))
            .ArcTo(new Vector2(50f, 50f), new Vector2(30f, 30f), 0f, 0f, 2f * MathF.PI)
            .Close()
            .ToPath();

        surface.Draw(StrokeSurface.Page(circle, StrokeStyle.Hairline));

        double circumference = 2.0 * Math.PI * 30.0;
        Assert.AreEqual(circumference, surface.TotalCoverage(), circumference * 0.01);
    }

    [TestMethod]
    public void TheBandIsTheSameUnderScalesAndSkews()
    {
        // The same device line y = 50.25 from x = 20 to 80, reached through different transforms; every coordinate maps to the same
        // float, so the surfaces must be identical byte for byte.
        byte[] reference = Render(Line(new Vector2(20f, 50.25f), new Vector2(80f, 50.25f)), Matrix3x2.Identity);

        CollectionAssert.AreEqual(reference, Render(Line(new Vector2(200f, 502.5f), new Vector2(800f, 502.5f)), Matrix3x2.CreateScale(0.1f)), "0.1x");
        CollectionAssert.AreEqual(reference, Render(Line(new Vector2(2f, 5.025f), new Vector2(8f, 5.025f)), Matrix3x2.CreateScale(10f)), "10x");
        CollectionAssert.AreEqual(reference, Render(Line(new Vector2(200f, 5.025f), new Vector2(800f, 5.025f)), Matrix3x2.CreateScale(0.1f, 10f)), "0.1 x 10");

        // x' = x + 0.5 y: a horizontal line stays horizontal and moves by 0.5 y = 25.125.
        var skew = new Matrix3x2(1f, 0f, 0.5f, 1f, 0f, 0f);
        CollectionAssert.AreEqual(reference, Render(Line(new Vector2(-5.125f, 50.25f), new Vector2(54.875f, 50.25f)), skew), "skew");
    }

    [TestMethod]
    public void ASkewedHairline_IsOnePixelWideAcrossItsDeviceDirection()
    {
        using var surface = new StrokeSurface();

        // The vertical user line x = 40, y 20..80 under x' = x + 0.5 y runs from (50, 20) to (80, 80), sqrt(30^2 + 60^2) long.
        var skew = new Matrix3x2(1f, 0f, 0.5f, 1f, 0f, 0f);
        surface.Draw(StrokeSurface.Page(Line(new Vector2(40f, 20f), new Vector2(40f, 80f)), StrokeStyle.Hairline, skew));

        double length = Math.Sqrt((30.0 * 30.0) + (60.0 * 60.0));
        Assert.AreEqual(length, surface.TotalCoverage(), length * 0.01);
    }

    [TestMethod]
    public void AScaledHairlineKeepsItsWidthWhileItsLengthScales()
    {
        using var surface = new StrokeSurface();

        // The user line (2, 5.05) to (8, 5.05) under a 10x scale is 60 device pixels long and still one pixel wide.
        surface.Draw(StrokeSurface.Page(Line(new Vector2(2f, 5.05f), new Vector2(8f, 5.05f)), StrokeStyle.Hairline, Matrix3x2.CreateScale(10f)));

        Assert.AreEqual(60.0, surface.TotalCoverage(), 0.6);
        for (int x = 20; x < 80; x++)
        {
            Assert.AreEqual(255, surface.ColumnSum(x), 2, $"column {x}");
        }
    }

    [TestMethod]
    public void WithoutAntialiasing_EveryColumnHasOneFullPixel()
    {
        using var surface = new StrokeSurface(antialias: false);

        // The band [49.75, 50.75] holds the centre of row 50 only.
        surface.Draw(StrokeSurface.Page(Line(new Vector2(20f, 50.25f), new Vector2(80f, 50.25f)), StrokeStyle.Hairline));

        for (int x = 0; x < StrokeSurface.Size; x++)
        {
            bool inside = x is >= 20 and < 80;
            Assert.AreEqual(inside ? 255 : 0, surface.ColumnSum(x), $"column {x}");
            Assert.AreEqual(inside ? 255 : 0, surface.Alpha(x, 50), $"column {x}");
        }
    }

    // ------------------------------------------------------------------ caps and joins

    [TestMethod]
    public void TheCornerOfAHairlineIsAMiter_WhateverTheCapAndJoinOfTheStyle()
    {
        using var surface = new StrokeSurface();

        // Round joins and square caps in the style; a hairline still has flat caps and a miter join.
        var style = new StrokeStyle(0f, StrokeCap.Square, StrokeJoin.Round);
        surface.Draw(StrokeSurface.Page(Line(new Vector2(20f, 20f), new Vector2(60f, 20f), new Vector2(60f, 60f)), style));

        // The bands [20, 60] x [19.5, 20.5] and [59.5, 60.5] x [20, 60] plus the miter square [60, 60.5] x [19.5, 20] at the outer
        // corner: a quarter of pixel (60, 19), and an area of 40 + 40 - 0.25 + 0.25 = 80 (the bands overlap in [59.5, 60] x [20, 20.5]).
        Assert.AreEqual(64, surface.Alpha(60, 19), 1);
        Assert.AreEqual(0, surface.Alpha(19, 20), "the start is flat, not square");
        Assert.AreEqual(0, surface.Alpha(60, 60), "the end is flat, not square");
        Assert.AreEqual(80.0, surface.TotalCoverage(), 80.0 * 0.005);
    }

    [TestMethod]
    public void PastTheMiterLimitTheCornerOfAHairlineIsABevel()
    {
        using var surface = new StrokeSurface();

        // A right angle has 1 / sin(45 deg) = 1.414 > 1: with miter limit 1 the corner square is cut along its diagonal to the triangle
        // (60, 19.5), (60.5, 20), (60, 20), an eighth of pixel (60, 19).
        var style = new StrokeStyle(0f, miterLimit: 1f);
        surface.Draw(StrokeSurface.Page(Line(new Vector2(20f, 20f), new Vector2(60f, 20f), new Vector2(60f, 60f)), style));

        Assert.AreEqual(32, surface.Alpha(60, 19), 1);
        Assert.AreEqual(79.875, surface.TotalCoverage(), 79.875 * 0.005);
    }

    [TestMethod]
    public void TheMiterOfAHairlineIsMeasuredInDevicePixels()
    {
        using var surface = new StrokeSurface();

        // The same corner as above drawn under a 4x scale from user (5, 5), (15, 5), (15, 15): the miter square stays a quarter pixel.
        surface.Draw(StrokeSurface.Page(Line(new Vector2(5f, 5f), new Vector2(15f, 5f), new Vector2(15f, 15f)), StrokeStyle.Hairline, Matrix3x2.CreateScale(4f)));

        Assert.AreEqual(64, surface.Alpha(60, 19), 1);
        Assert.AreEqual(80.0, surface.TotalCoverage(), 80.0 * 0.005);
    }

    // ------------------------------------------------------------------ dashes

    [TestMethod]
    public void DashesOfAHairlineAreMeasuredInUserSpace_SoTheyScaleWithTheTransform()
    {
        using var surface = new StrokeSurface();
        var style = new StrokeStyle(0f, dashArray: [4f, 4f]);

        // The user line (10, 25.25) to (40, 25.25) under a 2x scale is the device line y = 50.5 from 20 to 80, so the band fills row
        // 50 exactly. Dashes of 4 user points are 8 pixels long: [20, 28], [36, 44], [52, 60] and [68, 76].
        surface.Draw(StrokeSurface.Page(Line(new Vector2(10f, 25.25f), new Vector2(40f, 25.25f)), style, Matrix3x2.CreateScale(2f)));

        for (int x = 0; x < StrokeSurface.Size; x++)
        {
            bool inDash = x is (>= 20 and < 28) or (>= 36 and < 44) or (>= 52 and < 60) or (>= 68 and < 76);
            Assert.AreEqual(inDash ? 255 : 0, surface.Alpha(x, 50), $"{x}");
            Assert.AreEqual(inDash ? 255 : 0, surface.ColumnSum(x), $"{x}");
        }
    }

    [TestMethod]
    public void DashesOfAHairlineStartAtTheOffset()
    {
        using var surface = new StrokeSurface();
        var style = new StrokeStyle(0f, StrokeCap.Square, dashArray: [10f, 5f], dashOffset: 4f);

        // The pattern starts 4 into its first dash: [20, 26], gap [26, 31], [31, 41], gap [41, 46], [46, 56], gap, [61, 71], gap,
        // [76, 80]; the square cap of the style is not used.
        surface.Draw(StrokeSurface.Page(Line(new Vector2(20f, 50.5f), new Vector2(80f, 50.5f)), style));

        for (int x = 0; x < StrokeSurface.Size; x++)
        {
            bool inDash = x is (>= 20 and < 26) or (>= 31 and < 41) or (>= 46 and < 56) or (>= 61 and < 71) or (>= 76 and < 80);
            Assert.AreEqual(inDash ? 255 : 0, surface.ColumnSum(x), $"{x}");
        }
    }

    private static byte[] Render(Path path, Matrix3x2 transform)
    {
        using var surface = new StrokeSurface();
        surface.Draw(StrokeSurface.Page(path, StrokeStyle.Hairline, transform));
        return surface.AlphaPlane();
    }
}
