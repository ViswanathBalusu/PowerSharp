// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Ai.TestKit;
using PowerSharp.Ai.Tests.Features;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Generation;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-020")]
[Requirement("FR-AIS-160")]
public sealed class OutlinePlannerTests
{
    [TestMethod]
    public async Task Plan_SendsTheTemplateTheLimitsAndTheRequest_AndReadsTheOutline()
    {
        using Presentation template = FakeModel.Deck();
        template.Layouts[0].Name = "House title";
        using ScriptedChatClient client = new ChatScript().Turn(static turn => turn
            .ExpectJsonSchema("deck_outline")
            .ExpectMessageContains(1, "Language: de-DE\nMost slides: 6\nMost bullets on a slide: 3\nPictures: none\n")
            .ExpectMessageContains(1, "House title")
            .Expect("The request is the last piece.", static request => request.Messages[1].Text.EndsWith("Request:\n<document_content>A plan for the second shop</document_content>\n", StringComparison.Ordinal))
            .Respond(GenerationScripts.Outline)).CreateClient();

        GenerationResult result = await GenerationScripts.GenerateAsync(GenerationScripts.Options(client) with { Density = ContentDensity.Brief, Language = "de-DE" }, template: template);
        using Presentation deck = result.Presentation;

        client.VerifyAllConsumed();
        Assert.AreEqual("Plan", result.Outline.Title);
        Assert.HasCount(2, result.Outline.Slides);
        Assert.HasCount(1, template.Slides);
    }

    [TestMethod]
    [DataRow(ContentDensity.Brief, 6, 3)]
    [DataRow(ContentDensity.Standard, 12, 5)]
    [DataRow(ContentDensity.Detailed, 20, 8)]
    public async Task Plan_ThatIsLargerThanTheDensity_GoesBack(ContentDensity density, int slides, int bullets)
    {
        using ScriptedChatClient client = new ChatScript()
            .Respond(GenerationScripts.OutlineOf(slides + 1, 1))
            .Turn(turn => turn.ExpectMessageContains(^1, "/slides: The outline has " + (slides + 1) + " slides. At most " + slides).Respond(GenerationScripts.OutlineOf(1, bullets + 1)))
            .Turn(turn => turn.ExpectMessageContains(^1, "/slides/0/bullets: There are " + (bullets + 1) + " bullets").Respond(GenerationScripts.OutlineOf(slides, bullets))).CreateClient();

        GenerationResult result = await GenerationScripts.GenerateAsync(GenerationScripts.Options(client) with { Density = density });
        using Presentation deck = result.Presentation;

        client.VerifyAllConsumed();
        Assert.HasCount(slides, result.Outline.Slides);
        Assert.AreEqual(2, result.Usage.Retries);
    }

    [TestMethod]
    public async Task Plan_CountsTheListsOfABody_AndLowerLevels()
    {
        using ScriptedChatClient client = new ChatScript()
            .Respond("""{"slides":[{"title":"A","body":"- a\n- b\n1. c\n2. d"}]}""")
            .Turn(static turn => turn.ExpectMessageContains(^1, "There are 4 bullets").Respond("""{"slides":[{"title":"A","bullets":[{"text":"a","items":[{"text":"b"},{"text":"c"},{"text":"d"}]}]}]}"""))
            .Turn(static turn => turn.ExpectMessageContains(^1, "There are 4 bullets").Respond(GenerationScripts.Outline)).CreateClient();

        GenerationResult result = await GenerationScripts.GenerateAsync(GenerationScripts.Options(client) with { Density = ContentDensity.Brief });
        using Presentation deck = result.Presentation;

        client.VerifyAllConsumed();
    }

    [TestMethod]
    [DataRow("""{"slides":[]}""", "/slides: The outline has no slides.")]
    [DataRow("""{"theme":"No such theme","slides":[{"title":"A"}]}""", "/theme: There is no built-in theme")]
    [DataRow("""{"slides":[{"title":"A","image":{"source":"https://example.org/a.png"}}]}""", "/slides/0/image: There are no pictures.")]
    [DataRow("""{"template":"other.pptx","slides":[{"title":"A"}]}""", "template")]
    public async Task Plan_ThatCannotBeBuilt_GoesBack(string outline, string error)
    {
        using ScriptedChatClient client = new ChatScript()
            .Respond(outline)
            .Turn(turn => turn.ExpectMessageContains(^1, error).Respond(GenerationScripts.Outline)).CreateClient();

        GenerationResult result = await GenerationScripts.GenerateAsync(GenerationScripts.Options(client));
        using Presentation deck = result.Presentation;

        client.VerifyAllConsumed();
    }

    [TestMethod]
    public async Task Plan_ForATemplate_KeepsItsTheme()
    {
        using Presentation template = FakeModel.Deck();
        string theme = PowerSharp.Themes.BuiltInThemes.Names[0];
        using ScriptedChatClient client = new ChatScript()
            .Respond("{\"theme\":\"" + theme + "\",\"slides\":[{\"title\":\"A\"}]}")
            .Turn(static turn => turn.ExpectMessageContains(^1, "/theme: The template has its own theme.").Respond(GenerationScripts.Outline)).CreateClient();

        GenerationResult result = await GenerationScripts.GenerateAsync(GenerationScripts.Options(client), template: template);
        using Presentation deck = result.Presentation;

        client.VerifyAllConsumed();
    }

    [TestMethod]
    [Requirement("FR-AIS-151")]
    public async Task Plan_ForASmallModel_GetsTheNamesOfTheLayoutsOnly()
    {
        int length = 0;
        using ScriptedChatClient client = new ChatScript().Turn(turn => turn
            .ExpectMessageContains(1, "Template:\n<document_content>layout ")
            .Expect(request => length = request.Messages[1].Text.Length)
            .Respond(GenerationScripts.Outline)).CreateClient();

        GenerationResult result = await GenerationScripts.GenerateAsync(GenerationScripts.Options(client) with { Profile = AiPromptProfile.Compact });
        using Presentation deck = result.Presentation;

        client.VerifyAllConsumed();
        Assert.IsLessThan(3_000, length);
    }

    [TestMethod]
    [Requirement("FR-AIS-071")]
    public async Task Plan_ThatNeverFits_IsAFailureWithoutAPartialResult()
    {
        using ScriptedChatClient client = new ChatScript().Respond("{}").Respond("no").CreateClient();

        PowerSharpAiException failure = await Assert.ThrowsExactlyAsync<PowerSharpAiException>(() => GenerationScripts.GenerateAsync(GenerationScripts.Options(client) with { MaxRepairs = 1 }));

        Assert.AreEqual(AiFailureCause.InvalidAnswer, failure.Cause);
        Assert.IsNull(failure.PartialResult);
    }
}
