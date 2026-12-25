// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Builder;
using PowerSharp.Ai.TestKit;
using PowerSharp.Ai.Tests.Features;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Translation;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-181")]
public sealed class OverflowFixerTests
{
    [TestMethod]
    public async Task NoSteps_ReportsTheOverflow()
    {
        TranslationResult result = await TranslateAsync(3, []);
        using Presentation deck = result.Presentation;
        Assert.AreEqual("PSL3820", result.Findings.Single().RuleId);
        Assert.AreEqual(24, SizeOf(deck));
    }

    [TestMethod]
    public async Task TextThatFits_IsLeftAlone()
    {
        TranslationResult result = await TranslateAsync(1, [OverflowStep.Autofit, OverflowStep.Shrink, OverflowStep.Split, OverflowStep.Error]);
        using Presentation deck = result.Presentation;
        Assert.IsEmpty(result.Findings);
        Assert.AreEqual(24, SizeOf(deck));
        Assert.HasCount(1, deck.Slides);
        Assert.HasCount(1, result.Changes);
    }

    [TestMethod]
    [DataRow(OverflowStep.Autofit)]
    [DataRow(OverflowStep.Shrink)]
    public async Task SmallerText_SolvesIt(OverflowStep step)
    {
        TranslationResult result = await TranslateAsync(2, [step]);
        using Presentation deck = result.Presentation;
        Assert.IsEmpty(result.Findings);
        double size = SizeOf(deck);
        if (step == OverflowStep.Shrink)
        {
            Assert.IsTrue(size is >= 12 and < 24, size.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        else
        {
            Assert.AreEqual(24, size);
            Assert.IsInstanceOfType<Autofit.Normal>(BodyOf(deck).Properties.Autofit);
        }
    }

    [TestMethod]
    public async Task Shrink_NeverGoesBelowTheSmallestSize()
    {
        TranslationResult result = await TranslateAsync(20, [OverflowStep.Autofit, OverflowStep.Shrink]);
        using Presentation deck = result.Presentation;
        Assert.AreEqual("PSL3820", result.Findings.Single().RuleId);
        Assert.AreEqual(24, SizeOf(deck));
    }

    [TestMethod]
    public async Task Split_PutsTheRestOnAFurtherSlide()
    {
        TranslationResult result = await TranslateAsync(6, [OverflowStep.Split]);
        using Presentation deck = result.Presentation;
        Assert.IsGreaterThan(1, deck.Slides.Count);
        Assert.IsEmpty(result.Findings);
        Assert.AreEqual(6, deck.Slides.Sum(static slide => ((AutoShape)slide.Shapes.Shapes[^1]).TextBody!.Paragraphs.Count), "No paragraph is lost.");
    }

    [TestMethod]
    public async Task Error_EndsTheRun_AndInPlaceNothingIsChanged()
    {
        using Presentation deck = Deck(4);
        long version = deck.Version;
        using ScriptedChatClient client = FakeModel.Translator(Longer);
        PowerSharpAiException failure = await Assert.ThrowsExactlyAsync<PowerSharpAiException>(() => PresentationAssistant.TranslateAsync(
            deck, "de-DE", new TranslateOptions { Client = client, InPlace = true, Overflow = new OverflowPolicy { Steps = [OverflowStep.Error] } }));
        Assert.AreEqual(AiFailureCause.Feature, failure.Cause);
        Assert.AreEqual(version, deck.Version);
    }

    private static async Task<TranslationResult> TranslateAsync(int paragraphs, IReadOnlyList<OverflowStep> steps)
    {
        using Presentation deck = Deck(paragraphs);
        using ScriptedChatClient client = FakeModel.Translator(Longer);
        return await PresentationAssistant.TranslateAsync(deck, "de-DE", new TranslateOptions { Client = client, Overflow = new OverflowPolicy { Steps = steps } });
    }

    // Two lines of 24 points fit; each paragraph has one line before the translation and two after it.
    private static string Longer(string text)
    {
        return text + " with many more words now";
    }

    private static Presentation Deck(int paragraphs)
    {
        Presentation deck = FakeModel.Deck();
        AutoShape shape = deck.Slides[0].AddText("Some words", width: 4, height: 1.1);
        TextBody body = shape.TextBody!;
        for (int i = 1; i < paragraphs; i++)
        {
            _ = body.AddParagraph("Some words");
        }

        body.Properties.Autofit = new Autofit.None();
        foreach (Run run in body.Paragraphs.SelectMany(static paragraph => paragraph.Items.OfType<Run>()))
        {
            run.Properties.Size = Length.FromPoints(24);
        }

        return deck;
    }

    private static TextBody BodyOf(Presentation deck)
    {
        return ((AutoShape)deck.Slides[0].Shapes.Shapes[^1]).TextBody!;
    }

    private static double SizeOf(Presentation deck)
    {
        return BodyOf(deck).Paragraphs[0].Items.OfType<Run>().First().Properties.Size!.Value.ToPoints();
    }
}
