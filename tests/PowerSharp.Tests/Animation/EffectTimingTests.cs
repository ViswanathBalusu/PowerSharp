// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Animation;

namespace PowerSharp.Tests.Animation;

/// <summary>When effects start and how they run (T20.11.05).</summary>
[TestClass]
[Requirement("FR-ANI-151")]
[Requirement("FR-ANI-270")]
[Requirement("FR-ANI-271")]
[Requirement("FR-ANI-272")]
[Requirement("FR-ANI-273")]
[Requirement("SR-ANI-213")]
[Requirement("SR-ANI-214")]
[Requirement("SR-ANI-215")]
public sealed class EffectTimingTests
{
    // The durations are changed for fourteen presets, to a time without and one with a fraction.
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [DataRow("duration", 30)]
    [DataRow("delay", 4)]
    [DataRow("repeat", 5)]
    [DataRow("repeatfor", 1)]
    [DataRow("reverse", 4)]
    [DataRow("rewind", 3)]
    [DataRow("restart", 9)]
    [DataRow("speed", 5)]
    [DataRow("accelerate", 4)]
    [DataRow("decelerate", 3)]
    public void AChange_GivesWhatPowerPointWrote(string command, int atLeast)
    {
        EditDeck.Compare(command, atLeast);
    }

    [TestMethod]
    public void ANewEffect_HasTheTimesOfItsPreset()
    {
        EffectTiming timing = Create(EffectType.Fade, out Presentation presentation).Timing;
        using (presentation)
        {
            Assert.AreEqual(TimeSpan.Zero, timing.Delay);
            Assert.AreEqual(TimeSpan.FromMilliseconds(500), timing.Duration);
            Assert.AreEqual(EffectRepeat.None, timing.Repeat);
            Assert.AreEqual(TimeNodeRestart.Always, timing.Restart);
            Assert.AreEqual(Ratio.FromPercent(100), timing.Speed);
            Assert.AreEqual(Ratio.FromPercent(0), timing.Accelerate);
            Assert.AreEqual(Ratio.FromPercent(0), timing.Decelerate);
            Assert.IsFalse(timing.Rewind);
            Assert.IsFalse(timing.AutoReverse);
            Assert.IsFalse(timing.IsMixed);
        }
    }

    [TestMethod]
    public void EveryValue_ComesBack_AndSettingItAgainChangesNothing()
    {
        AnimationEffect effect = Create(EffectType.Fly, out Presentation presentation);
        using (presentation)
        {
            EffectTiming timing = effect.Timing;
            Action[] settings =
            [
                () => timing.Delay = TimeSpan.FromMilliseconds(250), () => timing.Duration = TimeSpan.FromSeconds(2), () => timing.Repeat = EffectRepeat.Count(2.5), () => timing.Rewind = true,
                () => timing.AutoReverse = true, () => timing.Restart = TimeNodeRestart.Never, () => timing.Speed = Ratio.FromPercent(150), () => timing.Accelerate = Ratio.FromPercent(60),
                () => timing.Decelerate = Ratio.FromPercent(40),
            ];
            foreach (Action set in settings)
            {
                long version = presentation.Version;
                set();
                Assert.AreEqual(version + 1, presentation.Version);
                set();
                Assert.AreEqual(version + 1, presentation.Version);
            }

            using Presentation loaded = AnimationDeck.Load(AnimationDeck.Save(presentation));
            EffectTiming read = loaded.Slides[0].Timing!.MainSequence.Effects[0].Timing;
            Assert.AreEqual(TimeSpan.FromMilliseconds(250), read.Delay);
            Assert.AreEqual(TimeSpan.FromSeconds(2), read.Duration);
            Assert.AreEqual(EffectRepeat.Count(2.5), read.Repeat);
            Assert.IsTrue(read.Rewind);
            Assert.IsTrue(read.AutoReverse);
            Assert.AreEqual(TimeNodeRestart.Never, read.Restart);
            Assert.AreEqual(Ratio.FromPercent(150), read.Speed);
            Assert.AreEqual(Ratio.FromPercent(60), read.Accelerate);
            Assert.AreEqual(Ratio.FromPercent(40), read.Decelerate);
        }
    }

    // The markup is that of the deck team-authored/animations-repeats, see corpus/animation/timing/README.md.
    [TestMethod]
    public void ARepeatWithoutACount_EndsWithTheNextClickOrTheSlide()
    {
        AnimationEffect effect = Create(EffectType.Fade, out Presentation presentation);
        using (presentation)
        {
            effect.Timing.Repeat = EffectRepeat.UntilNextClick;
            TimeCondition end = effect.Node.Timing.EndConditions.Single();
            Assert.AreEqual(TriggerEvent.OnNext, end.Event);
            Assert.AreEqual(ElementReference.ForSlide(), end.Target);
            Assert.AreEqual(RepeatCount.Indefinite, effect.Node.Timing.RepeatCount);
            Assert.AreEqual(EffectRepeat.UntilNextClick, effect.Timing.Repeat);

            effect.Timing.Repeat = EffectRepeat.UntilEndOfSlide;
            Assert.IsEmpty(effect.Node.Timing.EndConditions);
            Assert.AreEqual(RepeatCount.Indefinite, effect.Node.Timing.RepeatCount);
            Assert.AreEqual(EffectRepeat.UntilEndOfSlide, effect.Timing.Repeat);

            effect.Timing.Repeat = EffectRepeat.For(TimeSpan.FromSeconds(3));
            Assert.IsNull(effect.Node.Timing.RepeatCount);
            Assert.AreEqual(EffectRepeat.For(TimeSpan.FromSeconds(3)), effect.Timing.Repeat);

            effect.Timing.Repeat = EffectRepeat.None;
            Assert.IsNull(effect.Node.Timing.RepeatDuration);
            Assert.AreEqual(EffectRepeat.None, effect.Timing.Repeat);
        }
    }

