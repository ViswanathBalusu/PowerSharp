// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Media;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx.Animation;

namespace PowerSharp.Tests.Animation;

[TestClass]
public sealed class ShapeEditInvariantTests
{
    private static readonly ShapeCopyOptions s_withAnimations = new() { IncludeAnimations = true };

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-ANI-254")]
    public void GroupingAndUngrouping_RemoveTheEffects_AsInPowerPoint()
    {
        ShapeEditDeck.Compare(
            ("group A B", static slide => Group(slide, "A", "B")),
            ("group A C", static slide => Group(slide, "A", "C")),
            ("group A B C", static slide => Group(slide, "A", "B", "C")),
            ("group A B, ungroup", static slide => slide.Shapes.Ungroup(Group(slide, "A", "B"))),
            ("ungroup G", static slide => slide.Shapes.Ungroup((GroupShape)ShapeEditDeck.Find(slide, "G"))),
            ("group G C", static slide => Group(slide, "G", "C")));
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-ANI-254")]
    public void AGroupedShape_ReportsItsEffects()
    {
        using Presentation presentation = BuildDeck.Load("team-authored/animations-shape-edits");
        var sink = new CollectingDiagnosticsSink();
        presentation.EditDiagnostics = new DiagnosticsReporter(sink);

        _ = Group(presentation.Slides[0], "A", "B");

        Assert.AreEqual("3", sink.Diagnostics.Single(static one => one.Code.ToString() == "PS2019").Arguments.Single().Value);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-ANI-252")]
    public void ACopyWithItsAnimations_IsThatOfPowerPoint()
    {
        ShapeEditDeck.Compare(
            ("duplicate A", static slide => Duplicate(slide, "A")),
            ("duplicate B", static slide => Duplicate(slide, "B")));

        static void Duplicate(Slide slide, string name)
        {
            _ = slide.Shapes.Shapes.InsertClone(slide.Shapes.Shapes.Count, ShapeEditDeck.Find(slide, name), null, s_withAnimations);
        }
    }

    [TestMethod]
    [Requirement("FR-ANI-252")]
    public void ACopyOnAnotherSlide_BringsItsEffectsOnlyWhenAsked()
    {
        using Presentation presentation = TargetDeck.Create();
        using Presentation other = AnimationDeck.Load(AnimationDeck.Build(string.Empty));
        Slide slide = presentation.Slides[0];
        MainSequence sequence = slide.GetOrCreateTiming().MainSequence;
        EffectPresetKey fade = EffectPresets.Resolve(EffectType.Fade);
        MediaAsset audio = presentation.Media.Add("RIFF1234WAVEfmt "u8.ToArray(), "audio/wav");
        var sound = new StartEffectSound(audio.Data, "ding.wav");
        _ = sequence.AddEffect(slide.Shapes.FindById(7)!, fade, EffectTrigger.OnClick);
        sequence.AddEffect(slide.Shapes.FindById(2)!, fade, EffectTrigger.AfterPrevious, new EffectOptions { Sound = sound, AfterAnimation = AfterAnimation.HideAfterAnimation }).TextBuild!.ShowByLevel();
        _ = sequence.AddEffect(slide.Shapes.FindById(6)!, fade, EffectTrigger.WithPrevious);

        foreach (Slide target in new[] { presentation.Slides[1], other.Slides[0] })
        {
            bool had = target.Timing is not null;
            _ = target.Shapes.Shapes.InsertClone(target.Shapes.Shapes.Count, slide.Shapes.FindById(2)!);
            Assert.AreEqual(had, target.Timing is not null);

            Shape text = target.Shapes.Shapes.InsertClone(target.Shapes.Shapes.Count, slide.Shapes.FindById(2)!, null, s_withAnimations);
            Shape group = target.Shapes.Shapes.InsertClone(target.Shapes.Shapes.Count, slide.Shapes.FindById(3)!, null, s_withAnimations);

            IReadOnlyList<AnimationEffect> effects = target.Timing!.MainSequence.Effects;
            Assert.HasCount(5, effects);
            Assert.IsTrue(effects.Take(4).All(effect => ((ShapeTarget)effect.Target!).Resolve(target).Shape == text));
            Assert.IsTrue(((ShapeTarget)effects[4].Target!).Resolve(target).Shape!.ParentGroup!.ParentGroup == group);
            Assert.AreEqual(EffectTrigger.WithPrevious, effects[4].Trigger);
            Assert.AreEqual((sound, AfterAnimation.HideAfterAnimation), (effects[1].Sound, effects[1].AfterAnimation));
            Assert.AreEqual(TextBuildKind.ByLevel, effects[0].TextBuild!.Kind);
            Assert.HasCount(4, effects[0].TextBuild!.Effects);
        }

        using Presentation loaded = AnimationDeck.Load(AnimationDeck.Save(other));
        Assert.AreEqual(sound.Name, ((StartEffectSound)loaded.Slides[0].Timing!.MainSequence.Effects[0].Sound!).Name);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-ANI-256")]
    public void AnotherLayout_KeepsTheEffectsOfWhatStays()
    {
        ShapeEditDeck.Compare(
            ("29: layout 12", TakeTheLayout),
            ("31: layout 12", TakeTheLayout),
            ("33: layout 11", TakeTheLayout),
            ("37: layout 1", TakeTheLayout));

        static void TakeTheLayout(Slide slide)
        {
            slide.ApplyLayout(slide.Presentation!.Slides[slide.Index + 1].Layout!);
        }
    }

    // PowerPoint puts new placeholders in the place of empty ones, which lose their effects; here a placeholder that the layout has stays the same shape, and so does its effect.
    [TestMethod]
    [Requirement("FR-ANI-256")]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void AnotherLayout_RemovesTheEffectsOfWhatGoes()
    {
        using Presentation presentation = BuildDeck.Load("team-authored/animations-shape-edits");
        Slide slide = presentation.Slides.First(static slide => slide.Name == "before 35: New-EmptyPlaceholders");
        Assert.HasCount(2, slide.Timing!.MainSequence.Effects);

        slide.ApplyLayout(presentation.Slides[slide.Index + 1].Layout!);

        AnimationEffect effect = slide.Timing.MainSequence.Effects.Single();
        Assert.AreEqual(2u, ((ShapeTarget)effect.Target!).ShapeId);
        Assert.HasCount(1, slide.Timing.Builds);
    }

    // A file with two shapes of one ID: PowerSharp gives the second one another, and what names the ID goes on naming the first (FR-SHP-272).
    [TestMethod]
    [Requirement("FR-ANI-253")]
    public void ARepairedId_LeavesTheEffectOnTheShapeThatKeepsIt()
    {
        const string Shape = "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"NAME\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>";
        List<string> codes = [];
        string timing = TimingFixtures.Timing(TimingFixtures.MainSequence(TimingFixtures.Level(3, "indefinite", TimingFixtures.Level(4, "0", TimingFixtures.Effect(5)))));
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(timing, shapes: Shape.Replace("NAME", "First", StringComparison.Ordinal) + Shape.Replace("NAME", "Second", StringComparison.Ordinal)), codes);
        Slide slide = presentation.Slides[0];

        CollectionAssert.Contains(codes, "PS0902");
        Assert.AreEqual("First", ((ShapeTarget)slide.Timing!.MainSequence.Effects.Single().Target!).Resolve(slide).Shape!.Name);
        ShapeEditDeck.Remove(slide, "Second");
        Assert.HasCount(1, slide.Timing.MainSequence.Effects);
        ShapeEditDeck.Remove(slide, "First");
        Assert.IsEmpty(slide.Timing.MainSequence.Effects);
    }

    private static GroupShape Group(Slide slide, params string[] names)
    {
        return slide.Shapes.Group([.. names.Select(name => ShapeEditDeck.Find(slide, name))]);
    }
}
