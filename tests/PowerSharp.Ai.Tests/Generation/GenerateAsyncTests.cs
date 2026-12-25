// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Ai.TestKit;
using PowerSharp.Ai.Tests.Features;
using PowerSharp.Disclosure;
using PowerSharp.Formats;
using PowerSharp.Pictures;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Generation;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-020")]
public sealed class GenerateAsyncTests
{
    private const string WithPictures = """
        {"slides":[{"kind":"picture","title":"A","image":{"source":"https://example.org/a.png","altText":"The shop"}},{"kind":"picture","title":"B","image":{"source":"https://evil.example/b.png"}}]}
        """;

    [TestMethod]
    public async Task Generate_BuildsLintsAndReports()
    {
        using ScriptedChatClient client = new ChatScript().Turn(static turn => turn.ExpectModelId("planner-1").Respond(GenerationScripts.Outline)).CreateClient();

        GenerationResult result = await GenerationScripts.GenerateAsync(GenerationScripts.Options(client) with { ModelId = "planner-1" });
        using Presentation deck = result.Presentation;

        client.VerifyAllConsumed();
        Assert.IsTrue(result.IsComplete);
        CollectionAssert.AreEqual((string[])["Plan for the shop", "Two goals for spring"], GenerationScripts.TitlesOf(deck));
        Assert.AreEqual("Both need the lease.", deck.Slides[1].Notes!.Text);
        Assert.HasCount(2, result.Report.Slides);
        Assert.IsNotNull(result.Report.Lint);
        Assert.AreEqual(1, result.Usage.Calls);
        Assert.AreEqual(0, result.ReviewRounds);

        foreach (Slide slide in deck.Slides)
        {
            Assert.Contains(new AiChangeRecord(ElementRef.Of(slide), AiChangeKind.Generated, "generateDeck", "planner-1", Disclosure.DisclosureDecks.Time), result.Changes);
        }

        Assert.IsTrue(result.Changes.Any(change => change.Ref == ElementRef.Of(deck.Slides[1].Notes!)));
    }

    [TestMethod]
    public async Task Generate_TheSameAnswers_GiveTheSameBytes()
    {
        byte[][] files = new byte[2][];
        for (int i = 0; i < files.Length; i++)
        {
            using ScriptedChatClient client = new ChatScript()
                .Respond(GenerationScripts.Outline)
                .Respond("""{"fixes":[],"operations":[{"op":"replaceText","target":"slide:257","find":"Two goals","replace":"The two goals"}]}""")
                .Respond(GenerationScripts.NoFixes).CreateClient();
            GenerationResult result = await GenerationScripts.GenerateAsync(GenerationScripts.Options(client) with { MaxReviewRounds = 1 });
            using Presentation deck = result.Presentation;
            Assert.AreEqual("The two goals for spring", deck.Slides[1].GetTitle());
            using var file = new MemoryStream();
            deck.Save(file, DocumentFormat.Pptx, new SaveOptions { TimeProvider = new GenerationScripts.Clock() });
            files[i] = file.ToArray();
        }

        CollectionAssert.AreEqual(files[0], files[1]);
    }

    [TestMethod]
    public async Task Generate_OnATemplate_UsesItsLayouts_AndLeavesItAlone()
    {
        using Presentation template = FakeModel.Deck(3);
        foreach (SlideLayout layout in template.Layouts)
        {
            layout.Name = "House " + layout.Name;
        }

        long version = template.Version;
        using ScriptedChatClient client = new ChatScript().Respond(GenerationScripts.Outline).CreateClient();
        GenerationResult result = await GenerationScripts.GenerateAsync(GenerationScripts.Options(client), template: template);
        using Presentation deck = result.Presentation;

        Assert.HasCount(2, deck.Slides);
        Assert.StartsWith("House ", deck.Slides[0].Layout!.Name);
        Assert.AreEqual(version, template.Version);
        Assert.HasCount(3, template.Slides);
    }

    [TestMethod]
    [Requirement("FR-AIS-204")]
    public async Task Pictures_ComeOnlyFromTheResolverOfTheCaller()
    {
        var pictures = new GenerationScripts.Pictures("https://example.org/a.png");
        using ScriptedChatClient client = new ChatScript().Respond(WithPictures).CreateClient();

        GenerationResult result = await GenerationScripts.GenerateAsync(GenerationScripts.Options(client) with { Resources = pictures });
        using Presentation deck = result.Presentation;

        CollectionAssert.AreEquivalent((string[])["https://example.org/a.png", "https://evil.example/b.png"], pictures.Asked.Distinct().ToArray());
        CollectionAssert.AreEqual((string[])["https://evil.example/b.png"], result.MissingImages.ToArray());
        Assert.HasCount(1, deck.Slides[0].Shapes.Descendants().OfType<PictureFrame>().ToArray());
        Assert.IsEmpty(deck.Slides[1].Shapes.Descendants().OfType<PictureFrame>().ToArray());
        Assert.AreEqual("B", deck.Slides[1].GetTitle());
    }

    [TestMethod]
    [Requirement("FR-AIS-204")]
    public async Task Pictures_WithoutAResolver_AreRefused()
    {
        using ScriptedChatClient client = new ChatScript().Respond(WithPictures).Respond(WithPictures).CreateClient();

        PowerSharpAiException failure = await Assert.ThrowsExactlyAsync<PowerSharpAiException>(() => GenerationScripts.GenerateAsync(GenerationScripts.Options(client) with { MaxRepairs = 1 }));

        Assert.HasCount(2, failure.Errors);
        Assert.AreEqual("/slides/0/image: There are no pictures. Leave image out.", failure.Errors[0]);
    }

    [TestMethod]
    [Requirement("FR-AIS-203")]
    public async Task PersonalData_IsHidden_AndComesBackIntoTheSlides()
    {
        using ScriptedChatClient client = new ChatScript().Turn(static turn => turn
            .Expect("The address is not sent.", static request => !request.Messages[1].Text.Contains("office@example.org", StringComparison.Ordinal))
            .Respond("""{"slides":[{"kind":"title","title":"Ask [EMAIL_1]"}]}""")).CreateClient();

        GenerationResult result = await GenerationScripts.GenerateAsync(
            GenerationScripts.Options(client) with { Redactor = new PatternRedactor() }, [new GenerationSource("Questions go to office@example.org.")]);
        using Presentation deck = result.Presentation;

        Assert.AreEqual("Ask office@example.org", deck.Slides[0].GetTitle());
    }

    [TestMethod]
    public async Task WrongArguments_AreRefused()
    {
        using ScriptedChatClient client = new ChatScript().CreateClient();
        GenerateOptions options = GenerationScripts.Options(client);

        _ = await Assert.ThrowsAsync<ArgumentException>(() => PresentationAssistant.GenerateAsync(" ", null, null, options));
        _ = await Assert.ThrowsAsync<ArgumentException>(() => GenerationScripts.GenerateAsync(options with { MaxSlides = 0 }));
        _ = await Assert.ThrowsAsync<ArgumentException>(() => GenerationScripts.GenerateAsync(options with { MaxReviewRounds = -1 }));
        _ = await Assert.ThrowsAsync<ArgumentException>(() => GenerationScripts.GenerateAsync(options with { Density = (ContentDensity)9 }));
        _ = await Assert.ThrowsAsync<ArgumentException>(() => GenerationScripts.GenerateAsync(options, [null!]));
    }
}
