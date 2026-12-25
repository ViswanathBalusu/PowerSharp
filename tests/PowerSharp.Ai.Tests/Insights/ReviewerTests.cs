// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Ai.TestKit;
using PowerSharp.Ai.Tests.Accessibility;
using PowerSharp.Ai.Tests.Features;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Insights;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-050")]
[Requirement("FR-AIS-190")]
public sealed class ReviewerTests
{
    [TestMethod]
    public async Task Review_CombinesLintAndCritique_AndChangesNothing()
    {
        using Presentation deck = FakeModel.Deck();
        AutoShape box = deck.Slides[0].AddText("Update");
        _ = AltTextDecks.AddPicture(deck.Slides[0]);
        string slide = ElementRef.Of(deck.Slides[0]).ToString();
        string shape = ElementRef.Of(box).ToString();
        long version = deck.Version;

        using ScriptedChatClient client = new ChatScript().Turn(turn => turn
            .ExpectJsonSchema("review")
            .ExpectMessageHasContent<DataContent>(1)
            .ExpectMessageContains(1, "Findings of the checker:\n<document_content>PSL")
            .Respond(Answer(
                Finding(shape, "error", "The title says nothing.", new { op = "setText", target = shape, text = "Sales grew by 12 percent" }),
                Finding("slide:99999", "info", "There is a slide too many.", new { op = "deleteElement", targets = (string[])["slide:99999/shape:4"] })))).CreateClient();

        ReviewResult result = await PresentationAssistant.ReviewAsync(deck, new ReviewOptions { Client = client });
        client.VerifyAllConsumed();
        Assert.AreEqual(version, deck.Version);
        Assert.AreEqual("Update", box.TextBody!.Paragraphs[0].Text);
        Assert.IsEmpty(result.Changes);

        ReviewFinding opinion = result.Findings.Single(static item => item.Message == "The title says nothing.");
        Assert.IsNull(opinion.RuleId);
        Assert.AreEqual(DiagnosticSeverity.Error, opinion.Severity);
        Assert.AreEqual(ElementRef.Of(box), opinion.Ref);
        Assert.AreEqual(slide, opinion.Citations.Single().ToString());
        Assert.AreEqual("Sales grew by 12 percent", ((SetTextOperation)opinion.SuggestedOperations.Single()).Text);
        Assert.IsEmpty(opinion.RejectedOperations);

        ReviewFinding wrong = result.Findings.Single(static item => item.Message == "There is a slide too many.");
        Assert.IsNull(wrong.Ref);
        Assert.IsFalse(wrong.IsCited);
        Assert.IsEmpty(wrong.SuggestedOperations);
        Assert.IsNotEmpty(wrong.RejectedOperations);

        Assert.IsTrue(result.Findings.Any(static item => item.RuleId is not null), "The linter finds the picture without a text.");
        CollectionAssert.AreEqual(result.Findings.Select(static item => item.Severity).OrderDescending().ToArray(), result.Findings.Select(static item => item.Severity).ToArray());
    }

    [TestMethod]
    [Requirement("FR-AIS-201")]
    public async Task Review_OperationThatIsNotOffered_IsRefused()
    {
        using Presentation deck = FakeModel.Deck();
        _ = deck.Slides[0].AddText("Update");
        string slide = ElementRef.Of(deck.Slides[0]).ToString();
        using ScriptedChatClient client = new ChatScript()
            .Respond(Answer(Finding(slide, "info", "Bad.", new { op = "embedFont", path = "/etc/passwd" })))
            .Respond(Answer()).CreateClient();
        ReviewResult result = await PresentationAssistant.ReviewAsync(deck, new ReviewOptions { Client = client });
        client.VerifyAllConsumed();
        Assert.IsTrue(result.Findings.All(static item => item.RuleId is not null));
    }

    [TestMethod]
    [Requirement("FR-AIS-071")]
    public async Task Review_ClientFails_GivesTheFindingsOfTheLinter()
    {
        using Presentation deck = FakeModel.Deck();
        _ = AltTextDecks.AddPicture(deck.Slides[0]);
        using ScriptedChatClient client = new ChatScript()
            .Turn(static turn => turn.Expect("No image is sent.", static request => !request.Messages[1].Contents.OfType<DataContent>().Any()).Throw(new HttpRequestException("gone"))).CreateClient();
        PowerSharpAiException failure = await Assert.ThrowsExactlyAsync<PowerSharpAiException>(
            () => PresentationAssistant.ReviewAsync(deck, new ReviewOptions { Client = client, IncludeImage = false }));
        var partial = (ReviewResult)failure.PartialResult!;
        Assert.IsFalse(partial.IsComplete);
        Assert.IsNotEmpty(partial.Findings);
    }

    private static string Answer(params object[] findings)
    {
        return JsonSerializer.Serialize(new { findings });
    }

    private static object Finding(string reference, string severity, string message, params object[] operations)
    {
        return new { @ref = reference, refs = Array.Empty<string>(), severity, message, operations };
    }
}
