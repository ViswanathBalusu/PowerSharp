// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.Formats;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Builder;

/// <summary>What the builder does with text that does not fit, measured by the layout engine (T38.08.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-070")]
public sealed class OverflowPolicyTests
{
    private const string Sentence = "This sentence has some words that fill a line of the slide and go on for a while.";

    [TestMethod]
    public void TextThatFits_IsLeftAlone()
    {
        using Presentation deck = Build(3, null, out BuildReport report);
        Assert.IsEmpty(report.Slides[0].Slides[0].Overflow);
        Assert.IsNull(Bodies(deck).Single().Properties.Autofit);
    }

    [TestMethod]
    public void Autofit_ComesFirstWhileTheTextStaysReadable()
    {
        using Presentation deck = Build(9, null, out BuildReport report);
        OverflowAction action = report.Slides[0].Slides[0].Overflow.Single();
        Assert.AreEqual(OverflowStep.Autofit, action.Step);
        Autofit.Normal autofit = Assert.IsInstanceOfType<Autofit.Normal>(Bodies(deck).Single().Properties.Autofit);
        Assert.IsLessThan(1.0, autofit.FontScale!.Value.ToFraction());
        Assert.IsGreaterThanOrEqualTo(12.0, action.FontSizePoints!.Value);
    }

    [TestMethod]
    public void Shrink_StopsAtTheSmallestSize()
    {
        using Presentation deck = Build(9, new OverflowPolicy { Steps = [OverflowStep.Shrink, OverflowStep.Split], MinFontSizePoints = 14 }, out BuildReport report);
        OverflowAction action = report.Slides[0].Slides[0].Overflow.Single();
        Assert.AreEqual(OverflowStep.Shrink, action.Step);
        TextBody body = Bodies(deck).Single();
        double[] sizes = [.. body.Paragraphs.SelectMany(static paragraph => paragraph.Runs).Select(static run => run.Properties.Size!.Value.ToPoints())];
        Assert.AreEqual(sizes.Min(), action.FontSizePoints);
        Assert.IsGreaterThanOrEqualTo(14.0, sizes.Min());
        AssertFits(deck);
    }

    [TestMethod]
    public void TooMuchForTheSmallestSize_IsSplitAtFullSize()
    {
        using Presentation deck = Build(30, null, out BuildReport report);
        Assert.IsGreaterThan(2, deck.Slides.Count);
        Assert.IsTrue(report.Slides[0].Slides.SkipLast(1).All(static slide => slide.Overflow.Single().Step == OverflowStep.Split));
        Assert.AreEqual("T", TitleOf(deck.Slides[0]));
        Assert.IsTrue(deck.Slides.Skip(1).All(static slide => TitleOf(slide) == "T (cont.)"));
        AssertComplete(deck, 30);
        AssertFits(deck);
        Assert.IsTrue(Bodies(deck).SelectMany(static body => body.Paragraphs).All(static paragraph => paragraph.Runs.All(static run => run.Properties.Size is null)));
        Assert.IsTrue(Bodies(deck).All(static body => body.Properties.Autofit is null), "All slides show the same size.");
    }

