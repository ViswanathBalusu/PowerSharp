// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Animation;
using PowerSharp.Transitions;
using static PowerSharp.Rendering.Tests.Animation.Transitions.TransitionProbe;

namespace PowerSharp.Rendering.Tests.Animation.Transitions;

/// <summary>T20.20.06: fade, cut, zoom and newsflash.</summary>
[TestClass]
[TestCategory("req:FR-ANI-515")]
[TestCategory("req:FR-ANI-518")]
[TestCategory("req:FR-ANI-519")]
[TestCategory("req:FR-ANI-530")]
public sealed class OpacityScaleTransitionTests
{
    private static readonly DisplayList s_first = Plain(new ColorF(0.8f, 0.4f, 0, 1));
    private static readonly DisplayList s_second = Plain(new ColorF(0, 0.4f, 1, 1));

    [TestMethod]
    [DataRow(0.25, 172, 102, 40)]
    [DataRow(0.5, 102, 102, 128)]
    [DataRow(0.75, 32, 102, 215)]
    public void Fade_MixesThePages(double p, int red, int green, int blue)
    {
        AssertColor(TransitionKind.Fade, new ThroughBlackOptions(false), p, red, green, blue);
    }

    [TestMethod]
    [DataRow(0.25, 102, 51, 0)]
    [DataRow(0.4, 41, 20, 0)]
    [DataRow(0.5, 0, 0, 0)]
    [DataRow(0.75, 0, 51, 128)]
    public void FadeThroughBlack_DarkensAndLightens(double p, int red, int green, int blue)
    {
        AssertColor(TransitionKind.Fade, new ThroughBlackOptions(true), p, red, green, blue);
    }

    [TestMethod]
    public void Cut_ShowsTheSlideThatComesAtOnce()
    {
        Assert.AreSame(s_second, TransitionComposer.Compose(TransitionKind.Cut, new ThroughBlackOptions(false), 0.01, s_first, s_second));
        Assert.AreSame(s_second, TransitionComposer.Compose(TransitionKind.Cut, new ThroughBlackOptions(true), 0.5, s_first, s_second));
        AssertColor(TransitionKind.Cut, new ThroughBlackOptions(true), 0.01, 0, 0, 0);
        AssertColor(TransitionKind.Cut, new ThroughBlackOptions(true), 0.49, 0, 0, 0);
    }

    [TestMethod]
    public void Zoom_OpensOrClosesABox()
    {
        foreach (double p in Moments)
        {
            AssertFrame(TransitionKind.Zoom, new InOutOptions(InOutDirection.In), p, (x, y) => IsInBox(x, y, 1 - (2 * p)) ? Out(x, y) : In(x, y));
            AssertFrame(TransitionKind.Zoom, new InOutOptions(InOutDirection.Out), p, (x, y) => IsInBox(x, y, (2 * p) - 1) ? In(x, y) : Out(x, y));
        }

        static bool IsInBox(double x, double y, double size)
        {
            return Math.Abs(x - 160) < 160 * size && Math.Abs(y - 90) < 90 * size;
        }
    }

    [TestMethod]
    public void Newsflash_TurnsAndGrows()
    {
        foreach (double q in (double[])[0.3, 0.5, 0.75, 0.9])
        {
            AssertFrame(TransitionKind.Newsflash, null, q, (x, y) => Scaled(x, y, q, 400 * Math.PI / 180 * (1 - q)) is (double inX, double inY) ? In(inX, inY) : Out(x, y));
        }

        // At first it is not opaque yet: 0.1 * 3.4 of the second color.
        AssertColor(TransitionKind.Newsflash, TransitionFamilies.None, 0.1, 160, 90, 135, 102, 87);
    }

    // Goes back from the frame to the page that was scaled and turned clockwise.
    private static (double X, double Y)? Scaled(double x, double y, double scale, double angle)
    {
        (double dx, double dy) = ((x - 160) / scale, (y - 90) / scale);
        double fromX = 160 + (dx * Math.Cos(angle)) + (dy * Math.Sin(angle));
        double fromY = 90 - (dx * Math.Sin(angle)) + (dy * Math.Cos(angle));
        return fromX is >= 0 and < Width && fromY is >= 0 and < Height ? (fromX, fromY) : null;
    }

    private static void AssertColor(TransitionKind kind, TransitionOptions options, double p, int red, int green, int blue)
    {
        AssertColor(kind, options, p, 100, 50, red, green, blue);
    }

    private static void AssertColor(TransitionKind kind, TransitionOptions options, double p, int x, int y, int red, int green, int blue)
    {
        using RasterImage image = Rasterize(TransitionComposer.Compose(kind, options, p, s_first, s_second));
        Span<byte> pixel = image.GetRowSpan(y).Slice(x * 4, 4);
        Assert.AreEqual(red, pixel[0], 2);
        Assert.AreEqual(green, pixel[1], 2);
        Assert.AreEqual(blue, pixel[2], 2);
        Assert.AreEqual(255, pixel[3]);
    }
}
