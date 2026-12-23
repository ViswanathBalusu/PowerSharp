// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Transitions;
using static PowerSharp.Rendering.Tests.Animation.Transitions.TransitionLook;

namespace PowerSharp.Rendering.Tests.Animation.Transitions;

/// <summary>T20.22.04: the kinds whose pages turn in space. Moments and places are those of the videos of PowerPoint.</summary>
[TestClass]
[TestCategory("req:FR-ANI-544")]
[TestCategory("req:FR-ANI-505")]
public sealed class P14FaceTransitionTests
{
    private static readonly TransitionKind[] s_prisms = [TransitionKind.Cube, TransitionKind.Box, TransitionKind.Rotate, TransitionKind.Orbit];

    [TestMethod]
    [Timeout(60_000)]
    public void Prisms_ShowBothFacesInTheMiddle()
    {
        foreach (TransitionKind kind in s_prisms)
        {
            TransitionLook left = Of(kind, new SideDirectionOptions(SideDirection.Left), 0.5);
            Assert.AreEqual('O', left.At(0.35, 0.5), kind.ToString());
            Assert.AreEqual('I', left.At(0.65, 0.5), kind.ToString());
            Of(kind, new SideDirectionOptions(SideDirection.Right), 0.5).AssertMirrors(left, horizontally: true, vertically: false);

            TransitionLook up = Of(kind, new SideDirectionOptions(SideDirection.Up), 0.5);
            Assert.AreEqual('O', up.At(0.5, 0.35), kind.ToString());
            Assert.AreEqual('I', up.At(0.5, 0.65), kind.ToString());
            Of(kind, new SideDirectionOptions(SideDirection.Down), 0.5).AssertMirrors(up, horizontally: false, vertically: true);
            foreach (SideDirection direction in Enum.GetValues<SideDirection>())
            {
                AssertPassage(kind, new SideDirectionOptions(direction));
            }
        }
    }

    [TestMethod]
    public void Prisms_AreNearestWhereTheyAreSeenFrom()
    {
        // The common edge of the outer faces is nearer than their other edges, so it is higher; the inner faces are the other way round.
        TransitionLook cube = Of(TransitionKind.Cube, null, 0.5);
        TransitionLook box = Of(TransitionKind.Box, null, 0.5);
        Assert.IsGreaterThan(cube.Share('O', 0.1, 0, 0.2, 1), cube.Share('O', 0.38, 0, 0.48, 1));
        Assert.IsLessThan(box.Share('O', 0.0, 0, 0.1, 1), box.Share('O', 0.34, 0, 0.44, 1));
    }

    [TestMethod]
    public void ContentOnlyKinds_KeepTheBackground()
    {
        foreach ((TransitionKind kind, TransitionOptions options) in ((TransitionKind, TransitionOptions)[])[
            (TransitionKind.Rotate, new SideDirectionOptions(SideDirection.Left)),
            (TransitionKind.Orbit, new SideDirectionOptions(SideDirection.Left)),
            (TransitionKind.Window, new OrientationOptions(TransitionOrientation.Vertical)),
            (TransitionKind.Ferris, new LeftRightOptions(LeftRightDirection.Left))])
        {
            Assert.AreEqual(0, Of(kind, options, 0.45).Share('K'), kind.ToString());
        }

        Assert.IsGreaterThan(0.1, Of(TransitionKind.Cube, null, 0.45).Share('K'));
        Assert.IsGreaterThan(0.1, Of(TransitionKind.Doors, null, 0.45).Share('K'));
    }

    [TestMethod]
    public void Switch_ChangesTheOrderInTheMiddle()
    {
        AssertPassage(TransitionKind.Switch);
        TransitionLook left = Of(TransitionKind.Switch, new LeftRightOptions(LeftRightDirection.Left), 0.3);
        Assert.AreEqual('O', left.At(0.4, 0.5));
        Of(TransitionKind.Switch, new LeftRightOptions(LeftRightDirection.Right), 0.3).AssertMirrors(left, horizontally: true, vertically: false);
        Assert.AreEqual('I', Of(TransitionKind.Switch, new LeftRightOptions(LeftRightDirection.Left), 0.7).At(0.6, 0.5));
    }

    [TestMethod]
    public void Flip_ShowsOnePageAtATime()
    {
        AssertPassage(TransitionKind.Flip);
        TransitionLook before = Of(TransitionKind.Flip, new LeftRightOptions(LeftRightDirection.Left), 0.4);
        TransitionLook after = Of(TransitionKind.Flip, new LeftRightOptions(LeftRightDirection.Left), 0.52);
        Assert.AreEqual(0, before.Share('I'));
        Assert.AreEqual(0, after.Share('O'));
        Assert.IsGreaterThan(0.2, before.Share('K'));
        Of(TransitionKind.Flip, new LeftRightOptions(LeftRightDirection.Right), 0.4).AssertMirrors(before, horizontally: true, vertically: false);
    }

    [TestMethod]
    public void DoorsAndWindow_OpenInTheMiddle()
    {
        foreach (TransitionKind kind in (TransitionKind[])[TransitionKind.Doors, TransitionKind.Window])
        {
            TransitionLook upright = Of(kind, new OrientationOptions(TransitionOrientation.Vertical), 0.35);
            Assert.AreNotEqual('O', upright.At(0.5, 0.5), kind.ToString());
            Assert.AreEqual('O', upright.At(0.1, 0.5), kind.ToString());
            Assert.AreEqual('O', upright.At(0.9, 0.5), kind.ToString());
            TransitionLook level = Of(kind, new OrientationOptions(TransitionOrientation.Horizontal), 0.35);
            Assert.AreEqual('O', level.At(0.5, 0.05), kind.ToString());
            Assert.AreEqual('O', level.At(0.5, 0.95), kind.ToString());
            AssertPassage(kind, new OrientationOptions(TransitionOrientation.Vertical));
            AssertPassage(kind, new OrientationOptions(TransitionOrientation.Horizontal));
        }
    }

    [TestMethod]
    public void Ferris_TurnsAboutAHubBesideThePage()
    {
        AssertPassage(TransitionKind.Ferris);
        TransitionLook left = Of(TransitionKind.Ferris, new LeftRightOptions(LeftRightDirection.Left), 0.5);
        Of(TransitionKind.Ferris, new LeftRightOptions(LeftRightDirection.Right), 0.5).AssertMirrors(left, horizontally: true, vertically: false);

        // Both pages are partly out of the frame, one at the top and one at the bottom.
        Assert.AreNotEqual(left.Share('O', 0, 0, 1, 0.3) > left.Share('I', 0, 0, 1, 0.3), left.Share('O', 0, 0.7, 1, 1) > left.Share('I', 0, 0.7, 1, 1));
    }
}
