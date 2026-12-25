// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Ai.TestKit;
using PowerSharp.Ai.Tests.Features;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Insights;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-050")]
[Requirement("FR-AIS-190")]
public sealed class SummarizerTests
{
    [TestMethod]
    public async Task Summarize_CitesSlidesThatExist_AndFlagsTheRest()
    {
        using Presentation deck = Deck();
        string first = ElementRef.Of(deck.Slides[0]).ToString();
        long version = deck.Version;
        using ScriptedChatClient client = new ChatScript().Turn(turn => turn
            .ExpectJsonSchema("summary")
            .ExpectMessageContains(1, "refs: " + first + "\nSales grew")
            .ExpectMessageContains(1, "Most statements: 5")
            .Respond(Answer(("Sales grew.", [first, first, "slide:99999"]), ("Costs fell.", ["slide:99999", "nonsense"]), ("All is well.", [])))).CreateClient();

        SummaryResult result = await PresentationAssistant.SummarizeAsync(deck, new SummaryOptions { Client = client });
        client.VerifyAllConsumed();
        Assert.HasCount(3, result.Statements);
        CollectionAssert.AreEqual(new[] { ElementRef.Of(deck.Slides[0]) }, result.Statements[0].Citations.ToArray());
        CollectionAssert.AreEqual((bool[])[true, false, false], result.Statements.Select(static item => item.IsCited).ToArray());
        Assert.IsTrue(result.IsComplete);
        Assert.IsEmpty(result.Sections);
        Assert.IsEmpty(result.Changes);
        Assert.AreEqual(version, deck.Version);
    }

    [TestMethod]
    public async Task Summarize_Sections_GetTheirOwn_FromTheirSlidesOnly()
    {
        using Presentation deck = Deck();
        _ = deck.Sections.Add("Numbers", deck.Slides[0]);
        _ = deck.Sections.Add("Plans", deck.Slides[1]);
        string first = ElementRef.Of(deck.Slides[0]).ToString();
        string second = ElementRef.Of(deck.Slides[1]).ToString();
        using ScriptedChatClient client = new ChatScript()
            .Respond(Answer(("All.", [first])))
            .Respond(Answer(("Part one.", [first, second])))
            .Turn(turn => turn.Expect("Only the slides of the section are sent.", static request => !request.Messages[1].Text.Contains("Sales", StringComparison.Ordinal)).Respond(Answer(("Part two.", [second]))))
            .CreateClient();
        SummaryResult result = await PresentationAssistant.SummarizeAsync(deck, new SummaryOptions { Client = client, IncludeSections = true });
        client.VerifyAllConsumed();
        CollectionAssert.AreEqual((string[])["Numbers", "Plans"], result.Sections.Select(static item => item.Name).ToArray());
        CollectionAssert.AreEqual(new[] { ElementRef.Of(deck.Slides[0]) }, result.Sections[0].Statements.Single().Citations.ToArray(), "A slide of another section was not read.");
        Assert.AreEqual("Part two.", result.Sections[1].Statements.Single().Text);
    }

    [TestMethod]
    public async Task Summarize_LongDeck_GoesInParts_AndTheSourcesStay()
    {
        using Presentation deck = FakeModel.Deck(4);
        foreach (Slide slide in deck.Slides)
        {
            _ = slide.AddText(string.Concat(Enumerable.Repeat("Many words fill this slide. ", 250)));
        }

        string[] refs = [.. deck.Slides.Select(static slide => ElementRef.Of(slide).ToString())];
        var requests = new List<string>();
        var script = new ChatScript();
        for (int i = 0; i < 20; i++)
        {
            _ = script.Turn(turn => turn.Respond(request =>
            {
                requests.Add(request.Messages[1].Text);
                string[] seen = [.. refs.Where(reference => request.Messages[1].Text.Contains("refs: " + reference, StringComparison.Ordinal))];
                return new(new Microsoft.Extensions.AI.ChatMessage(Microsoft.Extensions.AI.ChatRole.Assistant, Answer(("Part.", seen))));
            }));
        }

        using ScriptedChatClient client = script.CreateClient();
        SummaryResult result = await PresentationAssistant.SummarizeAsync(deck, new SummaryOptions { Client = client, Profile = AiPromptProfile.Compact });
        Assert.IsGreaterThan(2, requests.Count);
        Assert.AreEqual("Part.", result.Statements.Single().Text);
        Assert.IsTrue(result.Statements.Single().IsCited);
        Assert.DoesNotContain("Many words", requests[^1]);
    }

    [TestMethod]
    [Requirement("FR-AIS-071")]
    public async Task Summarize_SectionFails_GivesTheSummaryOfTheDeck()
    {
        using Presentation deck = Deck();
        _ = deck.Sections.Add("Numbers", deck.Slides[0]);
        using ScriptedChatClient client = new ChatScript().Respond(Answer(("All.", []))).Turn(static turn => turn.Throw(new HttpRequestException("gone"))).CreateClient();
        PowerSharpAiException failure = await Assert.ThrowsExactlyAsync<PowerSharpAiException>(
            () => PresentationAssistant.SummarizeAsync(deck, new SummaryOptions { Client = client, IncludeSections = true }));
        var partial = (SummaryResult)failure.PartialResult!;
        Assert.IsFalse(partial.IsComplete);
        Assert.AreEqual("All.", partial.Statements.Single().Text);
        Assert.AreEqual(2, partial.Usage.Calls);
    }

    [TestMethod]
    public async Task Summarize_EmptyDeck_CallsNobody()
    {
        using Presentation deck = FakeModel.Deck();
        using ScriptedChatClient client = new ChatScript().CreateClient();
        Assert.IsEmpty((await PresentationAssistant.SummarizeAsync(deck, new SummaryOptions { Client = client })).Statements);
    }

    internal static string Answer(params (string Text, string[] Refs)[] statements)
    {
        return System.Text.Json.JsonSerializer.Serialize(new { statements = statements.Select(static item => new { text = item.Text, refs = item.Refs }) });
    }

    private static Presentation Deck()
    {
        Presentation deck = FakeModel.Deck(2);
        _ = deck.Slides[0].AddText("Sales grew");
        _ = deck.Slides[1].AddText("Costs fell");
        return deck;
    }
}
