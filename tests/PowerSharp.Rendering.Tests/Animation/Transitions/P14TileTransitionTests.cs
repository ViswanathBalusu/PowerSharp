// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Debug;
using PowerSharp.Rendering.Animation;
using PowerSharp.Transitions;
using static PowerSharp.Rendering.Tests.Animation.Transitions.TransitionLook;
namespace PowerSharp.Rendering.Tests.Animation.Transitions;

/// <summary>T20.22.03: vortex, shred and glitter.</summary>
[TestClass]
[TestCategory("req:FR-ANI-543")]
[TestCategory("req:FR-ANI-502")]
public sealed class P14TileTransitionTests
{
    [TestMethod]
    [DataRow(SideDirection.Left, 0.75, 0, 1, 1, 0, 0, 0.25, 1)]
    [DataRow(SideDirection.Right, 0, 0, 0.25, 1, 0.75, 0, 1, 1)]
    [DataRow(SideDirection.Up, 0, 0.75, 1, 1, 0, 0, 1, 0.25)]
    [DataRow(SideDirection.Down, 0, 0, 1, 0.25, 0, 0.75, 1, 1)]
    public void Vortex_BeginsWhereTheMotionStarts(SideDirection direction, double left, double top, double right, double bottom, double farLeft, double farTop, double farRight, double farBottom)
    {
        var options = new SideDirectionOptions(direction);
        TransitionLook look = Of(TransitionKind.Vortex, options, 0.2);
        Assert.IsGreaterThan(look.Share('K', farLeft, farTop, farRight, farBottom) + 0.3, look.Share('K', left, top, right, bottom));
        Assert.IsGreaterThan(0.9, Of(TransitionKind.Vortex, options, 0.5).Share('K'));
        AssertPassage(TransitionKind.Vortex, options);
    }

    [TestMethod]
    [DataRow(SideDirection.Left, 0, 0, 0.25, 1, 0.75, 0, 1, 1)]
    [DataRow(SideDirection.Right, 0.75, 0, 1, 1, 0, 0, 0.25, 1)]
    [DataRow(SideDirection.Up, 0, 0, 1, 0.25, 0, 0.75, 1, 1)]
    [DataRow(SideDirection.Down, 0, 0.75, 1, 1, 0, 0, 1, 0.25)]
    public void Glitter_BeginsAtTheSideOfItsDirection(SideDirection direction, double left, double top, double right, double bottom, double farLeft, double farTop, double farRight, double farBottom)
    {
        foreach (GlitterPattern pattern in Enum.GetValues<GlitterPattern>())
        {
            // Measured: "r" begins at the right edge, unlike the directions of the other kinds.
            var options = new GlitterOptions(direction, pattern);
            TransitionLook look = Of(TransitionKind.Glitter, options, 0.5);
            Assert.IsGreaterThan(0.6, look.Share('I', left, top, right, bottom), $"{options}");
            Assert.IsGreaterThan(0.6, look.Share('O', farLeft, farTop, farRight, farBottom), $"{options}");
            AssertPassage(TransitionKind.Glitter, options);
        }
    }

    [TestMethod]
    public void Shred_ChangesThePagesWhileThePiecesAreApart()
    {
        foreach (ShredPattern pattern in Enum.GetValues<ShredPattern>())
        {
            var inward = new ShredOptions(InOutDirection.In, pattern);
            var outward = new ShredOptions(InOutDirection.Out, pattern);
            AssertPassage(TransitionKind.Shred, inward);
            AssertPassage(TransitionKind.Shred, outward);
            TransitionLook before = Of(TransitionKind.Shred, inward, 0.55);
            TransitionLook after = Of(TransitionKind.Shred, inward, 0.6);

            // A blended edge of a piece can look like the other page.
            Assert.IsLessThan(0.04, before.Share('I'));
            Assert.IsLessThan(0.04, after.Share('O'));
            Assert.IsGreaterThan(0.2, before.Share('K'));

            // In: the pieces go away from the eye, so the edges of the frame are black; out: they come toward it.
            Assert.IsGreaterThan(Of(TransitionKind.Shred, outward, 0.55).Share('K', 0, 0, 0.06, 1), before.Share('K', 0, 0, 0.06, 1));
        }
    }

    [TestMethod]
    public void Seed_ChoosesTheTiles()
    {
        foreach (TransitionKind kind in (TransitionKind[])[TransitionKind.Vortex, TransitionKind.Shred, TransitionKind.Glitter, TransitionKind.Honeycomb, TransitionKind.Fracture, TransitionKind.Crush])
        {
            Assert.AreEqual(Text(kind, 1), Text(kind, 1), kind.ToString());
            Assert.AreNotEqual(Text(kind, 1), Text(kind, 2), kind.ToString());
        }

        static string Text(TransitionKind kind, int seed)
        {
            var options = new TransitionComposeOptions { Seed = seed };
            return DisplayListTextWriter.ToText(TransitionComposer.Compose(kind, TransitionFamilies.DefaultOf(kind), 0.3, TransitionProbe.Outgoing, TransitionProbe.Incoming, options));
        }
    }
}
