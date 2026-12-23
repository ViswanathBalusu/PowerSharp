// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>Formulas over the place of the shape (T20.18.03, FR-ANI-415).</summary>
[TestClass]
public sealed class ShapeVariableTests
{
    private static readonly Lazy<Presentation> s_deck = new(static () => BuildDeck.Load("team-authored/animations-entrance"));

    // The state of the animated shape at a part of the effect, and its declared center and size in slide fractions.
    private static (double X, double Y, double W, double H, TargetAnimationState State) At(string slideName, double part)
    {
        lock (s_deck)
        {
            Slide slide = s_deck.Value.Slides.First(candidate => candidate.Name == slideName);
            var timeline = SlideTimeline.Compile(slide);
            uint id = timeline.Evaluate(default).Shapes.Keys.Single();
            double width = s_deck.Value.SlideSize.Width.Emu;
            double height = s_deck.Value.SlideSize.Height.Emu;
            double time = timeline.GetStepDuration(1).Milliseconds!.Value * part;
            
            // The rectangle of every slide of the deck lies at (2540000, 1905000) and is 3048000 by 1524000 EMU.
            return (4064000 / width, 2667000 / height, 3048000 / width, 1524000 / height, timeline.At(1, time, id));
        }
    }

    [TestMethod]
    [DataRow(0.0)]
    [DataRow(0.4)]
    [DataRow(1.0)]
    public void FlyIn_FromTheBottom_StartsBelowTheSlide(double part)
    {
        (_, double y, _, double h, TargetAnimationState state) = At("fly-bottom", part);

        // From a center at 1 + h/2, where the top edge touches the bottom of the slide, to the declared center.
        Assert.AreEqual(0, state.Offset.X, 1e-12);
        Assert.AreEqual((1 + (h / 2) - y) * (1 - part), state.Offset.Y, 1e-9);
        Assert.IsTrue(state.IsVisible);
    }

    [TestMethod]
    [DataRow(0.0)]
    [DataRow(0.25)]
    [DataRow(0.6)]
    [DataRow(1.0)]
    public void SpiralIn_FollowsItsFormulas(double part)
    {
        (double x, double y, _, _, TargetAnimationState state) = At("spiral", part);

        double rest = 1 - part;
        double angle = -2 * Math.PI * rest;
        double expectedX = ((Math.Cos(angle) * -x) - (Math.Sin(angle) * (1 - y))) * rest;
        double expectedY = ((Math.Sin(angle) * -x) + (Math.Cos(angle) * (1 - y))) * rest;
        Assert.AreEqual(expectedX, state.Offset.X, 1e-9);
        Assert.AreEqual(expectedY, state.Offset.Y, 1e-9);
        Assert.AreEqual(part, state.ScaleX, 1e-9);
        Assert.AreEqual(part, state.ScaleY, 1e-9);
    }

    [TestMethod]
    public void VariablesWithoutTheSign_AreTheAnimatedPlace()
    {
        // The first effect moves by 0.1 and 0.4 of the way later both run; the second one adds to where the first one is.
        string first = TimelineDeck.Move(1000, "0.1");
        string second = TimelineDeck.Anim("ppt_x", 1000, frames: [(0, "ppt_x+0.3"), (100000, "ppt_x+0.3")]);
        string declared = TimelineDeck.Anim("ppt_x", 1000, frames: [(0, "#ppt_x+0.3"), (100000, "#ppt_x+0.3")]);

        Assert.AreEqual(0.34, Compile(first + second).Offset.X, 1e-12);
        Assert.AreEqual(0.3, Compile(first + declared).Offset.X, 1e-12);

        static TargetAnimationState Compile(string behaviors)
        {
            return TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, behaviors, "emph", 0)))).At(1, 400);
        }
    }

    [TestMethod]
    [DataRow("#ppt_x", 0.2)]
    [DataRow("#ppt_y", 0.2)]
    [DataRow("#ppt_w", 0.2)]
    [DataRow("#ppt_h*2", 0.4)]
    [DataRow("max(#ppt_w,0.75)", 0.75)]
    public void DeclaredPlace_IsAPartOfTheSlide(string formula, double expected)
    {
        TargetAnimationState state = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, TimelineDeck.Anim("ppt_x", 100, frames: [(0, formula), (100000, formula)]), "emph", 0)))).At(1, 50);

        Assert.AreEqual(expected - 0.2, state.Offset.X, 1e-12);
    }
}
