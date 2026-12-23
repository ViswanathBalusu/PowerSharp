// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Debug;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Transitions;
using static PowerSharp.Rendering.Tests.Animation.Transitions.TransitionProbe;

namespace PowerSharp.Rendering.Tests.Animation.Transitions;

/// <summary>T20.20.01: the contract of the composer.</summary>
[TestClass]
[TestCategory("req:FR-ANI-500")]
[TestCategory("req:FR-ANI-501")]
[TestCategory("req:FR-ANI-503")]
[TestCategory("req:FR-ANI-504")]
[TestCategory("req:FR-ANI-587")]
[TestCategory("req:IR-ANI-008")]
public sealed class TransitionComposerTests
{
    private static readonly TransitionKind[] s_kinds = Enum.GetValues<TransitionKind>();

    [TestMethod]
    public void EveryKind_StartsAndEndsWithThePages()
    {
        foreach (TransitionKind kind in s_kinds)
        {
            Assert.AreSame(Outgoing, Compose(kind, 0));
            Assert.AreSame(Incoming, Compose(kind, 1));
        }
    }

    [TestMethod]
    public void EveryKind_MakesValidFrames()
    {
        foreach (TransitionKind kind in s_kinds)
        {
            foreach (double p in (double[])[0.001, 0.2, 0.25, 0.5, 0.75, 0.8, 0.999])
            {
                DisplayList frame = Compose(kind, p);
                Assert.AreEqual(Incoming.PageSize, frame.PageSize);
                Assert.IsGreaterThan(0, frame.CommandCount, $"{kind} at {p}");

                // The same arguments give the same frame.
                Assert.AreEqual(DisplayListTextWriter.ToText(frame), DisplayListTextWriter.ToText(Compose(kind, p)));
            }
        }
    }

