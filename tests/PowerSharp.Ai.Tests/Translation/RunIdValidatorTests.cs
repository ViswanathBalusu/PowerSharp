// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Ai.TestKit;
using PowerSharp.Ai.Tests.Features;
using PowerSharp.Ai.Translation;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Translation;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-041")]
public sealed class RunIdValidatorTests
{
    [TestMethod]
    public void Read_EveryMarkOnce_GivesTheTextsInTheNewOrder()
    {
        IReadOnlyList<string> errors = RunIdValidator.Read(Segment(), "<r id=\"3\">des Plans</r> <r id=\"1\">Seite &amp; &lt;Teil&gt; </r><f id=\"2\">8</f>\n<br id=\"4\"/>", out IReadOnlyList<TranslatedMark> marks);
        Assert.IsEmpty(errors);
        Assert.AreEqual("3 1 2 4", string.Join(' ', marks.Select(static mark => mark.Mark.Id)));
        Assert.AreEqual("des Plans |Seite & <Teil> ||", string.Join('|', marks.Select(static mark => mark.Text)), "The text of a field is not the model's.");
    }

    [TestMethod]
    public void Read_TheMarkupItself_IsAccepted()
    {
        TranslationSegment segment = Segment();
        Assert.IsEmpty(RunIdValidator.Read(segment, segment.Markup, out IReadOnlyList<TranslatedMark> marks));
        CollectionAssert.AreEqual(segment.Marks.ToArray(), marks.Select(static mark => mark.Mark).ToArray());
        Assert.AreEqual("Page ", marks[0].Text);
    }

    [TestMethod]
    [DataRow("<r id=\"1\">a</r><f id=\"2\"/><r id=\"3\">b</r>", "the mark 4 is missing")]
    [DataRow("<r id=\"1\">a</r><f id=\"2\"/><r id=\"3\">b</r><r id=\"3\">c</r><br id=\"4\"/>", "the mark 3 is there more than once")]
    [DataRow("<r id=\"1\">a</r><f id=\"2\"/><r id=\"3\">b</r><br id=\"4\"/><r id=\"5\">c</r>", "the mark 5 does not belong")]
    [DataRow("<r id=\"1\">a</r><r id=\"2\">7</r><r id=\"3\">b</r><br id=\"4\"/>", "the mark 2 must be a <f>")]
    [DataRow("<r id=\"1\">a</r> and <f id=\"2\"/><r id=\"3\">b</r><br id=\"4\"/>", "text outside")]
    [DataRow("<r id=\"1\">a<f id=\"2\"/></r><r id=\"3\">b</r><br id=\"4\"/>", "text outside")]
    [DataRow("<r id=\"1\">a", "not closed")]
    [DataRow("<r id=\"1\">a\nb</r><f id=\"2\"/><r id=\"3\">b</r><br id=\"4\"/>", "line break")]
    [DataRow("<r id=\"1\"> </r><f id=\"2\"/><r id=\"3\"></r><br id=\"4\"/>", "no text")]
    public void Read_WrongMarks_SaysWhatIsWrong(string answer, string expected)
    {
        IReadOnlyList<string> errors = RunIdValidator.Read(Segment(), answer, out IReadOnlyList<TranslatedMark> marks);
        Assert.HasCount(1, errors);
        Assert.StartsWith("segment 1: ", errors[0]);
        Assert.Contains(expected, errors[0]);
        Assert.IsEmpty(marks);
    }

    [TestMethod]
    public void Read_EmptyAnswer_NamesEveryMark()
    {
        Assert.HasCount(4, RunIdValidator.Read(Segment(), string.Empty, out _));
    }

