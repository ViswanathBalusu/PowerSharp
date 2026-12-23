// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Animation;
using PowerSharp.Transitions;
using static PowerSharp.Rendering.Tests.Animation.Transitions.TransitionProbe;
namespace PowerSharp.Rendering.Tests.Animation.Transitions;

/// <summary>T20.22.01: flash and reveal.</summary>
[TestClass]
[TestCategory("req:FR-ANI-540")]
[TestCategory("req:FR-ANI-541")]
public sealed class P14OpacityTransitionTests
{
    private static readonly DisplayList s_first = Plain(new ColorF(0.8f, 0.4f, 0, 1));
    private static readonly DisplayList s_second = Plain(new ColorF(0, 0.4f, 1, 1));

    [TestMethod]
    [DataRow(0.08, 230, 179, 128)]
    [DataRow(0.16, 255, 255, 255)]
    [DataRow(0.36, 255, 255, 255)]
    [DataRow(0.685, 128, 179, 255)]
    public void Flash_GoesThroughWhite(double p, int red, int green, int blue)
    {
        // Half of the way to white is reached at 0.08, half of the way back at the middle of 0.37 and 1.
        using RasterImage image = Rasterize(TransitionComposer.Compose(TransitionKind.Flash, new NoTransitionOptions(), p, s_first, s_second));
        AssertPixel(image, 100, 50, red, green, blue);
    }

    [TestMethod]
    public void Reveal_MixesTheBackgroundsAndFadesTheContents()
    {
        // Plain pages have no contents, so what is seen is the background, which goes evenly from one color to the other.
        using RasterImage plain = Rasterize(TransitionComposer.Compose(TransitionKind.Reveal, new RevealOptions(LeftRightDirection.Left, false), 0.5, s_first, s_second));
        AssertPixel(plain, 100, 50, 102, 102, 128);
    }

    [TestMethod]
    public void RevealThroughBlack_IsBlackInTheMiddle()
    {
        foreach (LeftRightDirection direction in (LeftRightDirection[])[LeftRightDirection.Left, LeftRightDirection.Right])
        {
            var options = new RevealOptions(direction, true);
            Assert.AreEqual(1, TransitionLook.Of(TransitionKind.Reveal, options, 0.49).Share('K'));
            TransitionLook.AssertPassage(TransitionKind.Reveal, options);
            using RasterImage frame = Rasterize(TransitionComposer.Compose(TransitionKind.Reveal, options, 0.25, s_first, s_second));

            // Measured: through black the old slide goes first at the side to which the reveal runs.
            int left = frame.GetRowSpan(90)[20 * 4];
            int right = frame.GetRowSpan(90)[300 * 4];
            Assert.AreEqual(direction == LeftRightDirection.Left, left < right, $"{direction}: {left} and {right}");
        }
    }

    private static void AssertPixel(RasterImage image, int x, int y, int red, int green, int blue)
    {
        Span<byte> pixel = image.GetRowSpan(y).Slice(x * 4, 4);
        Assert.AreEqual(red, pixel[0], 2);
        Assert.AreEqual(green, pixel[1], 2);
        Assert.AreEqual(blue, pixel[2], 2);
    }
}
