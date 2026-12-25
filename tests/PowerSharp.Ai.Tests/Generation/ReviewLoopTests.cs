// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Ai.Generation;
using PowerSharp.Ai.Insights;
using PowerSharp.Ai.TestKit;
using PowerSharp.Ai.Tests.Features;
using PowerSharp.Disclosure;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Generation;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-163")]
public sealed class ReviewLoopTests
{
    // A picture without an alternative text, which the linter reports as long as it is missing.
    private const string WithPicture = """{"slides":[{"kind":"picture","title":"Sales grow","image":{"source":"a.png"}}]}""";

    [TestMethod]
    public async Task ARound_SendsTheSlidesAndTheFindings_AndAppliesTheOperations()
    {
        string? picture = null;
        using ScriptedChatClient client = new ChatScript()
            .Respond(WithPicture)
            .Turn(turn => turn
                .ExpectJsonSchema("deck_fixes")
                .ExpectMessageHasContent<DataContent>(1)
                .ExpectMessageContains(1, "Findings of the checker:\n<document_content>1 ")
                .Respond(request =>
                {
                    picture = PictureOf(request);
                    return Answer(new { op = "setAltText", target = picture, altText = "A curve that rises." }, new { op = "replaceText", target = "slide:256", find = "Sales grow", replace = "Sales grow to 5" });
                }))
            .CreateClient();

        GenerationResult result = await GenerationScripts.GenerateAsync(GenerationScripts.Options(client) with { Resources = new GenerationScripts.Pictures("a.png"), MaxReviewRounds = 1 });
        using Presentation deck = result.Presentation;

        client.VerifyAllConsumed();
        Assert.AreEqual(1, result.ReviewRounds);
        Assert.AreEqual("Sales grow to 5", deck.Slides[0].GetTitle());
        Assert.IsTrue(ElementRef.TryParse(picture!, out ElementRef? reference));
        Assert.AreEqual("A curve that rises.", ((Shapes.Shape)reference!.Resolve(deck).Node!).AltText);
        Assert.IsTrue(result.Changes.Any(change => change.Ref == reference && change.Kind == AiChangeKind.Edited));
        Assert.IsLessThan(result.Report.Lint!.Findings.Count, result.Findings.Count);
    }

    [TestMethod]
    public async Task TheLoop_EndsAtTheLimit()
    {
        using ScriptedChatClient client = new ChatScript()
            .Respond(WithPicture)
            .Respond("""{"fixes":[],"operations":[{"op":"replaceText","target":"slide:256","find":"Sales","replace":"Income"}]}""")
            .Respond("""{"fixes":[],"operations":[{"op":"replaceText","target":"slide:256","find":"Income","replace":"Profit"}]}""")
            .Respond(GenerationScripts.NoFixes).CreateClient();

        GenerationResult result = await GenerationScripts.GenerateAsync(GenerationScripts.Options(client) with { Resources = new GenerationScripts.Pictures("a.png"), MaxReviewRounds = 2 });
        using Presentation deck = result.Presentation;

        Assert.AreEqual(2, result.ReviewRounds);
        Assert.AreEqual(1, client.RemainingTurnCount);
        Assert.AreEqual("Profit grow", deck.Slides[0].GetTitle());
        Assert.IsNotEmpty(result.Findings, "The picture has no text, so only the limit ended the loop.");
    }

    [TestMethod]
    public async Task TheLoop_EndsWhenTheModelHasNothingToCorrect()
    {
        using ScriptedChatClient client = new ChatScript().Respond(WithPicture).Respond(GenerationScripts.NoFixes).CreateClient();

        GenerationResult result = await GenerationScripts.GenerateAsync(GenerationScripts.Options(client) with { Resources = new GenerationScripts.Pictures("a.png"), MaxReviewRounds = 5 });
        using Presentation deck = result.Presentation;

        client.VerifyAllConsumed();
        Assert.AreEqual(1, result.ReviewRounds);
    }

    [TestMethod]
    public async Task TheLoop_EndsWhenTheLinterIsClean_AlsoAfterAChange()
    {
        using ScriptedChatClient client = new ChatScript()
            .Respond(GenerationScripts.Outline)
            .Respond("""{"fixes":[],"operations":[{"op":"replaceText","target":"slide:257","find":"Two goals","replace":"The two goals"}]}""")
            .Respond(GenerationScripts.NoFixes).CreateClient();

        GenerationResult result = await GenerationScripts.GenerateAsync(GenerationScripts.Options(client) with { MaxReviewRounds = 5 });
        using Presentation deck = result.Presentation;

        Assert.AreEqual(1, result.ReviewRounds, string.Join('\n', result.Findings.Select(static finding => finding.Severity + " " + finding.RuleId + " " + finding.Message)));
        Assert.AreEqual("The two goals for spring", deck.Slides[1].GetTitle());
        Assert.IsTrue(result.Findings.All(static finding => finding.Severity < DiagnosticSeverity.Warning));
    }

