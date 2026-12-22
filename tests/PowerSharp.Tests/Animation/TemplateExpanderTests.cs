// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Animation;

namespace PowerSharp.Tests.Animation;

/// <summary>The nodes that templates become (T20.10.02).</summary>
[TestClass]
[Requirement("FR-ANI-176")]
[Requirement("FR-ANI-281")]
[Requirement("FR-ANI-282")]
public sealed class TemplateExpanderTests
{
    private static readonly ShapeTarget s_target = new(9);

    [TestMethod]
    public void TheTarget_IsThatOfEveryBehavior()
    {
        ParallelTimeNode effect = Expand(EffectType.Fly, EffectSubtype.Left);

        Assert.HasCount(3, effect.Timing.Behaviors);
        Assert.IsTrue(effect.Timing.Behaviors.All(static behavior => s_target.Equals(behavior.Target)));
        Assert.AreEqual(new EffectPresetKey(EffectClass.Entrance, 2, 8), new EffectPresetKey(effect.Timing.PresetClass!.Value, effect.Timing.PresetId!.Value, effect.Timing.PresetSubtype!.Value));
        Assert.IsNull(effect.Timing.NodeType);
        Assert.IsNull(effect.Timing.GroupId);
    }

    [TestMethod]
    public void TheDirection_ChoosesTheValuesOfTheOption()
    {
        Assert.AreEqual("0-#ppt_w/2 -> #ppt_x, #ppt_y -> #ppt_y", Keyframes(Expand(EffectType.Fly, EffectSubtype.Left)));
        Assert.AreEqual("1+#ppt_w/2 -> #ppt_x, 0-#ppt_h/2 -> #ppt_y", Keyframes(Expand(EffectType.Fly, EffectSubtype.TopRight)));
        Assert.AreEqual("wipe(up)", Expand(EffectType.Wipe, EffectSubtype.Top).Timing.Behaviors.OfType<AnimateEffectBehavior>().Single().Filter!.ToString());
    }

    // A teeter goes to one side for a tenth of the time, and then four times for a fifth.
    [TestMethod]
    public void TheDuration_IsDividedAmongTheBehaviors()
    {
        ParallelTimeNode effect = Expand(EffectType.Teeter, options: new EffectOptions { Duration = TimeSpan.FromMilliseconds(1333), Delay = TimeSpan.FromMilliseconds(20) });

        Assert.AreEqual("0+133 267+267 533+267 800+267 1066+267", string.Join(' ', effect.Timing.Behaviors.Select(static behavior => behavior.Timing.StartConditions[0].Delay + "+" + behavior.Timing.Duration)));
        Assert.AreEqual(20u, effect.Timing.StartConditions.Single().Delay!.Value.Milliseconds);

        // What happens at the end of an exit does so 1 ms before it.
        Assert.AreEqual(1999u, Expand(EffectType.Fade, effectClass: EffectClass.Exit, options: new EffectOptions { Duration = TimeSpan.FromSeconds(2) }).Timing.Behaviors.OfType<SetBehavior>().Single().Timing.StartConditions[0].Delay!.Value.Milliseconds);
    }

    [TestMethod]
    [Requirement("FR-ANI-283")]
    public void TheColorTheAngleAndTheAmount_AreThoseOfThePresetOrTheGivenOnes()
    {
        Assert.AreEqual(ColorSpec.FromScheme(SchemeColor.Accent2), Expand(EffectType.ChangeFillColor).Timing.Behaviors.OfType<AnimateColorBehavior>().Single().ToColor);
        var color = ColorSpec.FromScheme(SchemeColor.Accent5);
        Assert.AreEqual(color, Expand(EffectType.ChangeFillColor, options: new EffectOptions { Color = color }).Timing.Behaviors.OfType<AnimateColorBehavior>().Single().ToColor);

        Assert.AreEqual(Angle.FromDegrees(360), Expand(EffectType.Spin).Timing.Behaviors.OfType<AnimateRotationBehavior>().Single().By);
        Assert.AreEqual(Angle.FromDegrees(-90), Expand(EffectType.Spin, options: new EffectOptions { Angle = Angle.FromDegrees(-90) }).Timing.Behaviors.OfType<AnimateRotationBehavior>().Single().By);

        Assert.AreEqual(new ScalePoint(Ratio.FromPercent(150), Ratio.FromPercent(150)), Expand(EffectType.GrowShrink).Timing.Behaviors.OfType<AnimateScaleBehavior>().Single().By);
        Assert.AreEqual(new ScalePoint(Ratio.FromPercent(25), Ratio.FromPercent(25)), Expand(EffectType.GrowShrink, options: new EffectOptions { Amount = Ratio.FromPercent(25) }).Timing.Behaviors.OfType<AnimateScaleBehavior>().Single().By);

        // 25% transparent is an opacity of 0.75.
        ParallelTimeNode transparency = Expand(EffectType.Transparency, options: new EffectOptions { Amount = Ratio.FromPercent(25) });
        Assert.AreEqual(new StringVariant("0.75"), transparency.Timing.Behaviors.OfType<SetBehavior>().Single().ToValue);
        Assert.AreEqual("opacity: 0.75", transparency.Timing.Behaviors.OfType<AnimateEffectBehavior>().Single().PropertyList);
        Assert.IsTrue(transparency.Timing.Behaviors.All(static behavior => behavior.Timing.Duration == TimeValue.Indefinite));
    }