    [TestMethod]
    public void Compose_TakesTheTransitionOfASlide()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        SlideTransition transition = scene.Presentation.Slides[1].GetOrCreateTransition();
        transition.Set(TransitionKind.Push, new SideDirectionOptions(SideDirection.Up));
        DisplayList frame = TransitionComposer.Compose(transition.GetEffective(), 0.3, Outgoing, Incoming);
        Assert.AreEqual(
            DisplayListTextWriter.ToText(TransitionComposer.Compose(TransitionKind.Push, new SideDirectionOptions(SideDirection.Up), 0.3, Outgoing, Incoming)),
            DisplayListTextWriter.ToText(frame));
    }

    [TestMethod]
    public void Fidelity_IsKnownForEveryKind()
    {
        foreach (TransitionKind kind in s_kinds)
        {
            TransitionFidelity fidelity = TransitionComposer.GetFidelity(kind);
            bool isExact = (TransitionFallbacks.IsEcma(kind) || kind == TransitionKind.WheelReverse) && kind is not (TransitionKind.Blinds or TransitionKind.Checker);
            Assert.AreEqual(isExact, fidelity == TransitionFidelity.Exact, kind.ToString());

            // A fallback is a fade.
            if (fidelity == TransitionFidelity.Fallback)
            {
                Assert.AreEqual(DisplayListTextWriter.ToText(Compose(TransitionKind.Fade, 0.3)), DisplayListTextWriter.ToText(Compose(kind, 0.3)));
            }
        }

        Assert.AreEqual(TransitionFidelity.Fallback, TransitionComposer.GetFidelity(TransitionKind.Unknown));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TransitionComposer.GetFidelity((TransitionKind)99));
    }

    [TestMethod]
    public void ReducedMotion_FadesWhatMoves()
    {
        var options = new TransitionComposeOptions { ReducedMotion = true, Seed = 3 };
        string fade = DisplayListTextWriter.ToText(Compose(TransitionKind.Fade, 0.3));
        foreach (TransitionKind kind in s_kinds)
        {
            bool isKept = kind is TransitionKind.None or TransitionKind.Cut or TransitionKind.Dissolve;
            string text = DisplayListTextWriter.ToText(Compose(kind, 0.3, options));

            // Random may pick a dissolve, which stays; the seed of this test picks another kind.
            Assert.AreEqual(!isKept, text == fade, kind.ToString());
        }

        // Fade keeps its own options.
        var through = new ThroughBlackOptions(true);
        Assert.AreEqual(
            DisplayListTextWriter.ToText(TransitionComposer.Compose(TransitionKind.Fade, through, 0.3, Outgoing, Incoming)),
            DisplayListTextWriter.ToText(TransitionComposer.Compose(TransitionKind.Fade, through, 0.3, Outgoing, Incoming, options)));
    }

    [TestMethod]
    public void SmoothStep_StartsAndEndsSlowly()
    {
        Assert.AreEqual(0, TransitionEasing.SmoothStep(0));
        Assert.AreEqual(0.15625, TransitionEasing.SmoothStep(0.25), 1e-12);
        Assert.AreEqual(0.5, TransitionEasing.SmoothStep(0.5), 1e-12);
        Assert.AreEqual(0.84375, TransitionEasing.SmoothStep(0.75), 1e-12);
        Assert.AreEqual(1, TransitionEasing.SmoothStep(1));
        Assert.AreEqual(0.25, TransitionEasing.Ease(TransitionKind.Wipe, 0.25));
        Assert.AreEqual(0.125, TransitionEasing.Ease(TransitionKind.Push, 0.25), 1e-12);
        Assert.AreEqual(0.875, TransitionEasing.Ease(TransitionKind.Push, 0.75), 1e-12);
        Assert.AreEqual(0, TransitionEasing.Sigmoid(0, 0.3, 9));
        Assert.AreEqual(1, TransitionEasing.Sigmoid(1, 0.3, 9));
        Assert.AreEqual(0.5, TransitionEasing.Sigmoid(0.5, 0.5, 9), 1e-12);
        Assert.AreEqual(0.5, TransitionEasing.Part(0.5, 0.25, 0.5));
        Assert.AreEqual(1, TransitionEasing.Part(0.9, 0.25, 0.5));
    }

    [TestMethod]
    public void Pages_WithoutBackground_KeepTheFrameClear()
    {
        var page = new Graphics.Building.DisplayListBuilder(Incoming.PageSize, Incoming.Info, background: null);
        DisplayList empty = page.Build();
        Assert.IsNull(TransitionComposer.Compose(TransitionKind.Push, TransitionFamilies.DefaultOf(TransitionKind.Push), 0.5, empty, empty).Background);
        Assert.IsNotNull(Compose(TransitionKind.Push, 0.5).Background);
    }

    [TestMethod]
    public void Arguments_AreChecked()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        EffectiveTransition transition = scene.Presentation.Slides[0].GetOrCreateTransition().GetEffective();
        Assert.ThrowsExactly<ArgumentNullException>(() => TransitionComposer.Compose(null!, 0, Outgoing, Incoming));
        Assert.ThrowsExactly<ArgumentNullException>(() => TransitionComposer.Compose(transition, 0, null!, Incoming));
        Assert.ThrowsExactly<ArgumentNullException>(() => TransitionComposer.Compose(transition, 0, Outgoing, null!));
        foreach (double wrong in (double[])[-0.01, 1.01, double.NaN])
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TransitionComposer.Compose(transition, wrong, Outgoing, Incoming));
        }

        TransitionComposeOptions.Default.Validate();
    }

    [TestMethod]
    public void Composer_IsAnAdvancedType()
    {
        Assert.AreEqual(EditorBrowsableState.Advanced, typeof(TransitionComposer).GetCustomAttribute<EditorBrowsableAttribute>()!.State);
    }

    // NFR-ANI-005 asks for 1 ms on the reference machine; the bound here only finds a frame that has become much slower on a busy one.
    [TestMethod]
    [TestCategory("req:NFR-ANI-005")]
    public void Frames_AreMadeQuickly()
    {
        DisplayList first = Plain(new ColorF(1, 0, 0, 1));
        DisplayList second = Plain(new ColorF(0, 0, 1, 1));
        foreach (TransitionKind kind in s_kinds)
        {
            double best = double.MaxValue;
            for (int i = 0; i < 8; i++)
            {
                long start = Stopwatch.GetTimestamp();
                _ = TransitionComposer.Compose(kind, TransitionFamilies.DefaultOf(kind), 0.4, first, second);
                best = Math.Min(best, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            }

            Assert.IsLessThan(TransitionComposer.GetFidelity(kind) == TransitionFidelity.Exact ? 5.0 : 25.0, best, kind.ToString());
        }
    }

    private static DisplayList Compose(TransitionKind kind, double progress, TransitionComposeOptions? options = null)
    {
        return TransitionComposer.Compose(kind, TransitionFamilies.DefaultOf(kind), progress, Outgoing, Incoming, options);
    }
}