    [TestMethod]
    public void AnEffectWithoutAnEnd_CanGetOneAndLoseIt()
    {
        AnimationEffect effect = Create(EffectType.Transparency, out Presentation presentation);
        using (presentation)
        {
            Assert.IsNull(effect.Timing.Duration);
            effect.Timing.Duration = TimeSpan.FromSeconds(3);
            Assert.AreEqual(TimeSpan.FromSeconds(3), effect.Timing.Duration);
            effect.Timing.Duration = null;
            Assert.IsNull(effect.Timing.Duration);
            Assert.IsTrue(effect.MatchesTemplate);
        }
    }

    [TestMethod]
    public void ValuesThatNoFileCanHave_AreRefused()
    {
        EffectTiming timing = Create(EffectType.Fade, out Presentation presentation).Timing;
        using (presentation)
        {
            timing.Accelerate = Ratio.FromPercent(70);
            long version = presentation.Version;
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => timing.Decelerate = Ratio.FromPercent(31));
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => timing.Accelerate = Ratio.FromPercent(-1));
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => timing.Speed = Ratio.FromPercent(0));
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => timing.Duration = TimeSpan.Zero);
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => timing.Delay = TimeSpan.FromSeconds(-1));
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => timing.Delay = TimeSpan.MaxValue);
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => timing.Restart = TimeNodeRestart.Unknown);
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => EffectRepeat.Count(0));
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => EffectRepeat.For(TimeSpan.Zero));
            Assert.AreEqual(version, presentation.Version);
        }
    }

    [TestMethod]
    public void TimesOfBehaviors_CountWhenAllAgree_AndAreMixedOtherwise()
    {
        using Presentation same = Read(" repeatCount=\"2000\"", " repeatCount=\"2000\"");
        AnimationEffect effect = same.Slides[0].Timing!.MainSequence.Effects[0];
        Assert.IsFalse(effect.Timing.IsMixed);
        Assert.AreEqual(EffectRepeat.Count(2), effect.Timing.Repeat);

        // A new value goes to the effect, and the behaviors lose theirs, which would add to it.
        effect.Timing.Repeat = EffectRepeat.Count(4);
        Assert.AreEqual(RepeatCount.FromCount(4), effect.Node.Timing.RepeatCount);
        Assert.IsTrue(effect.Behaviors.All(static behavior => behavior.Timing.RepeatCount is null));

        using Presentation mixed = Read(" repeatCount=\"2000\"", "");
        effect = mixed.Slides[0].Timing!.MainSequence.Effects[0];
        Assert.IsTrue(effect.Timing.IsMixed);
        Assert.AreEqual(EffectRepeat.None, effect.Timing.Repeat);

        // A flash of the catalog has a behavior that goes back, which is how it looks.
        AnimationEffect pulse = Create(EffectType.FlashBulb, out Presentation presentation);
        using (presentation)
        {
            Assert.IsFalse(pulse.Timing.IsMixed);
            Assert.IsFalse(pulse.Timing.AutoReverse);
        }
    }

    private static AnimationEffect Create(EffectType type, out Presentation presentation)
    {
        presentation = TargetDeck.Create();
        Shape shape = presentation.Slides[0].Shapes.FindById(2)!;
        return presentation.Slides[0].GetOrCreateTiming().MainSequence.AddEffect(shape, EffectPresets.Resolve(type), EffectTrigger.OnClick);
    }

    private static Presentation Read(string first, string second)
    {
        string behaviors = string.Concat(new (string First, int Id)[] { (first, 6), (second, 7) }.Select(static item =>
            "<p:animRot by=\"60000\"><p:cBhvr><p:cTn id=\"" + item.Id + "\" dur=\"500\"" + item.First + "/><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl><p:attrNameLst><p:attrName>r</p:attrName></p:attrNameLst></p:cBhvr></p:animRot>"));
        string effect = TimingFixtures.Par("id=\"5\" presetID=\"0\" presetClass=\"emph\" fill=\"hold\" nodeType=\"clickEffect\"", "<p:stCondLst><p:cond delay=\"0\"/></p:stCondLst><p:childTnLst>" + behaviors + "</p:childTnLst>");
        return TargetDeck.Create(TimingFixtures.Timing(TimingFixtures.MainSequence(TimingFixtures.Level(3, "indefinite", TimingFixtures.Level(4, "0", effect)))));
    }
}
