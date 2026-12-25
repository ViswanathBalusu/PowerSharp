// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Resources;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Tests.Animation.Transitions;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Tests.Formats.Pptx.Animation;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Tests.Animation;

/// <summary>T20.03.02: every transition kind, with every value of its options, gives frames and tells how close they are.</summary>
[TestClass]
[TestCategory("req:FR-ANI-500")]
[TestCategory("req:FR-ANI-504")]
[TestCategory("req:FR-ANI-581")]
public sealed class AllTransitionKindsTests
{
    // Written down from the files that PowerPoint reads and the schemas, not from the code under test. No transition and an unknown one have no options.
    private static readonly (TransitionKind Kind, TransitionOptions Options)[] s_cases =
    [
        (TransitionKind.None, new NoTransitionOptions()),
        .. TransitionCases.Ecma().Concat(TransitionCases.PowerPoint2010()).Concat(TransitionCases.PowerPoint2012()).Concat(TransitionCases.Morph()).Select(static item => (item.Kind, item.Options)),
        (TransitionKind.Unknown, new NoTransitionOptions()),
    ];

    [TestMethod]
    public void Cases_HoldEveryKind()
    {
        // 57 kinds with no transition, and the one that is not known.
        TransitionKind[] kinds = [.. s_cases.Select(static item => item.Kind).Distinct().Order()];
        Assert.HasCount(58, kinds);
        CollectionAssert.AreEqual(Enum.GetValues<TransitionKind>(), kinds);
        Assert.HasCount(s_cases.Length, s_cases.Distinct().ToArray());
    }