    [TestMethod]
    [Requirement("FR-ANI-284")]
    public void ThePath_IsThatOfThePresetOrTheGivenOne()
    {
        var path = MotionPath.Parse("M 0 0 L 0.1 0.2 E");
        Assert.AreEqual(path, Expand(EffectType.PathUser, options: new EffectOptions { Path = path }).Timing.Behaviors.OfType<AnimateMotionBehavior>().Single().Path);
        Assert.AreEqual(MotionPath.Parse("M 0 0 L 0.25 0 E"), Expand(EffectType.PathRight).Timing.Behaviors.OfType<AnimateMotionBehavior>().Single().Path);
    }

    [TestMethod]
    public void TheTextIteration_IsThatOfTheEffect()
    {
        var iteration = TextIteration.WithDefaultInterval(IterationUnit.Letter);
        Assert.AreEqual(iteration, Expand(EffectType.Fade, options: new EffectOptions { TextIteration = iteration }).Timing.Iterate);
        Assert.IsNull(Expand(EffectType.Fade).Timing.Iterate);
    }

    [TestMethod]
    public void TwoExpansions_AreTheSame_WithTheSameIds()
    {
        Assert.AreEqual(Saved(), Saved());

        static string Saved()
        {
            using Presentation presentation = TargetDeck.Create();
            Slide slide = presentation.Slides[0];
            MainSequence sequence = slide.GetOrCreateTiming().MainSequence;
            foreach (EffectPreset preset in EffectPresets.All.Where(static preset => preset.Template is not null))
            {
                foreach (EffectSubtypeInfo subtype in preset.Subtypes.Where(static subtype => subtype.HasTemplate))
                {
                    _ = sequence.AddEffect(slide.Shapes.FindById(2)!, preset.Key with { Subtype = subtype.Id }, EffectTrigger.AfterPrevious);
                }
            }

            return AnimationDeck.Tail(AnimationDeck.Save(presentation), Formats.Pptx.Repairs.RepairDeck.Slide1);
        }
    }

    [TestMethod]
    public void ValuesThatThePresetDoesNotTake_AreRefused()
    {
        EffectPreset fade = Preset(EffectType.Fade);
        EffectPreset transparency = Preset(EffectType.Transparency);
        EffectPreset fill = Preset(EffectType.ChangeFillColor);
        Refuse<ArgumentException>(fade, 0, new EffectOptions { Color = ColorSpec.FromScheme(SchemeColor.Accent1) }, "The effect Fade takes no Color.");
        Refuse<ArgumentException>(fade, 0, new EffectOptions { Angle = Angle.FromDegrees(1) }, "takes no Angle");
        Refuse<ArgumentException>(fade, 0, new EffectOptions { Amount = Ratio.FromPercent(1) }, "takes no Amount");
        Refuse<ArgumentException>(fade, 0, new EffectOptions { Path = MotionPath.Parse("M 0 0 L 1 1 E") }, "takes no Path");
        Refuse<ArgumentOutOfRangeException>(fade, 0, new EffectOptions { Duration = TimeSpan.Zero }, "must be more than 0");
        Refuse<ArgumentOutOfRangeException>(fade, 0, new EffectOptions { Delay = TimeSpan.FromMilliseconds(-1) }, "from 0 to");
        Refuse<ArgumentOutOfRangeException>(transparency, 0, new EffectOptions { Amount = Ratio.FromPercent(101) }, "from 0% to 100%");
        Refuse<ArgumentException>(fade, 3, null, "has no option with the number 3");
        Refuse<ArgumentException>(fill, 1, null, "cannot be created yet. These can: Gradual.");

        _ = Assert.ThrowsExactly<ArgumentException>(() => fade.Template!.Expand(transparency, 0, s_target));

        static void Refuse<T>(EffectPreset preset, int subtype, EffectOptions? options, string message)
            where T : Exception
        {
            StringAssert.Contains(Assert.ThrowsExactly<T>(() => preset.Template!.Expand(preset, subtype, s_target, options)).Message, message);
        }
    }

    private static EffectPreset Preset(EffectType type, EffectClass? effectClass = null)
    {
        EffectPresetKey key = EffectPresets.Resolve(type, effectClass: effectClass);
        return EffectPresets.Find(key.Class, key.PresetId)!;
    }

    private static ParallelTimeNode Expand(EffectType type, EffectSubtype subtype = EffectSubtype.None, EffectClass? effectClass = null, EffectOptions? options = null)
    {
        EffectPreset preset = Preset(type, effectClass);
        return preset.Template!.Expand(preset, EffectPresets.Resolve(type, subtype, effectClass).Subtype, s_target, options);
    }

    private static string Keyframes(ParallelTimeNode effect)
    {
        return string.Join(", ", effect.Timing.Behaviors.OfType<AnimateBehavior>().Select(static behavior => string.Join(" -> ", behavior.Keyframes.Select(static frame => ((StringVariant)frame.Value!).Value))));
    }
}
