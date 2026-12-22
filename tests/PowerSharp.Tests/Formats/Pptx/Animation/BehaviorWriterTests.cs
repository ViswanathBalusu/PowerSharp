// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using static PowerSharp.Tests.Formats.Pptx.Animation.TimingFixtures;

namespace PowerSharp.Tests.Formats.Pptx.Animation;

/// <summary>Behaviors, targets and media nodes as they are written (T20.09.02). The readers have a fixture for every kind, which comes back from the values alone.</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-ANI-060")]
[Requirement("SR-ANI-090")]
[Requirement("SR-ANI-093")]
[Requirement("SR-ANI-110")]
public sealed class BehaviorWriterTests
{
    [TestMethod]
    public void NewBehaviors_AreValidMarkup()
    {
        using Presentation presentation = AnimationDeck.Create();
        presentation.Media.Add(AnimationDeck.Wave, "audio/wav");
        Slide slide = presentation.Slides[0];
        AnimationTarget target = new ShapeTarget(slide.Shapes.Shapes[0].Id);
        var effect = new ParallelTimeNode();
        slide.GetOrCreateTiming().Root.Timing.Children.Add(effect);
        effect.Timing.Behaviors.AddSet(target).ToValue = new StringVariant("visible");
        AnimateBehavior animate = effect.Timing.Behaviors.AddAnimate(target);
        animate.Keyframes.Add(new AnimationKeyframe(KeyTime.Start, new FloatVariant(0.1f)));
        animate.Keyframes.Add(new AnimationKeyframe(KeyTime.End, new FloatVariant(1f / 3f), "#ppt_x"));
        effect.Timing.Behaviors.AddColor(target).ToColor = ColorSpec.FromSrgb(255, 0, 0);
        effect.Timing.Behaviors.AddEffect(target).Transition = FilterTransition.In;
        effect.Timing.Behaviors.AddRotation(target).By = Angle.FromDegrees(90);
        effect.Timing.Behaviors.AddScale(target).By = new ScalePoint(Ratio.FromPercent(150), Ratio.FromPercent(50));
        effect.Timing.Behaviors.AddMotion(target).ByPoint = SlidePoint.FromRatios(Ratio.FromPercent(10), Ratio.FromPercent(-5));
        effect.Timing.Behaviors.AddCommand(new SlideTarget()).Command = "stop";
        effect.Timing.SubNodes.Add(new MediaTimeNode(MediaNodeKind.Audio) { Target = new SoundTarget(PowerSharp.Primitives.Blobs.BlobId.Compute(AnimationDeck.Wave), "a.wav"), Volume = Ratio.FromPercent(80) });

        byte[] saved = AnimationDeck.Save(presentation);
        string timing = AnimationDeck.Tail(saved, RepairDeck.Slide1);
        Assert.IsEmpty(TimingSchema.Validate(Parse(timing[timing.IndexOf("<p:timing", StringComparison.Ordinal)..])));
        foreach (string expected in new[] { "<p:fltVal val=\"0.1\"/>", "<p:fltVal val=\"0.33333334\"/>", "<a:srgbClr val=\"FF0000\"/>", "by=\"5400000\"", "<p:by x=\"150000\" y=\"50000\"/>", "<p:by x=\"10000\" y=\"-5000\"/>", "cmd=\"stop\"", "vol=\"80000\"" })
        {
            Assert.Contains(expected, timing);
        }

        CollectionAssert.AreEqual(saved, AnimationDeck.Save(presentation));
    }

    [TestMethod]
    public void Numbers_DoNotDependOnTheCulture()
    {
        System.Globalization.CultureInfo before = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            var comma = (System.Globalization.CultureInfo)System.Globalization.CultureInfo.InvariantCulture.Clone();
            comma.NumberFormat.NumberDecimalSeparator = ",";
            comma.NumberFormat.NegativeSign = "~";
            System.Globalization.CultureInfo.CurrentCulture = comma;
            AssertWritten(Behavior("anim", string.Empty, "<p:tavLst><p:tav tm=\"0\"><p:val><p:fltVal val=\"-0.5\"/></p:val></p:tav></p:tavLst>"));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = before;
        }
    }
}