    [TestMethod]
    public void Frames_OfEveryKindAndOption_AreBalancedAndMeetBothPages()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        foreach ((TransitionKind kind, TransitionOptions options) in s_cases)
        {
            string name = $"{kind} {options}";
            Assert.AreSame(TransitionProbe.Outgoing, Compose(scene, kind, options, 0), name);
            Assert.AreSame(TransitionProbe.Incoming, Compose(scene, kind, options, 1), name);

            DisplayList frame = Compose(scene, kind, options, 0.5);
            AssertBalanced(frame, name);
            Assert.AreEqual(TransitionProbe.Incoming.PageSize, frame.PageSize, name);

            // In the middle both pages have a part in the frame, but a cut has already happened.
            string text = DisplayListTextWriter.ToText(frame);
            Assert.AreEqual(kind is TransitionKind.None or TransitionKind.Cut, text == DisplayListTextWriter.ToText(TransitionProbe.Incoming), name);
            Assert.AreNotEqual(DisplayListTextWriter.ToText(TransitionProbe.Outgoing), text, name);
        }
    }

    [TestMethod]
    public void Options_OfAKindWithItsOwnFrames_AreSeen()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        foreach (IGrouping<TransitionKind, (TransitionKind Kind, TransitionOptions Options)> kind in s_cases.GroupBy(static item => item.Kind))
        {
            if (TransitionComposer.GetFidelity(kind.Key) != TransitionFidelity.Fallback && kind.Key != TransitionKind.Morph)
            {
                string[] frames = [.. kind.Select(item => DisplayListTextWriter.ToText(Compose(scene, item.Kind, item.Options, 0.3)))];
                Assert.HasCount(frames.Length, frames.Distinct().ToArray(), $"Two options of {kind.Key} look the same.");
            }
        }
    }

    [TestMethod]
    public void Fidelity_IsTheDocumentedOne()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        string fade = DisplayListTextWriter.ToText(Compose(scene, TransitionKind.Fade, new ThroughBlackOptions(false), 0.3));
        foreach (IGrouping<TransitionKind, (TransitionKind Kind, TransitionOptions Options)> kind in s_cases.GroupBy(static item => item.Kind))
        {
            TransitionFidelity fidelity = TransitionComposer.GetFidelity(kind.Key);

            // docs/animation/timeline-engine.md: the kinds of ECMA-376 and the reverse wheel follow their definition, and two of them flatten what turns in space.
            if (kind.Key is TransitionKind.Blinds or TransitionKind.Checker)
            {
                Assert.AreEqual(TransitionFidelity.Approximate, fidelity, kind.Key.ToString());
            }
            else if (kind.Key is TransitionKind.None or TransitionKind.WheelReverse || TransitionCases.Ecma().Any(item => item.Kind == kind.Key))
            {
                Assert.AreEqual(TransitionFidelity.Exact, fidelity, kind.Key.ToString());
            }

            // For every kind: what is called a fallback is a fade, and nothing else is one.
            foreach ((TransitionKind _, TransitionOptions options) in kind)
            {
                bool isFade = DisplayListTextWriter.ToText(Compose(scene, kind.Key, options, 0.3)) == fade;
                // Morph needs the two slides and not only their pages, which these frames have.
                bool isFallback = fidelity == TransitionFidelity.Fallback || kind.Key == TransitionKind.Morph || (kind.Key == TransitionKind.Fade && options == new ThroughBlackOptions(false));
                Assert.AreEqual(isFallback, isFade, $"{kind.Key} {options} is {fidelity}.");
            }
        }

        Assert.AreEqual(TransitionFidelity.Fallback, TransitionComposer.GetFidelity(TransitionKind.Unknown));
    }

    [TestMethod]
    public void Timeline_GivesTheProgressOfEachFrame()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        Slide slide = scene.Presentation.Slides[1];
        SlideTransition transition = slide.GetOrCreateTransition();
        transition.Set(TransitionKind.Push, new SideDirectionOptions(SideDirection.Up));
        transition.Duration = TimeSpan.FromMilliseconds(500);
        EffectiveTransition effective = transition.GetEffective();

        AnimationFrame[] frames = [.. SlideTimeline.Compile(slide).EnumerateFrames(new FrameEnumerationOptions { FramesPerSecond = 10 }).TakeWhile(static frame => frame.TransitionProgress is not null)];

        double[] progress = [.. frames.Select(static frame => Math.Round(frame.TransitionProgress!.Value, 9))];
        CollectionAssert.AreEqual((double[])[0, 0.2, 0.4, 0.6, 0.8], progress);
        string[] drawn = [.. frames.Select(frame => DisplayListTextWriter.ToText(TransitionComposer.Compose(effective, frame.TransitionProgress!.Value, TransitionProbe.Outgoing, TransitionProbe.Incoming)))];
        Assert.AreEqual(DisplayListTextWriter.ToText(TransitionProbe.Outgoing), drawn[0]);
        Assert.HasCount(5, drawn.Distinct().ToArray());
    }

    // The way of a caller: the transition is set on the slide and read back from it. The two kinds that cannot be set go in directly.
    private static DisplayList Compose(TestSceneEnvironment scene, TransitionKind kind, TransitionOptions options, double progress)
    {
        if (kind is TransitionKind.None or TransitionKind.Unknown)
        {
            return TransitionComposer.Compose(kind, options, progress, TransitionProbe.Outgoing, TransitionProbe.Incoming);
        }

        SlideTransition transition = scene.Presentation.Slides[1].GetOrCreateTransition();
        transition.Set(kind, options);
        return TransitionComposer.Compose(transition.GetEffective(), progress, TransitionProbe.Outgoing, TransitionProbe.Incoming);
    }

    private static void AssertBalanced(DisplayList frame, string name)
    {
        Assert.IsTrue(ScopeStack.Validate(frame.Commands, out string? error), $"{name}: {error}");
        Assert.AreEqual(0, frame.DroppedCommandCount, name);
        for (int i = 0; i < frame.Resources.SubLists.Count; i++)
        {
            Assert.IsTrue(ScopeStack.Validate(frame.Resources.SubLists[new SubListId(i)].Commands, out error), $"{name}, sub-list {i}: {error}");
        }
    }
}
