// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Animation;

namespace PowerSharp.Tests.Animation;

/// <summary>Finding shapes and text (T20.06.02).</summary>
[TestClass]
[Requirement("FR-ANI-092")]
[Requirement("FR-ANI-093")]
public sealed class TargetResolverTests
{
    [TestMethod]
    [DataRow(2u)]
    [DataRow(3u)]
    [DataRow(4u)]
    [DataRow(6u)]
    [DataRow(7u)]
    public void AShape_IsFoundAtEveryDepth(uint id)
    {
        using Presentation presentation = TargetDeck.Create();
        foreach (AnimationTarget target in new AnimationTarget[] { new ShapeTarget(id), new InkTarget(id), new ShapeTarget(id, new BackgroundSubTarget()), new ShapeTarget(id, new OleChartSubTarget(OleChartElementKind.Series, 2)) })
        {
            TargetResolution found = target.Resolve(presentation.Slides[0]);
            Assert.AreEqual((TargetResolutionStatus.Resolved, id), (found.Status, found.Shape!.Id));
            Assert.IsNull(found.Problem);
        }
    }

    [TestMethod]
    public void TheSlide_IsAlwaysFound()
    {
        using Presentation presentation = TargetDeck.Create();
        TargetResolution found = new SlideTarget().Resolve(presentation.Slides[0]);

        Assert.IsTrue(found.IsResolved);
        Assert.IsNull(found.Shape);
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => new SlideTarget().Resolve(null!));
    }

    [TestMethod]
    public void AMissingShape_IsNamed()
    {
        using Presentation presentation = TargetDeck.Create();
        TargetResolution missing = new ShapeTarget(99, new ParagraphRangeSubTarget(0, 0)).Resolve(presentation.Slides[0]);

        Assert.AreEqual((TargetResolutionStatus.MissingShape, false), (missing.Status, missing.IsResolved));
        Assert.Contains("99", missing.Problem!);

        // The layout has its own shapes.
        Assert.AreEqual(TargetResolutionStatus.MissingShape, new ShapeTarget(6).Resolve(presentation.Slides[0].Layout!).Status);
    }

    [TestMethod]
    public void AShapeInside_IsFoundInItsGroupOnly()
    {
        using Presentation presentation = TargetDeck.Create();
        Slide slide = presentation.Slides[0];

        Assert.AreEqual(6u, new ShapeTarget(3, new SubShapeSubTarget(6)).Resolve(slide).Shape!.Id);
        TargetResolution missing = new ShapeTarget(5, new SubShapeSubTarget(4)).Resolve(slide);
        Assert.AreEqual((TargetResolutionStatus.MissingSubShape, 5u), (missing.Status, missing.Shape!.Id));
        Assert.AreEqual(TargetResolutionStatus.MissingSubShape, new ShapeTarget(2, new SubShapeSubTarget(2)).Resolve(slide).Status);
    }

    [TestMethod]
    public void Ranges_GiveTheirText()
    {
        using Presentation presentation = TargetDeck.Create();
        Slide slide = presentation.Slides[0];

        IReadOnlyList<Paragraph> paragraphs = new ShapeTarget(2, new ParagraphRangeSubTarget(1, 3)).Resolve(slide).Paragraphs;
        CollectionAssert.AreEqual(TargetDeck.Text(presentation).Paragraphs.Skip(1).ToArray(), paragraphs.ToArray());

        // One, Two, Three and Four with their breaks: the characters 4 to 6 are the second paragraph.
        Assert.AreEqual("Two", new ShapeTarget(2, new CharacterRangeSubTarget(4, 6)).Resolve(slide).Text!.Value.Text);
        Assert.AreEqual("r", new ShapeTarget(2, new CharacterRangeSubTarget(17, 17)).Resolve(slide).Text!.Value.Text);
        Assert.AreEqual(18, new ShapeTarget(2, new CharacterRangeSubTarget(uint.MaxValue, uint.MaxValue)).Resolve(slide).Text!.Value.Text.Length, "PowerPoint writes so what animates the text without the fill.");
    }

    [TestMethod]
    [DataRow(2u, true, 0u, 4u)]
    [DataRow(2u, true, 4u, uint.MaxValue)]
    [DataRow(2u, false, 0u, 18u)]
    [DataRow(2u, false, 0u, uint.MaxValue)]
    [DataRow(4u, true, 0u, 0u)]
    [DataRow(7u, false, 0u, 0u)]
    public void ARange_BeyondTheText_IsMissing(uint shape, bool paragraphs, uint start, uint end)
    {
        using Presentation presentation = TargetDeck.Create();
        TargetResolution missing = new ShapeTarget(shape, paragraphs ? new ParagraphRangeSubTarget(start, end) : new CharacterRangeSubTarget(start, end)).Resolve(presentation.Slides[0]);

        Assert.AreEqual((TargetResolutionStatus.MissingText, shape), (missing.Status, missing.Shape!.Id));
        Assert.IsNotNull(missing.Problem);
    }

    [TestMethod]
    [DataRow(0, "0-0 1-1 2-3 c4-6 c4-4")]
    [DataRow(1, "0-0 1-1 2-3 c0-2 c0-0")]
    [DataRow(2, "0-0 1-3 c0-2 c0-0")]
    [DataRow(3, "0-0 1-2 c0-2 c0-0")]
    public void AnInsertedParagraph_MovesTheRangesAndGetsAnEffect(int index, string expected)
    {
        // The ranges are the first paragraph, the second and the third, the text of the first and its first character.
        using Presentation presentation = TargetDeck.WithEffects(TargetDeck.Paragraphs(0, 0), TargetDeck.Paragraphs(1, 2), TargetDeck.Characters(0, 2), TargetDeck.Characters(0, 0));
        long version = presentation.Version;

        _ = TargetDeck.Text(presentation).InsertParagraph(index, "New");

        Assert.AreEqual(expected, TargetDeck.Ranges(presentation));
        Assert.AreEqual(version + 1, presentation.Version);
    }

    [TestMethod]
    public void ARemovedParagraph_TakesItsEffectWithIt_AsInPowerPoint()
    {
        using Presentation presentation = TargetDeck.WithEffects(TargetDeck.Paragraphs(0, 0), TargetDeck.Paragraphs(1, 1), TargetDeck.Paragraphs(1, 3), TargetDeck.Characters(4, 6), TargetDeck.Characters(8, 9));
        SlideTiming timing = presentation.Slides[0].Timing!;

        TargetDeck.Text(presentation).RemoveParagraphAt(1);

        Assert.AreEqual("0-0 1-2 c4-5", TargetDeck.Ranges(presentation));
        Assert.HasCount(3, CanonicalNodes.FindMainSequence(timing)!.Timing.Children);
        Assert.IsTrue(timing.IsCanonical);
        Assert.IsNotNull(timing.Builds.Find(2, 0));

        TargetDeck.Text(presentation).RemoveParagraphAt(0);
        TargetDeck.Text(presentation).RemoveParagraphAt(1);
        Assert.AreEqual("0-0 c0-1", TargetDeck.Ranges(presentation));
    }

    [TestMethod]
    public void TheLastEffect_TakesTheSequenceAndTheBuildWithIt()
    {
        using Presentation presentation = TargetDeck.WithEffects(TargetDeck.Paragraphs(3, 3));
        SlideTiming timing = presentation.Slides[0].Timing!;

        TargetDeck.Text(presentation).RemoveParagraphAt(3);

        Assert.IsNull(CanonicalNodes.FindMainSequence(timing));
        Assert.IsEmpty(timing.Builds);
    }

    [TestMethod]
    [DataRow(1, 3, "0-0 3-3 0-2 c14-16")]
    [DataRow(3, 0, "1-1 2-2 1-3 c9-11")]
    [DataRow(0, 1, "1-1 0-0 0-2 c0-2")]
    public void AMovedParagraph_TakesItsRangeWithIt(int from, int to, string expected)
    {
        using Presentation presentation = TargetDeck.WithEffects(TargetDeck.Paragraphs(0, 0), TargetDeck.Paragraphs(1, 1), TargetDeck.Paragraphs(0, 2), TargetDeck.Characters(4, 6));
        expected = from == 1 ? "0-0 3-3 0-1 c15-17" : expected;
        TargetDeck.Text(presentation).MoveParagraph(from, to);

        Assert.AreEqual(expected, TargetDeck.Ranges(presentation));
        if (from != 1)
        {
            Assert.AreEqual("Two", ((ShapeTarget)BehaviorTargets.Resolve(EffectNodes.Of(presentation.Slides[0].Timing!)[^1])!).Resolve(presentation.Slides[0]).Text!.Value.Text);
        }
    }

    [TestMethod]
    public void SplitsAndMerges_KeepTheCharacters()
    {
        using Presentation presentation = TargetDeck.WithEffects(TargetDeck.Characters(9, 11), TargetDeck.Paragraphs(3, 3));
        Slide slide = presentation.Slides[0];
        Assert.AreEqual("hre", First());

        _ = TargetDeck.Text(presentation).Paragraphs[2].SplitAt(1);
        Assert.AreEqual("hre", First());
        Assert.AreEqual("c10-12 3-3 4-4", TargetDeck.Ranges(presentation));

        TargetDeck.Text(presentation).Paragraphs[2].MergeWithNext();
        Assert.AreEqual("hre", First());
        Assert.AreEqual("c9-11 3-3", TargetDeck.Ranges(presentation));

        string First()
        {
            return ((ShapeTarget)BehaviorTargets.Resolve(EffectNodes.Of(slide.Timing!)[0])!).Resolve(slide).Text!.Value.Text;
        }
    }

    [TestMethod]
    [DataRow(TextSetMode.KeepFormatting)]
    [DataRow(TextSetMode.ClearFormatting)]
    public void NewText_KeepsTheRangesThatItReaches(TextSetMode mode)
    {
        using Presentation presentation = TargetDeck.WithEffects(TargetDeck.Paragraphs(0, 0), TargetDeck.Paragraphs(1, 1), TargetDeck.Paragraphs(2, 2), TargetDeck.Paragraphs(3, 3));
        long version = presentation.Version;
        TargetDeck.Text(presentation).SetText("Only\nTwo now", mode);

        Assert.AreEqual("0-0 1-1", TargetDeck.Ranges(presentation));
        Assert.AreEqual(version + 1, presentation.Version);
    }

    [TestMethod]
    public void AChange_InATransactionThatIsRolledBack_BringsTheEffectsBack()
    {
        using Presentation presentation = TargetDeck.WithEffects(TargetDeck.Paragraphs(0, 0), TargetDeck.Paragraphs(1, 1), TargetDeck.Paragraphs(2, 3));
        byte[] before = AnimationDeck.Save(presentation);
        using (var transaction = DeckTransaction.Begin(presentation))
        {
            TargetDeck.Text(presentation).RemoveParagraphAt(1);
            _ = TargetDeck.Text(presentation).InsertParagraph(0, "New");
            Assert.AreEqual("0-0 1-1 2-3", TargetDeck.Ranges(presentation));
            transaction.Rollback();
        }

        Assert.AreEqual("0-0 1-1 2-3", TargetDeck.Ranges(presentation));
        Assert.AreEqual(AnimationDeck.Tail(before, "/ppt/slides/slide1.xml"), AnimationDeck.Tail(AnimationDeck.Save(presentation), "/ppt/slides/slide1.xml"));
    }
}
