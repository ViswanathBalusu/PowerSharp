// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Animation;

namespace PowerSharp.Tests.Animation;

/// <summary>Adding effects gives the structure that PowerPoint writes (T20.11.02).</summary>
[TestClass]
[Requirement("FR-ANI-142")]
[Requirement("FR-ANI-143")]
[Requirement("FR-ANI-261")]
[Requirement("FR-ANI-262")]
[Requirement("FR-ANI-263")]
public sealed class AddEffectTests
{
    [TestMethod]
    [DataRow(EffectType.Darken)]
    [DataRow(EffectType.Lighten)]
    [DataRow(EffectType.Desaturate)]
    [Requirement("FR-PPTX-183")]
    public void AnEffectWithAColorOffset_IsStillItsPreset_AfterTheStrictForm(EffectType type)
    {
        using Presentation presentation = TargetDeck.Create();
        Slide slide = presentation.Slides[0];
        _ = slide.GetOrCreateTiming().MainSequence.AddEffect(slide.Shapes.FindById(2)!, EffectPresets.Resolve(type), EffectTrigger.OnClick);
        byte[] strict = AnimationDeck.Save(presentation, new SaveOptions { Pptx = new PowerSharp.Formats.Pptx.PptxSaveOptions { Conformance = PowerSharp.Formats.Pptx.OoxmlConformance.Strict } });
        using Presentation loaded = AnimationDeck.Load(strict);
        AnimationEffect effect = loaded.Slides[0].Timing!.MainSequence.Effects[0];

        Assert.IsTrue(effect.MatchesTemplate);

        // More than the rounding of the Strict class is a change.
        AnimateColorBehavior color = effect.Node.Children.OfType<AnimateColorBehavior>().First();
        var offset = (HslOffset)color.ByOffset!;
        color.ByOffset = offset with { Saturation = new Primitives.Ratio(offset.Saturation.Units + 20) };
        Assert.IsFalse(effect.MatchesTemplate);
    }
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void EffectsAddedOneAfterAnother_GiveWhatPowerPointWrote()
    {
        using Presentation presentation = EditDeck.Load();
        var problems = new List<string>();
        int count = 0;
        foreach (Slide slide in presentation.Slides)
        {
            if (slide.Name?.StartsWith("before", StringComparison.Ordinal) != true || slide.Name.EndsWith("interactive", StringComparison.Ordinal))
            {
                continue;
            }

            count++;
            System.Xml.Linq.XElement? expected = EditDeck.Write(slide.Timing);
            MainSequence sequence = slide.Timing!.MainSequence;
            (Shape Shape, EffectPresetKey Preset, EffectTrigger Trigger)[] effects = [.. sequence.Effects.Select(effect => (slide.Shapes.FindById(((ShapeTarget)effect.Target!).ShapeId)!, effect.Preset, effect.Trigger))];
            sequence.Clear();
            Assert.IsNull(sequence.Node);
            Assert.IsEmpty(slide.Timing.Builds);
            foreach ((Shape shape, EffectPresetKey preset, EffectTrigger trigger) in effects)
            {
                _ = sequence.AddEffect(shape, preset, trigger);
            }

            if (EditDeck.Difference(expected, slide.Timing) is { Length: > 0 } difference)
            {
                problems.Add(slide.Name + ": " + difference);
            }
        }

        Assert.AreEqual(string.Empty, string.Join("\n", problems));
        Assert.IsGreaterThan(140, count);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void AnInsertedEffect_ChangesWhatPowerPointChanges()
    {
        EditDeck.Compare("insert", 21);
    }

    // PowerPoint gives a build to a shape that can have text, and says whether its background is animated.
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-ANI-145")]
    public void EveryKindOfTarget_GetsTheBuildThatPowerPointGives()
    {
        using Presentation presentation = EditDeck.Load();
        Slide slide = presentation.Slides.Single(static slide => slide.Name == "targets");
        System.Xml.Linq.XElement? expected = EditDeck.Write(slide.Timing);
        MainSequence sequence = slide.Timing!.MainSequence;
        (Shape Shape, EffectPresetKey Preset, EffectTrigger Trigger)[] effects = [.. sequence.Effects.Select(effect => (slide.Shapes.FindById(((ShapeTarget)effect.Target!).ShapeId)!, effect.Preset, effect.Trigger))];
        sequence.Clear();
        foreach ((Shape shape, EffectPresetKey preset, EffectTrigger trigger) in effects)
        {
            _ = sequence.AddEffect(shape, preset, trigger);
        }

        // Among them are shapes that show nothing, whose effects PowerPoint marks.
        Assert.HasCount(2, expected!.Descendants(PowerSharp.Formats.Pptx.Animation.TimingXml.CommonNode).Where(static node => node.Attribute("nodePh") is not null));
        Assert.IsGreaterThan(20, effects.Length);
        Assert.AreEqual(string.Empty, EditDeck.Difference(expected, slide.Timing));
    }

    // PowerPoint lets the effect of a shape that shows nothing end as it begins, and takes that back when the shape shows something.
    [TestMethod]
    [Requirement("FR-ANI-142")]
    public void AShapeThatGetsSomethingToShow_LosesTheMarkOfItsEffect()
    {
        using Presentation presentation = TargetDeck.Create();
        MainSequence sequence = presentation.Slides[0].GetOrCreateTiming().MainSequence;
        var shape = (AutoShape)presentation.Slides[0].Shapes.FindById(4)!;
        CommonTimeNode effect = sequence.AddEffect(shape, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick).Node.Timing;
        Assert.AreEqual(true, effect.IsPlaceholderNode);
        Assert.AreEqual(new TimeNodeReference(effect.Id), effect.EndConditions.Single().Target);
        Assert.IsNotNull(Mark());

        shape.Format.Fill = new PowerSharp.Formatting.SolidFill(PowerSharp.Primitives.Colors.ColorSpec.FromSrgb(1, 2, 3));
        Assert.IsNull(Mark());
        System.Xml.Linq.XElement written = EditDeck.Write(presentation.Slides[0].Timing)!;
        Assert.IsEmpty(written.Descendants(PowerSharp.Formats.Pptx.Animation.TimingXml.P + "endCondLst"));
        Assert.AreEqual("1", written.Descendants(PowerSharp.Formats.Pptx.Animation.TimingXml.P + "bldP").Single().Attribute("animBg")?.Value);

        shape.Format.Fill = null;
        Assert.IsNotNull(Mark());
        shape.EnsureTextBody().SetText("Text");
        Assert.IsNull(Mark());

        System.Xml.Linq.XAttribute? Mark()
        {
            return EditDeck.Write(presentation.Slides[0].Timing)!.Descendants().Select(static element => element.Attribute("nodePh")).SingleOrDefault(static mark => mark is not null);
        }
    }

    [TestMethod]
    public void AnAfterEffect_StartsWhenTheOnesBeforeItEnd()
    {
        using Presentation presentation = TargetDeck.Create();
        MainSequence sequence = presentation.Slides[0].GetOrCreateTiming().MainSequence;
        Shape shape = presentation.Slides[0].Shapes.FindById(2)!;
        EffectPresetKey fade = EffectPresets.Resolve(EffectType.Fade);
        _ = sequence.AddEffect(shape, fade, EffectTrigger.OnClick, new EffectOptions { Duration = TimeSpan.FromSeconds(2) });
        _ = sequence.AddEffect(shape, fade, EffectTrigger.WithPrevious, new EffectOptions { Delay = TimeSpan.FromSeconds(1.75) });
        AnimationEffect after = sequence.AddEffect(shape, fade, EffectTrigger.AfterPrevious);

        // 1.75 s and a fade of 0.5 s are longer than the 2 s of the first one.
        Assert.AreEqual(2250u, ((TimeNode)after.Node.Parent!).Timing.StartConditions[0].Delay!.Value.Milliseconds);
        Assert.AreEqual(TimeNodeType.AfterEffect, after.Node.Timing.NodeType);
        Assert.AreEqual(1, sequence.ClickCount);
    }

    [TestMethod]
    public void AFirstEffectThatStartsByItself_StartsWithTheSlide()
    {
        using Presentation presentation = TargetDeck.Create();
        MainSequence sequence = presentation.Slides[0].GetOrCreateTiming().MainSequence;
        Shape shape = presentation.Slides[0].Shapes.FindById(4)!;
        AnimationEffect effect = sequence.AddEffect(shape, EffectPresets.Resolve(EffectType.Appear), EffectTrigger.AfterPrevious);

        ConditionList conditions = sequence.Node!.Children[0].Timing.StartConditions;
        Assert.HasCount(2, conditions);
        Assert.AreEqual(TriggerEvent.OnBegin, conditions[1].Event);
        Assert.AreEqual(new TimeNodeReference(sequence.Node.Timing.Id), conditions[1].Target);
        Assert.AreEqual(0, sequence.ClickCount);
        Assert.AreEqual(EffectTrigger.AfterPrevious, effect.Trigger);
    }

    [TestMethod]
    public void WhatCannotBeAdded_ChangesNothing()
    {
        using Presentation presentation = TargetDeck.WithEffects("");
        Slide slide = presentation.Slides[0];
        MainSequence sequence = slide.Timing!.MainSequence;
        Shape shape = slide.Shapes.FindById(2)!;
        EffectPresetKey fade = EffectPresets.Resolve(EffectType.Fade);
        long version = presentation.Version;

        _ = Assert.ThrowsExactly<ArgumentException>(() => sequence.AddEffect(presentation.Slides[1].Shapes.FindById(2)!, fade, EffectTrigger.OnClick));
        _ = Assert.ThrowsExactly<ArgumentException>(() => sequence.AddEffect(shape, new EffectPresetKey(EffectClass.Entrance, 999), EffectTrigger.OnClick));
        _ = Assert.ThrowsExactly<ArgumentException>(() => sequence.AddEffect(shape, EffectPresets.All.First(static preset => preset.Template is null).Key, EffectTrigger.OnClick), "The catalog has the name only.");
        _ = Assert.ThrowsExactly<ArgumentException>(() => sequence.AddEffect(shape, fade, EffectTrigger.OnClick, new EffectOptions { Angle = Primitives.Angle.FromDegrees(3) }));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => sequence.InsertEffect(2, shape, fade, EffectTrigger.OnClick));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => sequence.InsertEffect(-1, shape, fade, EffectTrigger.OnClick));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => sequence.AddEffect(shape, fade, (EffectTrigger)9));
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void AddedEffects_ComeBackFromTheFile()
    {
        using Presentation presentation = TargetDeck.Create();
        Slide slide = presentation.Slides[0];
        MainSequence sequence = slide.GetOrCreateTiming().MainSequence;
        _ = sequence.AddEffect(slide.Shapes.FindById(2)!, EffectPresets.Resolve(EffectType.Fly, EffectSubtype.Left), EffectTrigger.OnClick);
        _ = sequence.AddEffect(slide.Shapes.FindById(4)!, EffectPresets.Resolve(EffectType.Spin), EffectTrigger.WithPrevious, new EffectOptions { Angle = Primitives.Angle.FromDegrees(90) });
        _ = sequence.AddEffect(slide.Shapes.FindById(7)!, EffectPresets.Resolve(EffectType.Fade, effectClass: EffectClass.Exit), EffectTrigger.AfterPrevious);
        var codes = new List<string>();
        using Presentation loaded = AnimationDeck.Load(AnimationDeck.Save(presentation), codes);
        IReadOnlyList<AnimationEffect> effects = loaded.Slides[0].Timing!.MainSequence.Effects;

        Assert.AreEqual("Entrance 2 8 OnClick, Emphasis 8 0 WithPrevious, Exit 10 0 AfterPrevious", string.Join(", ", effects.Select(static effect => effect.Preset.Class + " " + effect.Preset.PresetId + " " + effect.Preset.Subtype + " " + effect.Trigger)));
        Assert.IsTrue(effects.All(static effect => effect.MatchesTemplate));
        Assert.IsTrue(loaded.Slides[0].Timing!.IsCanonical);
        Assert.IsFalse(codes.Any(static code => code.StartsWith("PS20", StringComparison.Ordinal)));
    }
}
