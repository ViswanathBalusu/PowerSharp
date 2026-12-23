// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Transitions;
using static PowerSharp.Rendering.Tests.Animation.Transitions.TransitionLook;

namespace PowerSharp.Rendering.Tests.Animation.Transitions;

/// <summary>T20.22.07: prestige, fracture and crush.</summary>
[TestClass]
[TestCategory("req:FR-ANI-561")]
[TestCategory("req:FR-ANI-502")]
public sealed class P15TileTransitionTests
{
    [TestMethod]
    [Timeout(60_000)]
    public void Flags_MirrorTheFrame()
    {
        foreach (TransitionKind kind in (TransitionKind[])[TransitionKind.Prestige, TransitionKind.Fracture, TransitionKind.Crush])
        {
            TransitionLook plain = Of(kind, new PresetTransitionOptions(false, false), 0.6);
            foreach ((bool x, bool y) in ((bool, bool)[])[(true, false), (false, true), (true, true)])
            {
                Of(kind, new PresetTransitionOptions(x, y), 0.6).AssertMirrors(plain, x, y);
            }
        }

        AssertPassage(TransitionKind.Prestige);
        AssertPassage(TransitionKind.Fracture);
    }

    [TestMethod]
    public void Prestige_IsPulledUpAfterAPause()
    {
        Assert.AreEqual(1, Of(TransitionKind.Prestige, null, 0.24).Share('O'));
        TransitionLook look = Of(TransitionKind.Prestige, null, 0.66);
        Assert.AreEqual('I', look.At(0.5, 0.95));
        Assert.IsGreaterThan(look.Share('O', 0, 0.6, 1, 1), look.Share('O', 0, 0, 1, 0.4));
        Assert.AreEqual(1, Of(TransitionKind.Prestige, null, 0.8).Share('I'), 0.02);
    }

    [TestMethod]
    public void Fracture_FallsOutOfTheFrame()
    {
        Assert.IsGreaterThan(0.75, Of(TransitionKind.Fracture, null, 0.2).Share('O'));
        TransitionLook look = Of(TransitionKind.Fracture, null, 0.65);
        Assert.IsGreaterThan(look.Share('O', 0, 0, 1, 0.3), look.Share('O', 0, 0.5, 1, 1));
        Assert.AreEqual(1, Of(TransitionKind.Fracture, null, 0.98).Share('I'), 0.03);
    }

    [TestMethod]
    public void Crush_MakesABallAndDropsIt()
    {
        // Measured: the ball is complete at 0.56 and is about as wide as a third of the page.
        TransitionLook ball = Of(TransitionKind.Crush, null, 0.56);
        Assert.AreEqual('O', ball.At(0.47, 0.5));
        Assert.AreEqual(1, ball.Share('I', 0, 0, 0.2, 1));
        Assert.AreEqual(1, ball.Share('I', 0.75, 0, 1, 1));
        TransitionLook dropped = Of(TransitionKind.Crush, null, 0.95);
        Assert.AreEqual(1, dropped.Share('I', 0, 0, 1, 0.5));
        Assert.IsGreaterThan(0, dropped.Share('O', 0.3, 0.8, 0.65, 1));
    }
}
