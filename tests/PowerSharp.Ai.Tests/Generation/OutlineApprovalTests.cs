// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Builder;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Generation;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-161")]
public sealed class OutlineApprovalTests
{
    [TestMethod]
    public async Task Approved_IsBuiltAsItIs()
    {
        DeckOutline? shown = null;
        using ScriptedChatClient client = new ChatScript().Respond(GenerationScripts.Outline).CreateClient();
        GenerationResult result = await GenerationScripts.GenerateAsync(GenerationScripts.Options(client) with
        {
            ApproveOutline = (outline, _) =>
            {
                shown = outline;
                return ValueTask.FromResult(OutlineDecision.Approved);
            },
        });
        using Presentation deck = result.Presentation;

        Assert.AreSame(shown, result.Outline);
        CollectionAssert.AreEqual((string[])["Plan for the shop", "Two goals for spring"], GenerationScripts.TitlesOf(deck));
    }

    [TestMethod]
    public async Task Edited_IsBuiltInTheOtherOnesPlace()
    {
        using ScriptedChatClient client = new ChatScript().Respond(GenerationScripts.Outline).CreateClient();
        GenerationResult result = await GenerationScripts.GenerateAsync(GenerationScripts.Options(client) with
        {
            ApproveOutline = static (outline, _) => ValueTask.FromResult(OutlineDecision.Edited(outline with { Slides = [outline.Slides[0] with { Title = "My title" }] })),
        });
        using Presentation deck = result.Presentation;

        CollectionAssert.AreEqual((string[])["My title"], GenerationScripts.TitlesOf(deck));
        Assert.AreEqual("My title", result.Outline.Slides.Single().Title);
    }

    [TestMethod]
    public async Task Refused_BuildsNothing_AndReadsNoPicture()
    {
        var pictures = new GenerationScripts.Pictures("a.png");
        using ScriptedChatClient client = new ChatScript().Respond("""{"slides":[{"kind":"picture","title":"A","image":{"source":"a.png"}}]}""").CreateClient();

        PowerSharpAiException failure = await Assert.ThrowsExactlyAsync<PowerSharpAiException>(() => GenerationScripts.GenerateAsync(GenerationScripts.Options(client) with
        {
            Resources = pictures,
            ApproveOutline = static (_, _) => ValueTask.FromResult(OutlineDecision.Refuse("Too short.")),
        }));

        Assert.AreEqual(AiFailureCause.Refused, failure.Cause);
        Assert.AreEqual("Too short.", failure.Errors.Single());
        Assert.IsNull(failure.PartialResult);
        Assert.AreEqual(1, failure.Usage.Calls);
        Assert.IsEmpty(pictures.Asked);
    }

    [TestMethod]
    public async Task AnEditThatCannotBeBuilt_IsAFailureOfTheFeature()
    {
        using ScriptedChatClient client = new ChatScript().Respond(GenerationScripts.Outline).CreateClient();

        PowerSharpAiException failure = await Assert.ThrowsExactlyAsync<PowerSharpAiException>(() => GenerationScripts.GenerateAsync(GenerationScripts.Options(client) with
        {
            ApproveOutline = static (outline, _) => ValueTask.FromResult(OutlineDecision.Edited(outline with { Theme = "No such theme" })),
        }));

        Assert.AreEqual(AiFailureCause.Feature, failure.Cause);
        Assert.Contains("/theme", failure.InnerException!.Message);
    }
}
