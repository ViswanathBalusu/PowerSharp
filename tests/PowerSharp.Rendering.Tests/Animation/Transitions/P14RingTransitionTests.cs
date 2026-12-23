// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Transitions;
using static PowerSharp.Rendering.Tests.Animation.Transitions.TransitionLook;

namespace PowerSharp.Rendering.Tests.Animation.Transitions;

/// <summary>T20.22.02: ripple and honeycomb.</summary>
[TestClass]
[TestCategory("req:FR-ANI-542")]
[TestCategory("req:FR-ANI-502")]
public sealed class P14RingTransitionTests
{
    [TestMethod]
    [DataRow(RippleOrigin.LeftUp, 0.98, 0.98, 0.02, 0.02)]
    [DataRow(RippleOrigin.RightUp, 0.02, 0.98, 0.98, 0.02)]
    [DataRow(RippleOrigin.LeftDown, 0.98, 0.02, 0.02, 0.98)]
    [DataRow(RippleOrigin.RightDown, 0.02, 0.02, 0.98, 0.98)]
    [DataRow(RippleOrigin.Center, 0.5, 0.5, 0.02, 0.02)]
    public void Ripple_GoesToItsCorner(RippleOrigin origin, double x, double y, double farX, double farY)
    {
        // Measured: "ru" begins at the lower left corner and runs to the upper right one.
        var options = new RippleOptions(origin);
        TransitionLook middle = Of(TransitionKind.Ripple, options, 0.5);
        Assert.AreEqual('I', middle.At(x, y));
        Assert.AreEqual('O', middle.At(farX, farY));
        AssertPassage(TransitionKind.Ripple, options);
    }

    [TestMethod]
    public void Ripple_IsRound()
    {
        // From the middle the ring is as far to the left and right; above it is there first, because the page is wider than high.
        TransitionLook look = Of(TransitionKind.Ripple, new RippleOptions(RippleOrigin.Center), 0.5);
        look.AssertMirrors(look, horizontally: true, vertically: false);
        look.AssertMirrors(look, horizontally: false, vertically: true);
        Assert.IsGreaterThan(look.Share('I', 0, 0.4, 0.3, 0.6), look.Share('I', 0.4, 0, 0.6, 0.3));
    }

    [TestMethod]
    public void Honeycomb_FallsApartAndGathers()
    {
        AssertPassage(TransitionKind.Honeycomb);

        // Measured: at half of the time the old cells are gone past the eye and few new ones are there, small and near the middle.
        TransitionLook middle = Of(TransitionKind.Honeycomb, null, 0.48);
        Assert.AreEqual(0, middle.Share('O'));
        Assert.IsGreaterThan(0.75, middle.Share('K'));
        Assert.IsGreaterThan(0, middle.Share('I', 0.3, 0.3, 0.7, 0.7));
        Assert.AreEqual(0, middle.Share('I', 0, 0, 0.2, 1));
    }
}
