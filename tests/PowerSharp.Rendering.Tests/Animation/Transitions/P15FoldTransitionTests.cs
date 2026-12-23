// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Transitions;
using static PowerSharp.Rendering.Tests.Animation.Transitions.TransitionLook;

namespace PowerSharp.Rendering.Tests.Animation.Transitions;

/// <summary>T20.22.08: peel off, the page curls, airplane and origami.</summary>
[TestClass]
[TestCategory("req:FR-ANI-562")]
public sealed class P15FoldTransitionTests
{
    [TestMethod]
    [Timeout(60_000)]
    public void Flags_MirrorTheFrame()
    {
        foreach (TransitionKind kind in (TransitionKind[])[TransitionKind.PeelOff, TransitionKind.PageCurlSingle, TransitionKind.PageCurlDouble, TransitionKind.Airplane, TransitionKind.Origami])
        {
            TransitionLook plain = Of(kind, new PresetTransitionOptions(false, false), 0.4);
            foreach ((bool x, bool y) in ((bool, bool)[])[(true, false), (false, true), (true, true)])
            {
                Of(kind, new PresetTransitionOptions(x, y), 0.4).AssertMirrors(plain, x, y);
            }
        }
    }

    [TestMethod]
    public void PeelOff_LiftsTheLowerRightCorner()
    {
        AssertPassage(TransitionKind.PeelOff);
        TransitionLook look = Of(TransitionKind.PeelOff, null, 0.5);
        Assert.AreEqual('I', look.At(0.98, 0.98));
        Assert.AreEqual('O', look.At(0.02, 0.02));

        // The fold is the line across the diagonal: as far from the corner on both sides.
        Assert.AreEqual(1, Of(TransitionKind.PeelOff, null, 0.85).Share('I'));
    }

    [TestMethod]
    public void PageCurlSingle_GoesToTheLeft()
    {
        AssertPassage(TransitionKind.PageCurlSingle);
        TransitionLook look = Of(TransitionKind.PageCurlSingle, null, 0.65);
        Assert.AreEqual('O', look.At(0.05, 0.5));
        Assert.AreEqual('I', look.At(0.95, 0.5));
    }

    [TestMethod]
    public void PageCurlDouble_TurnsALeafAboutTheMiddle()
    {
        AssertPassage(TransitionKind.PageCurlDouble);

        // First the right half goes, the left one stays; later the left half of the new page is laid on it.
        TransitionLook first = Of(TransitionKind.PageCurlDouble, null, 0.4);
        Assert.AreEqual(1, first.Share('O', 0, 0, 0.45, 1));
        Assert.AreEqual('I', first.At(0.97, 0.5));
        TransitionLook second = Of(TransitionKind.PageCurlDouble, null, 0.7);
        Assert.AreEqual(1, second.Share('I', 0.5, 0, 1, 1));
        Assert.AreEqual('I', second.At(0.4, 0.5));
        Assert.AreEqual('O', second.At(0.03, 0.5));
    }

    [TestMethod]
    public void AirplaneAndOrigami_FoldAndFlyAway()
    {
        foreach (TransitionKind kind in (TransitionKind[])[TransitionKind.Airplane, TransitionKind.Origami])
        {
            double folded = Of(kind, null, 0.2).Share('O');
            Assert.IsGreaterThan(0.1, folded, kind.ToString());
            Assert.IsLessThan(0.6, folded, kind.ToString());
            Assert.IsGreaterThan(0.9, Of(kind, null, 0.98).Share('I'), kind.ToString());
        }

        // Measured: the bird is gone at 0.8 of the time.
        Assert.AreEqual(1, Of(TransitionKind.Origami, null, 0.81).Share('I'));
    }
}
