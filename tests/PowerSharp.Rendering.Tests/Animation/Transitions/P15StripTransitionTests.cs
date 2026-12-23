// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Transitions;
using static PowerSharp.Rendering.Tests.Animation.Transitions.TransitionLook;

namespace PowerSharp.Rendering.Tests.Animation.Transitions;

/// <summary>T20.22.06: fall over, drape, curtains and wind.</summary>
[TestClass]
[TestCategory("req:FR-ANI-560")]
public sealed class P15StripTransitionTests
{
    private static readonly TransitionKind[] s_kinds = [TransitionKind.FallOver, TransitionKind.Drape, TransitionKind.Curtains, TransitionKind.Wind];

    [TestMethod]
    [Timeout(60_000)]
    public void Flags_MirrorTheFrame()
    {
        foreach (TransitionKind kind in s_kinds)
        {
            TransitionLook plain = Of(kind, new PresetTransitionOptions(false, false), 0.5);
            foreach ((bool x, bool y) in ((bool, bool)[])[(true, false), (false, true), (true, true)])
            {
                Of(kind, new PresetTransitionOptions(x, y), 0.5).AssertMirrors(plain, x, y);
                AssertPassage(kind, new PresetTransitionOptions(x, y));
            }

            AssertPassage(kind);
        }
    }

    [TestMethod]
    public void FallOver_FallsToTheBottom()
    {
        TransitionLook look = Of(TransitionKind.FallOver, null, 0.75);
        Assert.AreEqual('I', look.At(0.5, 0.05));
        Assert.AreEqual('O', look.At(0.5, 0.95));
    }

    [TestMethod]
    public void Drape_ComesFromTheTop()
    {
        Assert.AreEqual(1, Of(TransitionKind.Drape, null, 0.2).Share('O'));
        TransitionLook look = Of(TransitionKind.Drape, null, 0.4);
        Assert.AreEqual('I', look.At(0.5, 0.03));
        Assert.AreEqual('O', look.At(0.5, 0.95));
    }

    [TestMethod]
    public void Curtains_OpenInTheMiddleAndLeaveAtTheSides()
    {
        TransitionLook look = Of(TransitionKind.Curtains, null, 0.45);
        Assert.AreEqual('I', look.At(0.5, 0.5));
        Assert.AreEqual('O', look.At(0.1, 0.5));
        Assert.AreEqual('O', look.At(0.9, 0.5));
        Assert.AreEqual(1, Of(TransitionKind.Curtains, null, 0.9).Share('I'));
    }

    [TestMethod]
    public void Wind_BlowsThePageAway()
    {
        // Measured: without inversion the page leaves at the right, with it at the left.
        TransitionLook right = Of(TransitionKind.Wind, new PresetTransitionOptions(false, false), 0.6);
        Assert.AreEqual('I', right.At(0.05, 0.5));
        Assert.AreEqual('O', right.At(0.9, 0.5));
        Assert.AreEqual('O', Of(TransitionKind.Wind, new PresetTransitionOptions(true, false), 0.6).At(0.1, 0.5));
    }
}
