// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Ai.Notes;
using PowerSharp.Ai.TestKit;
using PowerSharp.Ai.Tests.Features;
using PowerSharp.Disclosure;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Notes;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-171")]
public sealed class NotesGeneratorTests
{
    [TestMethod]
    public async Task Generate_WritesNotesFromTheSlideAndTheSources_AndSkipsSlidesThatHaveSome()
    {
        using Presentation deck = Deck();
        deck.Slides[1].EnsureNotes().Text = "Mine";
        using ScriptedChatClient client = new ChatScript().Turn(static turn => turn
            .ExpectJsonSchema("speaker_notes")
            .ExpectMessageContains(1, "Text of slide 0")
            .ExpectMessageContains(1, "Number of words: 60")
            .ExpectMessageContains(1, "Source 1:\n<document_content>The plant opened in May.</document_content>")
            .Respond("""{"notes":"Welcome.\n\n The plant opened in May. "}""")).CreateClient();

        NotesResult result = await PresentationAssistant.GenerateNotesAsync(deck, new NotesOptions { Client = client, TargetWords = 60, Sources = ["The plant opened in May."] });
        client.VerifyAllConsumed();
        Assert.AreEqual("Welcome.\nThe plant opened in May.", deck.Slides[0].Notes!.Text);
        Assert.AreEqual("Mine", deck.Slides[1].Notes!.Text);
        CollectionAssert.AreEqual(new[] { ElementRef.Of(deck.Slides[0]) }, result.Written.ToArray());
        CollectionAssert.AreEqual(new[] { ElementRef.Of(deck.Slides[1]) }, result.Skipped.ToArray());
        AiChangeRecord change = result.Changes.Single();
        Assert.AreEqual(ElementRef.Of(deck.Slides[0].Notes!), change.Ref);
        Assert.AreEqual(AiChangeKind.Generated, change.Kind);
    }

    [TestMethod]
    public async Task Generate_Overwrite_ReplacesNotes()
    {
        using Presentation deck = Deck();
        deck.Slides[0].EnsureNotes().Text = "Old";
        using ScriptedChatClient client = new ChatScript()
            .Turn(static turn => turn.Expect("The old notes are not in the prompt.", static request => !request.Messages[1].Text.Contains("Old", StringComparison.Ordinal)).Respond("""{"notes":"One"}"""))
            .Respond("""{"notes":"Two"}""").CreateClient();
        NotesResult result = await PresentationAssistant.GenerateNotesAsync(deck, new NotesOptions { Client = client, Overwrite = true });
        client.VerifyAllConsumed();
        Assert.AreEqual("One", deck.Slides[0].Notes!.Text);
        Assert.AreEqual("Two", deck.Slides[1].Notes!.Text);
        Assert.IsEmpty(result.Skipped);
        Assert.HasCount(2, result.Changes);
    }

    [TestMethod]
    public async Task Generate_NotesThatAreMuchTooLong_GoBack()
    {
        using Presentation deck = FakeModel.Deck();
        _ = deck.Slides[0].AddText("Text");
        using ScriptedChatClient client = new ChatScript()
            .Respond("""{"notes":"one two three four five six seven"}""")
            .Turn(static turn => turn.ExpectMessageContains(^1, "7 words").Respond("""{"notes":"one two three"}""")).CreateClient();
        _ = await PresentationAssistant.GenerateNotesAsync(deck, new NotesOptions { Client = client, TargetWords = 3 });
        client.VerifyAllConsumed();
        Assert.AreEqual("one two three", deck.Slides[0].Notes!.Text);
    }

    [TestMethod]
    public async Task Generate_HiddenSlides_AreLeftOutByDefault()
    {
        using Presentation deck = Deck();
        deck.Slides[0].Hidden = true;
        using ScriptedChatClient client = new ChatScript().Respond("""{"notes":"One"}""").CreateClient();
        _ = await PresentationAssistant.GenerateNotesAsync(deck, new NotesOptions { Client = client });
        Assert.IsNull(deck.Slides[0].Notes);
        Assert.AreEqual("One", deck.Slides[1].Notes!.Text);
    }

    [TestMethod]
    [DataRow("one two\nthree", 3)]
    [DataRow("", 0)]
    [DataRow("売上が伸びました", 4)]
    public void CountWords_CountsAsASpeakerDoes(string text, int words)
    {
        Assert.AreEqual(words, NotesGenerator.CountWords(text));
    }

    private static Presentation Deck()
    {
        Presentation deck = FakeModel.Deck(2);
        _ = deck.Slides[0].AddText("Text of slide 0");
        _ = deck.Slides[1].AddText("Text of slide 1");
        return deck;
    }
}
