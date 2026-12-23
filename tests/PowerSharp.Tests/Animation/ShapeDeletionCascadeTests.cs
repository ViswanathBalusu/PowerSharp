// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Animation;

namespace PowerSharp.Tests.Animation;

[TestClass]
public sealed class ShapeDeletionCascadeTests
{
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-ANI-250")]
    public void ARemovedShape_TakesItsEffectsWithIt_AsInPowerPoint()
    {
        ShapeEditDeck.Compare(
            ("delete A", static slide => ShapeEditDeck.Remove(slide, "A")),
            ("delete B", static slide => ShapeEditDeck.Remove(slide, "B")),
            ("delete C", static slide => ShapeEditDeck.Remove(slide, "C")),
            ("delete G", static slide => ShapeEditDeck.Remove(slide, "G")));
    }

    [TestMethod]
    [Requirement("FR-ANI-250")]
    [Requirement("FR-ANI-196")]
    public void AGroup_TakesTheEffectsOfItsShapes_AndTheyAreReported()
    {
        using Presentation presentation = TargetDeck.Create();
        Slide slide = presentation.Slides[0];
        SlideTiming timing = slide.GetOrCreateTiming();
        EffectPresetKey fade = EffectPresets.Resolve(EffectType.Fade);
        _ = timing.MainSequence.AddEffect(slide.Shapes.FindById(6)!, fade, EffectTrigger.OnClick);
        _ = timing.MainSequence.AddEffect(slide.Shapes.FindById(3)!, fade, EffectTrigger.WithPrevious);
        AnimationEffect kept = timing.MainSequence.AddEffect(slide.Shapes.FindById(2)!, fade, EffectTrigger.WithPrevious);
        AnimationEffect waiting = timing.AddInteractiveSequence(slide.Shapes.FindById(4)!).AddEffect(slide.Shapes.FindById(7)!, fade, EffectTrigger.OnClick);
        var sink = new CollectingDiagnosticsSink();
        presentation.EditDiagnostics = new DiagnosticsReporter(sink);
        byte[] before = AnimationDeck.Save(presentation);
        using (var transaction = DeckTransaction.Begin(presentation))
        {
            long version = presentation.Version;
            slide.Shapes.Shapes.RemoveAt(1);
            Assert.AreEqual(version + 1, presentation.Version);
            CollectionAssert.AreEqual(new[] { kept, waiting }, timing.MainSequence.Effects.ToArray());
            Assert.AreEqual(EffectTrigger.OnClick, waiting.Trigger);
            Assert.IsEmpty(timing.InteractiveSequences);
            Assert.HasCount(1, timing.Builds);
            transaction.Rollback();
        }

        Assert.AreEqual(AnimationDeck.Tail(before, "/ppt/slides/slide1.xml"), AnimationDeck.Tail(AnimationDeck.Save(presentation), "/ppt/slides/slide1.xml"));
        slide.Shapes.Shapes.RemoveAt(1);
        Diagnostic report = sink.Diagnostics.Last(static one => one.Code.ToString() == "PS2019");
        Assert.AreEqual("2", report.Arguments.Single().Value);
    }

    // What a file has beside the structure of PowerPoint: a player, a behavior of another shape, a condition on a shape and one on an effect.
    [TestMethod]
    [Requirement("FR-ANI-250")]
    public void ATimingOfAnotherStructure_KeepsNothingOfTheShape()
    {
        using Presentation presentation = TargetDeck.Create();
        Slide slide = presentation.Slides[0];
        SlideTiming timing = slide.GetOrCreateTiming();
        ParallelTimeNode gone = Effect(4);
        ParallelTimeNode mixed = Effect(4, 2);
        timing.Root.Children.Add(gone);
        timing.Root.Children.Add(mixed);
        timing.Root.Children.Add(new MediaTimeNode(MediaNodeKind.Video) { Target = new ShapeTarget(4) });
        mixed.Timing.StartConditions.Add(new TimeCondition(TriggerEvent.OnClick, null, ElementReference.ForShape(4)));
        mixed.Timing.StartConditions.Add(new TimeCondition(TriggerEvent.OnEnd, null, new TimeNodeReference(gone.Timing.Id)));
        mixed.Timing.StartConditions.Add(new TimeCondition(TriggerEvent.OnClick, null, ElementReference.ForShape(2)));
        timing.Builds.Add(new ParagraphBuild(4));

        Shape shape = slide.Shapes.FindById(4)!;
        _ = shape.ParentCollection!.Remove(shape);

        Assert.AreEqual(mixed, timing.Root.Children.Single());
        Assert.AreEqual(new ShapeTarget(2), ((SetBehavior)mixed.Children.Single()).Target);
        Assert.AreEqual(ElementReference.ForShape(2), mixed.Timing.StartConditions.Single().Target);
        Assert.IsEmpty(timing.Builds);

        static ParallelTimeNode Effect(params uint[] shapes)
        {
            var effect = new ParallelTimeNode();
            foreach (uint shape in shapes)
            {
                effect.Children.Add(new SetBehavior { Target = new ShapeTarget(shape) });
            }

            return effect;
        }
    }

    [TestMethod]
    public void AShapeWithoutAnimation_LeavesTheTimingAlone()
    {
        using Presentation presentation = TargetDeck.WithEffects(TargetDeck.Paragraphs(0, 0));
        Slide slide = presentation.Slides[0];
        string before = AnimationDeck.Tail(AnimationDeck.Save(presentation), "/ppt/slides/slide1.xml");

        slide.Shapes.Shapes.RemoveAt(2);

        string after = AnimationDeck.Tail(AnimationDeck.Save(presentation), "/ppt/slides/slide1.xml");
        Assert.AreEqual(before[before.IndexOf("<p:timing", StringComparison.Ordinal)..], after[after.IndexOf("<p:timing", StringComparison.Ordinal)..]);
    }
}