    [TestMethod]
    [Requirement("FR-AIS-201")]
    [DataRow("""{"fixes":[],"operations":[{"op":"deleteElement","targets":["slide:999/shape:2"]}]}""", "/ops/0")]
    [DataRow("""{"fixes":[],"operations":[{"op":"embedFont","path":"/etc/passwd"}]}""", "/operations/0")]
    [DataRow("""{"fixes":[99],"operations":[]}""", "/fixes: The finding 99 has no solution.")]
    public async Task OperationsThatTheEngineRefuses_GoBack_AndChangeNothing(string answer, string error)
    {
        using ScriptedChatClient client = new ChatScript()
            .Respond(GenerationScripts.Outline)
            .Respond(answer)
            .Turn(turn => turn.ExpectMessageContains(^1, error).Respond(GenerationScripts.NoFixes)).CreateClient();

        GenerationResult result = await GenerationScripts.GenerateAsync(GenerationScripts.Options(client) with { MaxReviewRounds = 1 });
        using Presentation deck = result.Presentation;

        client.VerifyAllConsumed();
        CollectionAssert.AreEqual((string[])["Plan for the shop", "Two goals for spring"], GenerationScripts.TitlesOf(deck));
    }

    [TestMethod]
    public async Task ASolutionOfTheLinter_IsAppliedByItsNumber()
    {
        using Presentation deck = FakeModel.Deck();
        Shapes.Shape chart = Accessibility.AltTextDecks.AddChart(deck.Slides[0]);
        IReadOnlyList<LintFinding> findings = ReviewInput.Lint(deck, CancellationToken.None);
        int number = findings.Select(static (finding, i) => (finding, Number: i + 1)).Single(static item => item.finding.RuleId == "PSL3810").Number;
        using ScriptedChatClient client = new ChatScript().Turn(turn => turn
            .ExpectMessageContains(1, number + " (has a solution) PSL3810 ")
            .Respond("{\"fixes\":[" + number + "],\"operations\":[]}")).CreateClient();
        GenerateOptions options = GenerationScripts.Options(client) with { MaxReviewRounds = 1 };
        IReadOnlyList<AiChangeRecord> records = [];

        _ = await FeatureRun.RunAsync(
            "test",
            options,
            async run =>
            {
                await ReviewLoop.RunAsync(run, "test", deck, findings, options, (_, made) => records = made, CancellationToken.None);
                return true;
            },
            CancellationToken.None);

        client.VerifyAllConsumed();
        Assert.IsFalse(string.IsNullOrEmpty(chart.AltText));
        Assert.AreEqual(ElementRef.Of(chart), records.Single().Ref);
    }

    [TestMethod]
    [Requirement("FR-AIS-205")]
    public async Task ABudgetThatEndsInTheReview_LeavesTheBuiltDeck()
    {
        using ScriptedChatClient client = new ChatScript().Respond(GenerationScripts.Outline).CreateClient();

        PowerSharpAiException failure = await Assert.ThrowsExactlyAsync<PowerSharpAiException>(
            () => GenerationScripts.GenerateAsync(GenerationScripts.Options(client) with { MaxReviewRounds = 1, Budget = new AiBudget { MaxCalls = 1 } }));

        Assert.AreEqual(AiFailureCause.Budget, failure.Cause);
        var partial = (GenerationResult)failure.PartialResult!;
        using Presentation deck = partial.Presentation;
        Assert.IsFalse(partial.IsComplete);
        Assert.HasCount(2, deck.Slides);
        Assert.IsNotEmpty(partial.Changes);
    }

    [TestMethod]
    public async Task AModelWithoutEyes_GetsNoImage()
    {
        using ScriptedChatClient client = new ChatScript()
            .Respond(GenerationScripts.Outline)
            .Turn(static turn => turn.Expect("No image is sent.", static request => !request.Messages[1].Contents.OfType<DataContent>().Any()).Respond(GenerationScripts.NoFixes)).CreateClient();

        GenerationResult result = await GenerationScripts.GenerateAsync(GenerationScripts.Options(client) with { MaxReviewRounds = 1, IncludeImage = false });
        using Presentation deck = result.Presentation;

        client.VerifyAllConsumed();
    }

    private static ChatResponse Answer(params object[] operations)
    {
        return new ChatResponse(new ChatMessage(ChatRole.Assistant, JsonSerializer.Serialize(new { fixes = Array.Empty<int>(), operations })));
    }

    // The ref of the picture, from the finding that it has no alternative text.
    private static string PictureOf(RecordedChatRequest request)
    {
        return System.Text.RegularExpressions.Regex.Match(request.Messages[1].Text, "PSL3810 (slide:256/shape:[0-9]+): ").Groups[1].Value;
    }
}
