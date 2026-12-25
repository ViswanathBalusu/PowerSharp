// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.Ai.TestKit;
using PowerSharp.Ai.Tests.Features;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Insights;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-190")]
[Requirement("FR-AIS-191")]
public sealed class QuestionAnswererTests
{
    [TestMethod]
    public async Task Ask_AnswersFromTheBestChunksOnly_AndCitesThem()
    {
        using Presentation deck = Deck();
        using ScriptedEmbeddingGenerator generator = Generator();
        string sales = ElementRef.Of(deck.Slides[0]).ToString();
        string team = ElementRef.Of(deck.Slides[2]).ToString();
        long version = deck.Version;
        using ScriptedChatClient client = new ChatScript().Turn(turn => turn
            .ExpectJsonSchema("answer")
            .ExpectMessageContains(1, "Sales grew by 12 percent")
            .ExpectMessageContains(1, "Question:\n<document_content>How did sales go?</document_content>")
            .Expect("The slide that does not match is not sent.", static request => !request.Messages[1].Text.Contains("Our team", StringComparison.Ordinal))
            .Respond(Answer(true, ("They grew by 12 percent.", [sales]), ("The team is happy.", [team])))).CreateClient();

        AnswerResult result = await PresentationAssistant.AskAsync(deck, "How did sales go?", new AskOptions { Client = client, EmbeddingGenerator = generator, MaxChunks = 2 });
        client.VerifyAllConsumed();
        Assert.IsTrue(result.IsFound);
        Assert.AreEqual("They grew by 12 percent. The team is happy.", result.Text);
        CollectionAssert.AreEqual(new[] { ElementRef.Of(deck.Slides[0]) }, result.Statements[0].Citations.ToArray());
        Assert.IsFalse(result.Statements[1].IsCited, "The slide exists, but the model has not read it.");
        Assert.HasCount(2, result.Retrieved);
        Assert.AreEqual(1, result.Retrieved[0].Score, 1e-6);
        Assert.AreEqual(version, deck.Version);
    }

    [TestMethod]
    public async Task Ask_DeckLacksTheAnswer_SaysSo()
    {
        using Presentation deck = Deck();
        using ScriptedEmbeddingGenerator generator = Generator();
        using ScriptedChatClient client = new ChatScript().Respond(Answer(false, ("But I know it.", []))).CreateClient();
        AnswerResult result = await PresentationAssistant.AskAsync(deck, "How did sales go?", new AskOptions { Client = client, EmbeddingGenerator = generator });
        Assert.IsFalse(result.IsFound);
        Assert.IsEmpty(result.Statements);
        Assert.AreEqual(string.Empty, result.Text);
        Assert.IsTrue(result.IsComplete);
    }

    [TestMethod]
    public async Task Ask_DeckWithoutText_CallsNobody()
    {
        using Presentation deck = FakeModel.Deck();
        using var generator = new ScriptedEmbeddingGenerator();
        using ScriptedChatClient client = new ChatScript().CreateClient();
        Assert.IsFalse((await PresentationAssistant.AskAsync(deck, "Why?", new AskOptions { Client = client, EmbeddingGenerator = generator })).IsFound);
        Assert.IsEmpty(generator.Requests);
    }

    [TestMethod]
    public async Task Ask_WithARetriever_EmbedsTheQuestionOnly_AndDeletedSlidesAreNoSource()
    {
        using Presentation deck = Deck();
        using ScriptedEmbeddingGenerator generator = Generator();
        string sales = ElementRef.Of(deck.Slides[0]).ToString();
        var retriever = new InMemoryRetriever(await PresentationAssistant.EmbedChunksAsync(deck, generator));
        deck.Slides.RemoveAt(0);
        int before = generator.EmbeddedTextCount;
        using ScriptedChatClient client = new ChatScript().Respond(Answer(true, ("They grew.", [sales]))).CreateClient();
        AnswerResult result = await PresentationAssistant.AskAsync(deck, "How did sales go?", new AskOptions { Client = client, EmbeddingGenerator = generator, Retriever = retriever });
        Assert.AreEqual(1, generator.EmbeddedTextCount - before);
        Assert.IsFalse(result.Statements.Single().IsCited);
    }

    [TestMethod]
    [Requirement("FR-AIS-071")]
    public async Task Ask_GeneratorFails_IsAnErrorOfTheClient()
    {
        using Presentation deck = Deck();
        using ScriptedEmbeddingGenerator generator = Generator();
        generator.FailNextCall(new HttpRequestException("gone"));
        using ScriptedChatClient client = new ChatScript().CreateClient();
        PowerSharpAiException failure = await Assert.ThrowsExactlyAsync<PowerSharpAiException>(
            () => PresentationAssistant.AskAsync(deck, "How did sales go?", new AskOptions { Client = client, EmbeddingGenerator = generator }));
        Assert.AreEqual(AiFailureCause.Client, failure.Cause);
        Assert.AreEqual("ask", failure.Feature);
    }

    private static string Answer(bool found, params (string Text, string[] Refs)[] statements)
    {
        return JsonSerializer.Serialize(new { found, statements = statements.Select(static item => new { text = item.Text, refs = item.Refs }) });
    }

    private static Presentation Deck()
    {
        Presentation deck = FakeModel.Deck(3);
        _ = deck.Slides[0].AddText("Sales grew by 12 percent");
        _ = deck.Slides[1].AddText("Costs fell");
        _ = deck.Slides[2].AddText("Our team");
        return deck;
    }

    private static ScriptedEmbeddingGenerator Generator()
    {
        var generator = new ScriptedEmbeddingGenerator(2);
        generator.SetVector("Sales grew by 12 percent", [1, 0]);
        generator.SetVector("Costs fell", [1, 1]);
        generator.SetVector("Our team", [0, 1]);
        generator.SetVector("How did sales go?", [2, 0]);
        return generator;
    }
}
