// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paths;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Strokes;

/// <summary>
/// Dashes, caps on dashes and the miter-to-bevel fallback on rendered surfaces (T25.02.04, FR-RAS-113, FR-RAS-114, RR-RAS-005). The
/// expected dash intervals are walked out here from the pattern and the offset, and the extra area of a miter over a bevel is
/// (w/2)² × (1 ÷ tan(θ/2) − sin(θ) ÷ 2), the kite of the miter less the triangle of the bevel.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-113")]
[Requirement("FR-RAS-114")]
[Requirement("RR-RAS-005")]
public sealed class DashJoinTests
{
    // A horizontal 2-pixel stroke on the band [49, 51], from x = 10.25 to 90.25, with dashes of 8 on 4.
    private const float Start = 10.25f;
    private const float End = 90.25f;
    private const float Dash = 8f;
    private const float Gap = 4f;

    private static Path Line(params Vector2[] points)
    {
        return StrokeSurface.Line(points);
    }

    // The dashes of the pattern [Dash, Gap] on [Start, End], walked from the offset taken modulo the pattern, negative offsets counted
    // back from the end of the pattern.
    private static List<(double Left, double Right)> ExpectedDashes(double offset)
    {
        double period = Dash + Gap;
        double phase = ((offset % period) + period) % period;
        var dashes = new List<(double Left, double Right)>();
        double x = Start;
        while (x < End)
        {
            bool inDash = phase < Dash;
            double remaining = inDash ? Dash - phase : period - phase;
            double next = Math.Min(x + remaining, End);
            if (inDash)
            {
                dashes.Add((x, next));
            }

            phase = inDash ? Dash : 0.0;
            x = next;
        }

        return dashes;
    }

    // ------------------------------------------------------------------ dash offsets

    [TestMethod]
    [DataRow(0f)]
    [DataRow(3f)]
    [DataRow(-3f)]
    [DataRow(27f)]
    [DataRow(-27f)]
    public void DashesStartAtTheOffset(float offset)
    {
        using var surface = new StrokeSurface();
        var style = new StrokeStyle(2f, StrokeCap.Flat, StrokeJoin.Miter, StrokeStyle.DefaultMiterLimit, [Dash, Gap], offset);

        surface.Draw(StrokeSurface.Page(Line(new Vector2(Start, 50f), new Vector2(End, 50f)), style));

        List<(double Left, double Right)> dashes = ExpectedDashes(offset);

        // Every pixel of the band within one 8-bit step of the area that the dashes cover of it.
        for (int x = 0; x < StrokeSurface.Size; x++)
        {
            double expected = 0.0;
            foreach ((double left, double right) in dashes)
            {
                expected += StrokeSurface.ExactCoverage(x, 49, left, 49.0, right, 51.0);
            }

            Assert.AreEqual(expected, surface.Alpha(x, 49), 1.0, $"{x},49");
            Assert.AreEqual(surface.Alpha(x, 49), surface.Alpha(x, 50), $"{x},50");
        }

        // The on length of every dash is the covered area of the pixels it touches; the off length between two dashes is the uncovered
        // area of the pixels the gap touches, whose outer parts belong to the dashes. Both within half a pixel.
        for (int i = 0; i < dashes.Count; i++)
        {
            double on = 0.0;
            for (int x = (int)Math.Floor(dashes[i].Left); x < (int)Math.Ceiling(dashes[i].Right); x++)
            {
                on += surface.Alpha(x, 49) / 255.0;
            }

            Assert.AreEqual(dashes[i].Right - dashes[i].Left, on, 0.5, $"dash {i}");
            if (i + 1 < dashes.Count)
            {
                double off = 0.0;
                for (int x = (int)Math.Floor(dashes[i].Right); x < (int)Math.Ceiling(dashes[i + 1].Left); x++)
                {
                    off += 1.0 - (surface.Alpha(x, 49) / 255.0);
                }

                Assert.AreEqual(dashes[i + 1].Left - dashes[i].Right, off, 0.5, $"gap {i}");
            }
        }

        Assert.IsNotEmpty(dashes);
    }

    [TestMethod]
    public void AnOffsetBeyondThePatternIsTakenModuloItsLength()
    {
        using var inside = new StrokeSurface();
        using var beyond = new StrokeSurface();
        using var negative = new StrokeSurface();
        Path path = Line(new Vector2(Start, 50f), new Vector2(End, 50f));

        // 3, 3 + 2 x 12 and 3 - 12 are the same place in the pattern of length 12.
        inside.Draw(StrokeSurface.Page(path, new StrokeStyle(2f, dashArray: [Dash, Gap], dashOffset: 3f)));
        beyond.Draw(StrokeSurface.Page(path, new StrokeStyle(2f, dashArray: [Dash, Gap], dashOffset: 27f)));
        negative.Draw(StrokeSurface.Page(path, new StrokeStyle(2f, dashArray: [Dash, Gap], dashOffset: -9f)));

        CollectionAssert.AreEqual(inside.AlphaPlane(), beyond.AlphaPlane());
        CollectionAssert.AreEqual(inside.AlphaPlane(), negative.AlphaPlane());
    }