    [TestMethod]
    [Requirement("FR-AIS-070")]
    [DataRow("""<r id=\"1\">HELLO</r>""", DisplayName = "dropped")]
    [DataRow("""<r id=\"1\">HEL</r><r id=\"1\">LO</r><r id=\"2\">BIG</r>""", DisplayName = "duplicated")]
    [DataRow("""<r id=\"1\">HELLO</r><r id=\"2\">BIG</r><r id=\"9\">WORLD</r>""", DisplayName = "invented")]
    public async Task Translate_AnswerWithWrongMarks_IsAskedAgain_WithTheError(string wrong)
    {
        using Presentation deck = Deck();
        using ScriptedChatClient client = new ChatScript()
            .Respond("{\"segments\":[{\"id\":1,\"text\":\"" + wrong + "\"}]}")
            .Respond("""{"segments":[{"id":1,"text":"<r id=\"1\">HELLO </r><r id=\"2\">BIG</r>"}]}""").CreateClient();
        TranslationResult result = await PresentationAssistant.TranslateAsync(deck, "de-DE", new TranslateOptions { Client = client });
        using Presentation translated = result.Presentation;
        client.VerifyAllConsumed();
        Assert.AreEqual(1, result.Usage.Retries);
        Assert.Contains("egment 1", client.Requests[1].Messages[^1].Text);
        Assert.AreEqual("HELLO BIG", ((AutoShape)translated.Slides[0].Shapes.Shapes[^1]).TextBody!.Paragraphs[0].Text);
    }

    [TestMethod]
    [Requirement("FR-AIS-071")]
    public async Task Translate_MarksThatStayWrong_EndTheRunWithinTheRepairBudget()
    {
        using Presentation deck = Deck();
        const string Wrong = """{"segments":[{"id":1,"text":"<r id=\"1\">HELLO</r>"}]}""";
        using ScriptedChatClient client = new ChatScript().Respond(Wrong).Respond(Wrong).CreateClient();
        PowerSharpAiException failure = await Assert.ThrowsExactlyAsync<PowerSharpAiException>(
            () => PresentationAssistant.TranslateAsync(deck, "de-DE", new TranslateOptions { Client = client, MaxRepairs = 1 }));
        Assert.AreEqual(AiFailureCause.InvalidAnswer, failure.Cause);
        Assert.IsNotEmpty(failure.Errors);
        Assert.IsNull(failure.PartialResult);
        client.VerifyAllConsumed();
    }

    [TestMethod]
    public void Read_SegmentsMissingRepeatedOrUnknown_AreErrors()
    {
        TranslationSegment segment = Segment();
        string text = JsonSerializer.Serialize(segment.Markup);
        Assert.IsEmpty(Read("[{\"id\":1,\"text\":" + text + "}]", out int count));
        Assert.AreEqual(1, count);
        Assert.HasCount(1, Read("[]", out count));
        Assert.AreEqual(0, count);
        Assert.HasCount(1, Read("[{\"id\":1,\"text\":" + text + "},{\"id\":1,\"text\":" + text + "}]", out _));
        Assert.HasCount(1, Read("[{\"id\":1,\"text\":" + text + "},{\"id\":2,\"text\":\"x\"}]", out _));

        IReadOnlyList<string> Read(string segments, out int translated)
        {
            IReadOnlyList<string> errors = RunIdValidator.Read([segment], JsonElement.Parse("{\"segments\":" + segments + "}"), out IReadOnlyList<IReadOnlyList<TranslatedMark>> translations);
            translated = translations.Count;
            return errors;
        }
    }

    [TestMethod]
    [Requirement("TR-AIS-007")]
    public void Read_NewOverrideOfTheDirection_IsAnError_AndAReferenceIsRead()
    {
        var paragraph = new Paragraph();
        _ = paragraph.AppendRun("abc");
        TranslationSegment segment = new RunSegmenter().Add(paragraph)!;
        Assert.IsNotEmpty(RunIdValidator.Read(segment, "<r id=\"1\">a&#x202E;bc</r>", out _));
        Assert.IsEmpty(RunIdValidator.Read(segment, "<r id=\"1\">a&#x200F;b&#233;</r>", out IReadOnlyList<TranslatedMark> marks));
        Assert.AreEqual("a\u200Fb\u00E9", marks[0].Text);
    }

    private static Presentation Deck()
    {
        Presentation deck = FakeModel.Deck();
        _ = deck.Slides[0].AddText("Hello ").TextBody!.Paragraphs[0].AppendRun("big", new RunProperties { Bold = true });
        return deck;
    }

    private static TranslationSegment Segment()
    {
        var paragraph = new Paragraph();
        _ = paragraph.AppendRun("Page ");
        paragraph.InsertItem(1, new TextField(FieldType.SlideNumber) { CachedText = "7" });
        _ = paragraph.AppendRun("of the plan");
        _ = paragraph.AppendLineBreak();
        return new RunSegmenter().Add(paragraph)!;
    }
}