    [TestMethod]
    public void TheOrderOfTheSteps_IsTheConfiguredOne()
    {
        using Presentation deck = Build(9, new OverflowPolicy { Steps = [OverflowStep.Split, OverflowStep.Autofit] }, out BuildReport report);
        Assert.AreEqual(OverflowStep.Split, report.Slides[0].Slides[0].Overflow.Single().Step);
        AssertComplete(deck, 9);
        AssertFits(deck);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void NoStepThatHelps_IsAnErrorOrAWarning(bool isError)
    {
        OverflowStep[] steps = isError ? [OverflowStep.Autofit, OverflowStep.Shrink, OverflowStep.Error] : [OverflowStep.Autofit, OverflowStep.Shrink];
        DeckBuildResult result = DeckBuilder.Build(Outline(60), Options(new OverflowPolicy { Steps = steps }));
        using Presentation? deck = result.Presentation;
        Assert.AreEqual(isError, deck is null);
        IReadOnlyList<PowerSharp.AgentInterface.Operations.OpError> problems = isError ? result.Report.Errors : result.Report.Warnings;
        Assert.AreEqual("PSA1207", problems.Single().Code);
        Assert.AreEqual("/slides/0/bullets", problems.Single().JsonPointer);
    }

    [TestMethod]
    public void TheNumberOfContinuations_IsLimited()
    {
        DeckBuildResult result = DeckBuilder.Build(Outline(120), Options(new OverflowPolicy { Steps = [OverflowStep.Split, OverflowStep.Error], MaxContinuationSlides = 1 }));
        Assert.IsNull(result.Presentation);
        Assert.AreEqual("PSA1207", result.Report.Errors.Single().Code);
    }

    [TestMethod]
    public void AParagraphLongerThanASlide_IsCutBetweenWords()
    {
        string text = string.Join(' ', Enumerable.Repeat(Sentence, 60));
        DeckBuildResult result = DeckBuilder.Build(new DeckOutline { Slides = [new OutlineSlide { Title = "T", Body = text }] }, Options(null));
        using Presentation deck = result.Presentation!;
        Assert.IsGreaterThan(1, deck.Slides.Count);
        Assert.AreEqual(text, string.Join(' ', Bodies(deck).Select(static body => body.GetPlainText())));
        AssertFits(deck);
    }

    [TestMethod]
    public void ANumberedList_GoesOnCounting()
    {
        string text = string.Join('\n', Enumerable.Range(1, 40).Select(static i => i + ". " + Sentence));
        DeckBuildResult result = DeckBuilder.Build(new DeckOutline { Slides = [new OutlineSlide { Title = "T", Body = text }] }, Options(null));
        using Presentation deck = result.Presentation!;
        int first = 1;
        foreach (TextBody body in Bodies(deck))
        {
            Bullet.AutoNumber number = Assert.IsInstanceOfType<Bullet.AutoNumber>(body.Paragraphs[0].Properties.Bullet);
            Assert.AreEqual(first, number.StartAt);
            first += body.Paragraphs.Count;
        }

        Assert.AreEqual(41, first);
    }

    [TestMethod]
    public void SubItems_StayWithTheirParent()
    {
        var slide = new OutlineSlide
        {
            Title = "T",
            Bullets = [.. Enumerable.Range(0, 10).Select(static i => new OutlineBullet { Text = Sentence, Items = [new OutlineBullet { Text = Sentence }, new OutlineBullet { Text = Sentence }] })],
        };
        using Presentation deck = DeckBuilder.Build(new DeckOutline { Slides = [slide] }, Options(null)).Presentation!;
        Assert.IsGreaterThan(1, deck.Slides.Count);
        Assert.IsTrue(Bodies(deck).All(static body => body.Paragraphs[0].Level == 0 && body.Paragraphs[^1].Level == 1));
    }

    private static Presentation Build(int items, OverflowPolicy? policy, out BuildReport report)
    {
        DeckBuildResult result = DeckBuilder.Build(Outline(items), Options(policy));
        report = result.Report;
        Assert.IsEmpty(report.Errors);
        return result.Presentation!;
    }

    private static DeckOutline Outline(int items)
    {
        return new DeckOutline { Slides = [new OutlineSlide { Title = "T", Bullets = [.. Enumerable.Range(1, items).Select(static i => new OutlineBullet { Text = i + " " + Sentence })] }] };
    }

    private static BuildOptions Options(OverflowPolicy? policy)
    {
        return new BuildOptions { Layout = RenderingLayoutServices.Default, Overflow = policy! };
    }

    private static IEnumerable<TextBody> Bodies(Presentation deck)
    {
        return deck.Slides.Select(static slide => ((AutoShape)slide.Shapes.Shapes[1]).TextBody!);
    }

    private static string TitleOf(Slide slide)
    {
        return ((AutoShape)slide.Shapes.Shapes[0]).TextBody!.GetPlainText();
    }

    private static void AssertComplete(Presentation deck, int items)
    {
        string[] numbers = [.. Bodies(deck).SelectMany(static body => body.Paragraphs).Select(static paragraph => paragraph.Runs.First().Text.Split(' ')[0])];
        Assert.AreEqual(string.Join(' ', Enumerable.Range(1, items)), string.Join(' ', numbers));
    }

    private static void AssertFits(Presentation deck)
    {
        foreach (Slide slide in deck.Slides)
        {
            Assert.IsFalse(RenderingLayoutServices.Default.TextFit!.Measure(slide.Shapes.Shapes[1], CancellationToken.None).Overflows, "Slide " + slide.Number);
        }
    }
}
