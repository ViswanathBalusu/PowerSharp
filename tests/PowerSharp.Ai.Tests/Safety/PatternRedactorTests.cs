// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.Extensions.AI;
using PowerSharp.Ai.TestKit;
using PowerSharp.Ai.Tests.Features;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Safety;

/// <summary>SAF4: personal data is replaced before a text is sent and put back into the answer (T39.14.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-203")]
public sealed class PatternRedactorTests
{
    [TestMethod]
    [DataRow("Write to jo.doe+x@mail.example.com.", "Write to [EMAIL_1].")]
    [DataRow("jo@example.com, al@example.com, jo@example.com", "[EMAIL_1], [EMAIL_2], [EMAIL_1]")]
    [DataRow("Call +49 30 1234567 or (030) 1234567", "Call [PHONE_1] or [PHONE_2]")]
    [DataRow("Call 030 1234567 or 555-010-0199 now", "Call [PHONE_1] or [PHONE_2] now")]
    [DataRow("Card 4111 1111 1111 1111!", "Card [CARD_1]!")]
    [DataRow("Card 5555-5555-5555-4444", "Card [CARD_1]")]
    [DataRow("Card 4111 1111 1111 1112", "Card 4111 1111 1111 1112", DisplayName = "wrong check digit")]
    [DataRow("Sales: 1,200,300 in 2025, 2026 and 2027; 12.5 % of 3 000 000", "Sales: 1,200,300 in 2025, 2026 and 2027; 12.5 % of 3 000 000")]
    [DataRow("ID 12-345-Z", "ID [STAFF_ID_1]")]
    [DataRow("The text [EMAIL_1] and jo@example.com", "The text [TEXT_1] and [EMAIL_1]")]
    [DataRow("", "")]
    public void Redact_EachDetector_AndBack(string text, string expected)
    {
        var map = new RedactionMap(new PatternRedactor(new Dictionary<string, string> { ["STAFF_ID"] = "[0-9]{2}-[0-9]{3}-[A-Z]" }));
        string redacted = map.Redact(text);
        Assert.AreEqual(expected, redacted);
        Assert.AreEqual(text, map.Restore(redacted));
    }

    [TestMethod]
    [DataRow("staff", "[0-9]+")]
    [DataRow("STAFF", "(")]
    [DataRow("STAFF", @"([0-9])\1")]
    public void Patterns_ThatCannotBeUsed_AreRefused(string kind, string pattern)
    {
        _ = Assert.Throws<ArgumentException>(() => new PatternRedactor(new Dictionary<string, string> { [kind] = pattern }));
    }

    [TestMethod]
    public async Task Translate_SendsPlaceholders_AndPutsTheValuesBack()
    {
        using Presentation deck = Deck();
        using ScriptedChatClient client = FakeModel.Translator(static text => text.Replace("Write to", "Schreib an", StringComparison.Ordinal));
        using Presentation german = (await PresentationAssistant.TranslateAsync(deck, "de-DE", new TranslateOptions { Client = client, Redactor = new PatternRedactor() })).Presentation;
        Assert.AreEqual("Schreib an jo@example.com", ((AutoShape)german.Slides[0].Shapes.Shapes[^1]).TextBody!.Paragraphs[0].Text);
        Assert.DoesNotContain("jo@example.com", client.Requests[0].Messages[1].Text);
        Assert.Contains("[EMAIL_1]", client.Requests[0].Messages[1].Text);
    }

    [TestMethod]
    public async Task Translate_PlaceholderIsLost_AsksAgain()
    {
        using Presentation deck = Deck();
        using ScriptedChatClient client = new ChatScript()
            .Respond("""{"segments":[{"id":1,"text":"<r id=\"1\">Schreib</r>"}]}""")
            .Turn(static turn => turn.ExpectMessageContains(^1, "placeholder").Respond("""{"segments":[{"id":1,"text":"<r id=\"1\">Schreib an [EMAIL_1]</r>"}]}""")).CreateClient();
        using Presentation german = (await PresentationAssistant.TranslateAsync(deck, "de-DE", new TranslateOptions { Client = client, Redactor = new PatternRedactor() })).Presentation;
        client.VerifyAllConsumed();
        Assert.AreEqual("Schreib an jo@example.com", ((AutoShape)german.Slides[0].Shapes.Shapes[^1]).TextBody!.Paragraphs[0].Text);
    }

    [TestMethod]
    public async Task Ask_HidesValuesFromTheGeneratorAndTheModel()
    {
        using Presentation deck = Deck();
        using var generator = new ScriptedEmbeddingGenerator();
        using ScriptedChatClient client = new ChatScript().Respond("""{"found":true,"statements":[{"text":"Write to [EMAIL_1].","refs":[]}]}""").CreateClient();
        AnswerResult result = await PresentationAssistant.AskAsync(
            deck, "Is jo@example.com the address?", new AskOptions { Client = client, EmbeddingGenerator = generator, Redactor = new PatternRedactor() });
        Assert.AreEqual("Write to jo@example.com.", result.Text);
        Assert.DoesNotContain("jo@example.com", string.Join('\n', generator.Requests.SelectMany(static request => request)));
        foreach (ChatMessage message in client.Requests[0].Messages)
        {
            Assert.DoesNotContain("jo@example.com", message.Text);
        }
    }

    private static Presentation Deck()
    {
        Presentation deck = FakeModel.Deck();
        _ = deck.Slides[0].AddText("Write to jo@example.com");
        return deck;
    }
}
