// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Transitions;
using static PowerSharp.Rendering.Tests.Animation.Transitions.TransitionLook;
using static PowerSharp.Rendering.Tests.Animation.Transitions.TransitionProbe;
namespace PowerSharp.Rendering.Tests.Animation.Transitions;

/// <summary>T20.22.05: gallery, conveyor, pan, warp and fly through.</summary>
[TestClass]
[TestCategory("req:FR-ANI-545")]
public sealed class P14MotionTransitionTests
{
    [TestMethod]
    [DataRow(0.1, 0.078)]
    [DataRow(0.3, 0.435)]
    [DataRow(0.5, 0.75)]
    [DataRow(0.8, 0.955)]
    public void Pan_MovesTheContentsByTheMeasuredWay(double p, double way)
    {
        foreach (SideDirection direction in Enum.GetValues<SideDirection>())
        {
            AssertFrame(TransitionKind.Pan, new SideDirectionOptions(direction), p, (x, y) => direction switch
            {
                SideDirection.Left => x + (way * Width) is var from && from < Width ? Out(from, y) : In(from - Width, y),
                SideDirection.Right => x - (way * Width) is var from && from >= 0 ? Out(from, y) : In(from + Width, y),
                SideDirection.Up => y + (way * Height) is var from && from < Height ? Out(x, from) : In(x, from - Height),
                _ => y - (way * Height) is var from && from >= 0 ? Out(x, from) : In(x, from + Height),
            });
        }
    }

    [TestMethod]
    public void GalleryAndConveyor_PassSideBySide()
    {
        foreach (TransitionKind kind in (TransitionKind[])[TransitionKind.Gallery, TransitionKind.Conveyor])
        {
            var toLeft = new LeftRightOptions(LeftRightDirection.Left);
            AssertPassage(kind, toLeft);
            TransitionLook left = Of(kind, toLeft, 0.53);
            Assert.AreEqual('O', left.At(0.1, 0.5), kind.ToString());
            Assert.AreEqual('I', left.At(0.9, 0.5), kind.ToString());
            Of(kind, new LeftRightOptions(LeftRightDirection.Right), 0.53).AssertMirrors(left, horizontally: true, vertically: false);

            // The gallery hangs before black; the conveyor carries the contents over the backgrounds.
            Assert.AreEqual(kind == TransitionKind.Gallery, left.Share('K') > 0, kind.ToString());
        }
    }

    [TestMethod]
    public void WarpAndFlythrough_GoInOrOut()
    {
        foreach (InOutDirection direction in Enum.GetValues<InOutDirection>())
        {
            AssertPassage(TransitionKind.Warp, new InOutOptions(direction));
            AssertPassage(TransitionKind.Flythrough, new FlyThroughOptions(direction, false));
            AssertPassage(TransitionKind.Flythrough, new FlyThroughOptions(direction, true));
        }

        // In: the page that comes is smaller than the frame. Out: it is larger and shrinks to it.
        Assert.IsGreaterThan(0.1, Of(TransitionKind.Warp, new InOutOptions(InOutDirection.In), 0.75).Share('K'));
        Assert.AreEqual(0, Of(TransitionKind.Warp, new InOutOptions(InOutDirection.Out), 0.75).Share('K'));
        Assert.AreEqual(0, Of(TransitionKind.Flythrough, new FlyThroughOptions(InOutDirection.In, false), 0.75).Share('K'));
    }

    [TestMethod]
    public void Bounce_GoesFivePercentTooFar()
    {
        // At 0.8 the overshoot is full. The scale without it is 0.52 + 0.48 * Smooth(0.6 / 0.75).
        double scale = 0.52 + (0.48 * Smooth(0.8)) + 0.05;
        AssertFrame(TransitionKind.Flythrough, new FlyThroughOptions(InOutDirection.In, true), 0.8, (x, y) =>
        {
            (double fromX, double fromY) = (160 + ((x - 160) / scale), 90 + ((y - 90) / scale));
            return fromX is >= 0 and < Width && fromY is >= 0 and < Height ? In(fromX, fromY) : new Seen(default, double.NaN, double.NaN);
        });
    }
}
