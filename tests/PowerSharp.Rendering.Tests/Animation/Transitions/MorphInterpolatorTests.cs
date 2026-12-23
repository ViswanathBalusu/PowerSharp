// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Animation;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Tests.Animation.Transitions;

/// <summary>T20.23.01: place, size, angle, colors and line of matched shapes.</summary>
[TestClass]
[TestCategory("req:FR-ANI-571")]
public sealed class MorphInterpolatorTests
{
    [TestMethod]
    [DataRow(0.25)]
    [DataRow(0.5)]
    [DataRow(0.75)]
    public void PlaceSizeAndColor_GoEvenlyWithTheEasedProgress(double p)
    {
        using var probe = new MorphProbe();
        _ = AnimatedSceneProbe.AddFilled(probe.First, 40, 60, 100, 50, 200, 0, 0);
        _ = AnimatedSceneProbe.AddFilled(probe.Second, 240, 160, 200, 150, 0, 0, 100);

        double s = MorphProbe.Ease(p);
        using RasterImage image = probe.Draw(p);
        (int left, int top, int right, int bottom) = MorphProbe.Bounds(image);
        Assert.AreEqual(40 + (200 * s), left, 1);
        Assert.AreEqual(60 + (100 * s), top, 1);
        Assert.AreEqual(100 + (100 * s), right - left, 2);
        Assert.AreEqual(50 + (100 * s), bottom - top, 2);
        (byte red, byte green, byte blue) = image.At((left + right) / 2, (top + bottom) / 2);
        Assert.AreEqual(200 * (1 - s), red, 1);
        Assert.AreEqual(0, green);
        Assert.AreEqual(100 * s, blue, 1);
    }

    [TestMethod]
    [DataRow(350, 10, 0.5, 0)]
    [DataRow(10, 350, 0.25, 5)]
    [DataRow(0, 90, 0.5, 45)]
    [DataRow(80, 200, 0.5, 140)]
    public void Angle_TakesTheShorterArc(double from, double to, double s, double expected)
    {
        MorphBox first = Box(from, isMirrored: false);
        MorphBox second = Box(to, isMirrored: false);
        MorphBox between = MorphBox.Between(first, second, s).Outgoing;
        Assert.AreEqual(0, Math.IEEERemainder((between.Angle * 180 / Math.PI) - expected, 360), 1e-3);
    }

    [TestMethod]
    public void Box_KeepsItsMatrix()
    {
        foreach (bool isMirrored in (bool[])[false, true])
        {
            foreach (double degrees in (double[])[0, 30, 90, 200])
            {
                MorphBox box = Box(degrees, isMirrored);
                var back = MorphBox.Of(box.ToMatrix(), box.Size);
                Assert.AreEqual(box.X, back.X, 1e-3);
                Assert.AreEqual(box.Y, back.Y, 1e-3);
                Assert.AreEqual(isMirrored, back.FlipsX);
                Assert.AreEqual(0, Math.IEEERemainder(box.Angle - back.Angle, 2 * Math.PI), 1e-4);
            }
        }
    }

    [TestMethod]
    public void OpacityAndLine_GoEvenly()
    {
        using var probe = new MorphProbe();
        AutoShape first = AnimatedSceneProbe.AddFilled(probe.First, 100, 100, 100, 100);
        AutoShape second = AnimatedSceneProbe.AddFilled(probe.Second, 100, 100, 100, 100);
        second.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(255, 0, 0).WithAlpha(Ratio.FromFraction(0.5)));
        first.Format.Line = new LineProperties(Length.FromPoints(4), fill: Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)));
        second.Format.Line = new LineProperties(Length.FromPoints(12), fill: Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)));

        // In the middle the fill has an alpha of 0.75 and the line a width of 8 points, half of it outside.
        using RasterImage image = probe.Draw(MorphProbe.Middle);
        Assert.AreEqual(0.75, image.AlphaOfRed(150, 150), 0.01);
        Assert.AreEqual(96, MorphProbe.Bounds(image).Left);
        Assert.AreEqual((0, 0, 0), image.At(98, 150));
    }

    [TestMethod]
    public void Ends_AreTheSlides()
    {
        using var probe = new MorphProbe();
        _ = AnimatedSceneProbe.AddFilled(probe.First, 40, 60, 100, 50, 200, 0, 0);
        _ = AnimatedSceneProbe.AddFilled(probe.Second, 240, 160, 200, 150, 0, 0, 100);
        using RasterImage start = probe.Draw(0);
        using RasterImage end = probe.Draw(1);
        Assert.AreEqual((40, 60, 140, 110), MorphProbe.Bounds(start));
        Assert.AreEqual((200, 0, 0), start.At(90, 80));
        Assert.AreEqual((240, 160, 440, 310), MorphProbe.Bounds(end));
        Assert.AreEqual((0, 0, 100), end.At(340, 230));
    }

    private static MorphBox Box(double degrees, bool isMirrored)
    {
        return new MorphBox(200, 150, 80, 40, degrees * Math.PI / 180, isMirrored, FlipsY: false);
    }
}
