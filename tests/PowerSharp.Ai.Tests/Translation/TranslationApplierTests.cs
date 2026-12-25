// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Ai.TestKit;
using PowerSharp.Ai.Tests.Features;
using PowerSharp.Disclosure;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Translation;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-040")]
[Requirement("FR-AIS-180")]
[Requirement("FR-AIS-181")]
public sealed class TranslationApplierTests
{
    [TestMethod]
    public async Task Translate_KeepsTheFormattingOfEveryRun()
    {
        using Presentation deck = FakeModel.Deck();
        Paragraph paragraph = deck.Slides[0].AddText("Sales grew by ").TextBody!.Paragraphs[0];
        _ = paragraph.AppendRun("12 percent", new RunProperties { Bold = true, Size = Length.FromPoints(28), Fill = new SolidFill(ColorSpec.FromSrgb(200, 0, 0)) });
        _ = paragraph.AppendRun(" in ");
        _ = paragraph.AppendRun("Europe", new RunProperties { Fill = new SolidFill(ColorSpec.FromSrgb(0, 0, 200)) });

        using ScriptedChatClient client = FakeModel.Translator(static text => text.ToUpperInvariant());
        TranslationResult result = await PresentationAssistant.TranslateAsync(deck, "de-DE", new TranslateOptions { Client = client });
        using Presentation german = result.Presentation;
        client.VerifyAllConsumed();

        Run[] runs = [.. BodyOf(german).Paragraphs[0].Items.OfType<Run>()];
        CollectionAssert.AreEqual((string[])["SALES GREW BY ", "12 PERCENT", " IN ", "EUROPE"], runs.Select(static run => run.Text).ToArray());
        Assert.IsTrue(runs[1].Properties.Bold);
        Assert.AreEqual(28d, runs[1].Properties.Size!.Value.ToPoints(), 0.01);
        Assert.AreEqual(new SolidFill(ColorSpec.FromSrgb(200, 0, 0)), runs[1].Properties.Fill);
        Assert.AreEqual(new SolidFill(ColorSpec.FromSrgb(0, 0, 200)), runs[3].Properties.Fill);
        Assert.IsNull(runs[0].Properties.Fill);
        foreach (Run run in runs)
        {
            Assert.AreEqual("de-DE", run.Properties.Language);
        }

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(1, result.SegmentCount);
        Assert.AreEqual(1, result.TranslatedCount);
        Assert.AreEqual("translator-1", result.Changes.Single().ModelId);
        Assert.AreEqual(AiChangeKind.Edited, result.Changes.Single().Kind);
    }

    [TestMethod]
    public async Task Translate_MarksInAnotherOrder_TakeTheirFormattingAndLinkAlong()
    {
        using Presentation deck = FakeModel.Deck();
        Paragraph paragraph = deck.Slides[0].AddText("Read ").TextBody!.Paragraphs[0];
        _ = paragraph.AppendRun("the report", new RunProperties { ClickHyperlink = Hyperlink.ToUrl("https://example.com/report") });
        _ = paragraph.AppendLineBreak();
        _ = paragraph.AppendRun("now", new RunProperties { Bold = true });

        using ScriptedChatClient client = new ChatScript()
            .Respond("""{"segments":[{"id":1,"text":"<r id=\"4\">Jetzt</r><br id=\"3\"/><r id=\"2\">den Bericht</r><r id=\"1\"> lesen</r>"}]}""").CreateClient();
        using Presentation german = (await PresentationAssistant.TranslateAsync(deck, "de-DE", new TranslateOptions { Client = client })).Presentation;

        InlineItem[] items = [.. BodyOf(german).Paragraphs[0].Items.Where(static item => item is not Run { Text.Length: 0 })];
        Assert.HasCount(4, items);
        Assert.AreEqual("Jetzt", ((Run)items[0]).Text);
        Assert.IsTrue(((Run)items[0]).Properties.Bold);
        Assert.IsInstanceOfType<LineBreak>(items[1]);
        Assert.AreEqual("den Bericht", ((Run)items[2]).Text);
        Assert.IsNotNull(((Run)items[2]).Properties.ClickHyperlink);
        Assert.AreEqual(" lesen", ((Run)items[3]).Text);
        Assert.IsNull(((Run)items[3]).Properties.ClickHyperlink);
    }

    [TestMethod]
    [DataRow("ar-SA", "مرحبا")]
    [DataRow("he-IL", "שלום")]
    public async Task Translate_ToALanguageFromRightToLeft_SetsTheDirectionOfEveryParagraph(string language, string hello)
    {
        using Presentation deck = FakeModel.Deck();
        TextBody body = deck.Slides[0].AddText("Hello").TextBody!;
        _ = body.AddParagraph("2027");
        _ = body.AddParagraph("PowerSharp");

        using ScriptedChatClient client = FakeModel.Translator(text => text == "Hello" ? hello : text);
        using Presentation translated = (await PresentationAssistant.TranslateAsync(deck, language, new TranslateOptions { Client = client })).Presentation;

        IReadOnlyList<Paragraph> paragraphs = BodyOf(translated).Paragraphs;
        Assert.AreEqual(hello, paragraphs[0].Text);
        Assert.AreEqual("2027", paragraphs[1].Text);
        foreach (Paragraph paragraph in paragraphs)
        {
            Assert.IsTrue(paragraph.Properties.RightToLeft, paragraph.Text);
        }

        Assert.AreEqual(language, paragraphs[0].Items.OfType<Run>().Single().Properties.Language);
        Assert.AreEqual(language, paragraphs[2].Items.OfType<Run>().Single().Properties.Language, "A name that stays the same is a text of the new language too.");
        Assert.IsNull(BodyOf(deck).Paragraphs[0].Properties.RightToLeft);
    }