    [TestMethod]
    public void EverySubpathRestartsThePatternAtTheOffset()
    {
        using var surface = new StrokeSurface();
        var path = new PathBuilder()
            .MoveTo(new Vector2(10f, 30f)).LineTo(new Vector2(57f, 30f))
            .MoveTo(new Vector2(10f, 70f)).LineTo(new Vector2(57f, 70f))
            .ToPath();

        surface.Draw(StrokeSurface.Page(path, new StrokeStyle(2f, dashArray: [Dash, Gap], dashOffset: 3f)));

        // The pattern does not carry over from the first subpath (47 long, ending inside a dash) to the second.
        for (int x = 0; x < StrokeSurface.Size; x++)
        {
            Assert.AreEqual(surface.Alpha(x, 29), surface.Alpha(x, 69), $"{x}");
        }

        Assert.AreEqual(255, surface.Alpha(10, 29), "both start 3 into the first dash");
        Assert.AreEqual(0, surface.Alpha(16, 29), "and leave it after 5");
    }

    // ------------------------------------------------------------------ caps on dashes

    [TestMethod]
    public void SquareCapsExtendEveryDashOnlyWithCapsOnDashes()
    {
        Path path = Line(new Vector2(10f, 50f), new Vector2(64f, 50f));
        using var capped = new StrokeSurface();
        using var uncapped = new StrokeSurface();

        // Dashes of 6 on 6 from x = 10: [10, 16], [22, 28], [34, 40], [46, 52] and [58, 64], the last ending on the end of the path.
        capped.Draw(StrokeSurface.Page(path, new StrokeStyle(2f, StrokeCap.Square, dashArray: [6f, 6f], capsOnDashes: true)));
        uncapped.Draw(StrokeSurface.Page(path, new StrokeStyle(2f, StrokeCap.Square, dashArray: [6f, 6f], capsOnDashes: false)));

        // With caps on dashes every dash grows by half the width, 1 pixel, at both ends; without, only the ends of the path do.
        for (int x = 0; x < StrokeSurface.Size; x++)
        {
            bool cappedDash = x is (>= 9 and < 17) or (>= 21 and < 29) or (>= 33 and < 41) or (>= 45 and < 53) or (>= 57 and < 65);
            bool uncappedDash = x is (>= 9 and < 16) or (>= 22 and < 28) or (>= 34 and < 40) or (>= 46 and < 52) or (>= 58 and < 65);
            Assert.AreEqual(cappedDash ? 255 : 0, capped.Alpha(x, 49), $"capped {x}");
            Assert.AreEqual(uncappedDash ? 255 : 0, uncapped.Alpha(x, 49), $"uncapped {x}");
        }
    }

    // ------------------------------------------------------------------ miter limit

    [TestMethod]
    public void JustPastTheMiterLimitTheJoinIsABevel()
    {
        // The switch for limit 10 is at 1 / sin(theta / 2) = 10, theta = 2 asin(0.1) = 11.478 deg; 11.3 deg gives 10.155.
        byte[] miter = RenderJoin(11.3, StrokeJoin.Miter, out _);
        byte[] bevel = RenderJoin(11.3, StrokeJoin.Bevel, out _);

        CollectionAssert.AreEqual(bevel, miter);
    }

    [TestMethod]
    public void JustWithinTheMiterLimitTheJoinIsAMiter()
    {
        // 11.7 deg gives 1 / sin(5.85 deg) = 9.808, within the limit: the miter tip lies 9.808 pixels from the vertex.
        const double Theta = 11.7;
        byte[] miter = RenderJoin(Theta, StrokeJoin.Miter, out Vector2 tip);
        byte[] bevel = RenderJoin(Theta, StrokeJoin.Bevel, out _);

        // The pixel one pixel short of the tip, along the bisector, is in the miter and not in the bevel.
        double half = Theta * Math.PI / 360.0;
        int tipX = (int)Math.Floor(tip.X - Math.Cos(half));
        int tipY = (int)Math.Floor(tip.Y + Math.Sin(half));
        Assert.IsGreaterThan(0, (int)miter[(tipY * StrokeSurface.Size) + tipX], "the tip pixel is drawn");
        Assert.AreEqual(0, bevel[(tipY * StrokeSurface.Size) + tipX], "the bevel cuts it off");

        // The miter adds the kite less the bevel triangle: (w/2)^2 (1 / tan(theta/2) - sin(theta) / 2) with w = 2.
        double extra = (1.0 / Math.Tan(half)) - (Math.Sin(2.0 * half) / 2.0);
        double difference = 0.0;
        for (int i = 0; i < miter.Length; i++)
        {
            difference += (miter[i] - bevel[i]) / 255.0;
        }

        Assert.AreEqual(extra, difference, 0.2);
    }

    // A 2-pixel stroke from (20, 50) to the vertex (70, 50) and back out at the angle theta (degrees) between the two segments, with
    // miter limit 10. The tip of a miter lies on the outer bisector, (w/2) / sin(theta/2) from the vertex.
    private static byte[] RenderJoin(double thetaDegrees, StrokeJoin join, out Vector2 tip)
    {
        double theta = thetaDegrees * Math.PI / 180.0;
        var vertex = new Vector2(70f, 50f);
        var end = new Vector2(vertex.X - (float)(50.0 * Math.Cos(theta)), vertex.Y + (float)(50.0 * Math.Sin(theta)));
        double reach = 1.0 / Math.Sin(theta / 2.0);
        tip = new Vector2(vertex.X + (float)(reach * Math.Cos(theta / 2.0)), vertex.Y - (float)(reach * Math.Sin(theta / 2.0)));

        using var surface = new StrokeSurface();
        surface.Draw(StrokeSurface.Page(Line(new Vector2(20f, 50f), vertex, end), new StrokeStyle(2f, StrokeCap.Flat, join, 10f)));
        return surface.AlphaPlane();
    }
}