    [TestMethod]
    public async Task Translate_NotesTablesAndAltText_AreIncludedUnlessTheOptionsSayNo()
    {
        using Presentation deck = FakeModel.Deck();
        Slide slide = deck.Slides[0];
        slide.AddText("Body").AltText = "A <box>\nof text";
        slide.EnsureNotes().Text = "Speak";

        using ScriptedChatClient all = FakeModel.Translator(static text => text.Replace("Body", "Text", StringComparison.Ordinal).Replace("Speak", "Sprich", StringComparison.Ordinal).Replace("box", "Kiste", StringComparison.Ordinal));
        TranslationResult result = await PresentationAssistant.TranslateAsync(deck, "de-DE", new TranslateOptions { Client = all });
        using (Presentation german = result.Presentation)
        {
            Assert.AreEqual("Text", BodyOf(german).Paragraphs[0].Text);
            Assert.AreEqual("Sprich", german.Slides[0].Notes!.Text);
            Assert.AreEqual("A <Kiste> of text", german.Slides[0].Shapes.Shapes[^1].AltText);
            Assert.AreEqual(3, result.SegmentCount);
        }

        using ScriptedChatClient body = FakeModel.Translator(static text => text.ToUpperInvariant());
        using Presentation only = (await PresentationAssistant.TranslateAsync(deck, "de-DE", new TranslateOptions { Client = body, IncludeNotes = false, IncludeAltText = false })).Presentation;
        Assert.AreEqual("BODY", BodyOf(only).Paragraphs[0].Text);
        Assert.AreEqual("Speak", only.Slides[0].Notes!.Text);
        Assert.AreEqual("A <box>\nof text", only.Slides[0].Shapes.Shapes[^1].AltText);
    }

    [TestMethod]
    public async Task Translate_ManySegments_GoInSeveralCalls_AndOneThatFailsLeavesAPartialCopy()
    {
        using Presentation deck = FakeModel.Deck();
        TextBody body = deck.Slides[0].AddText("Line 0").TextBody!;
        for (int i = 1; i < 100; i++)
        {
            _ = body.AddParagraph("Line " + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        using ScriptedChatClient client = FakeModel.Translator(static text => text.Replace("Line", "Zeile", StringComparison.Ordinal), calls: 2);
        using (Presentation german = (await PresentationAssistant.TranslateAsync(deck, "de-DE", new TranslateOptions { Client = client })).Presentation)
        {
            Assert.AreEqual("Zeile 99", BodyOf(german).Paragraphs[99].Text);
        }

        using ScriptedChatClient broken = new ChatScript()
            .Turn(static turn => turn.Respond(static request => new(new Microsoft.Extensions.AI.ChatMessage(Microsoft.Extensions.AI.ChatRole.Assistant, FakeModel.Translate(request, static text => text.Replace("Line", "Zeile", StringComparison.Ordinal))))))
            .Turn(static turn => turn.Throw(new HttpRequestException("gone"))).CreateClient();
        PowerSharpAiException failure = await Assert.ThrowsExactlyAsync<PowerSharpAiException>(() => PresentationAssistant.TranslateAsync(deck, "de-DE", new TranslateOptions { Client = broken }));
        Assert.AreEqual(AiFailureCause.Client, failure.Cause);
        var partial = (TranslationResult)failure.PartialResult!;
        using Presentation half = partial.Presentation;
        Assert.IsFalse(partial.IsComplete);
        Assert.AreEqual(100, partial.SegmentCount);
        Assert.IsTrue(partial.TranslatedCount is > 0 and < 100);
        Assert.AreEqual("Zeile 0", BodyOf(half).Paragraphs[0].Text);
        Assert.AreEqual("Line 99", BodyOf(half).Paragraphs[99].Text);
    }

    [TestMethod]
    public async Task Translate_TextWithCharactersThatNobodySees_KeepsThem()
    {
        using Presentation deck = FakeModel.Deck();
        _ = deck.Slides[0].AddText("a\u200Eb\u00A0c & <d>");
        using ScriptedChatClient client = FakeModel.Translator(static text => text.Replace("a", "x", StringComparison.Ordinal).Replace("xmp;", "amp;", StringComparison.Ordinal));
        using Presentation translated = (await PresentationAssistant.TranslateAsync(deck, "de-DE", new TranslateOptions { Client = client })).Presentation;
        Assert.AreEqual("x\u200Eb\u00A0c & <d>", BodyOf(translated).Paragraphs[0].Text);
        Assert.DoesNotContain("\u200E", client.Requests[0].Messages[1].Text);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("not a language")]
    public async Task Translate_ToNoLanguage_IsRefusedBeforeAnyCall(string language)
    {
        using Presentation deck = FakeModel.Deck();
        using ScriptedChatClient client = new ChatScript().CreateClient();
        _ = await Assert.ThrowsExactlyAsync<ArgumentException>(() => PresentationAssistant.TranslateAsync(deck, language, new TranslateOptions { Client = client }));
        Assert.IsEmpty(client.Requests);
    }

    private static TextBody BodyOf(Presentation deck)
    {
        return ((AutoShape)deck.Slides[0].Shapes.Shapes[^1]).TextBody!;
    }
}
