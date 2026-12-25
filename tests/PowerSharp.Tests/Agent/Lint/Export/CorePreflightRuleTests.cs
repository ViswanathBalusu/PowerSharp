// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Deck;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Media;
using static PowerSharp.Tests.Agent.Lint.DocumentLintDecks;

namespace PowerSharp.Tests.Agent.Lint.Export;

/// <summary>The rules of the export preflight that need no rendering: PSL2703, PSL2704 and PSL2706 to PSL2709 (T27.23.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PDF-488")]
public sealed class CorePreflightRuleTests
{
    private static readonly Rect2D s_box = new(Length.FromCentimeters(2), Length.FromCentimeters(3), Length.FromCentimeters(8), Length.FromCentimeters(6));
    // The rules of the renderer and of the exporters, which this project has not registered.
    private static readonly string[] s_elsewhere = ["PSL2701", "PSL2702", "PSL2705", "PSL2801", "PSL2901", "PSL2902", "PSL2903", "PSL3001", "PSL3002", "PSL3003", "PSL3005", "PSL3006"];
    private static readonly LintOptions s_pdf = Of("export:pdf");
    private static readonly LintOptions s_accessible = Of("export:pdf:pdfua-1");

    [TestMethod]
    [Requirement("FR-XPS-112")]
    [Requirement("FR-SVG-155")]
    [DataRow("export:pdf")]
    [DataRow("export:xps")]
    [DataRow("export:svg")]
    [DataRow("export:emf")]
    [DataRow("export:html")]
    public void LinkToAHiddenSlide_IsReported_AndShowingTheSlideClearsIt(string profile)
    {
        LintTestKit.For().Verify(new LintFixture
        {
            RuleId = "PSL2703",
            Positive = static () => Linked(hidden: true),
            Negative = static () => Linked(hidden: false),
            Options = Of(profile),
            SuggestsFix = true,
        });
    }

    [TestMethod]
    public void LinkToASlideThatIsNotSelected_LosesItsLink()
    {
        using Presentation presentation = Linked(hidden: false);
        var first = new HashSet<Slide> { presentation.Slides[0] };
        LintFinding finding = Find(presentation, "PSL2703", s_pdf with { Export = new ExportLintSettings { Slides = first } }).Single();
        Assert.Contains("not selected", finding.Message);
        Assert.IsInstanceOfType<SetHyperlinkOperation>(finding.SuggestedOps.Single());

        // The slide with the link is not exported itself.
        var second = new HashSet<Slide> { presentation.Slides[1] };
        Assert.IsEmpty(Find(presentation, "PSL2703", s_pdf with { Export = new ExportLintSettings { Slides = second } }));
    }

    [TestMethod]
    public void LinkToAHiddenSlide_ThatIsExported_IsNotReported()
    {
        using Presentation presentation = Linked(hidden: true);
        Assert.IsEmpty(Find(presentation, "PSL2703", s_pdf with { Export = new ExportLintSettings { IncludeHidden = true } }));
    }

    [TestMethod]
    [DataRow("javascript:alert(1)")]
    [DataRow("vbscript:msgbox(1)")]
    [DataRow("data:text/html,x")]
    public void LinkThatRunsCode_IsReported_AndRemoved(string address)
    {
        LintTestKit.For().Verify(new LintFixture
        {
            RuleId = "PSL2704",
            Positive = () => WithLink(Hyperlink.ToUrl(address, allowUnsafeScheme: true)),
            Negative = static () => WithLink(Hyperlink.ToUrl("https://example.com/")),
            Options = s_pdf,
            SuggestsFix = true,
        });
    }

    [TestMethod]
    public void MissingLanguage_IsTheOneOfMostText()
    {
        LintTestKit.For().Verify(new LintFixture
        {
            RuleId = "PSL2706",
            Positive = static () => InLanguages("x-none", "fr-FR"),
            Negative = static () => InLanguages("fr-FR", null),
            Options = s_accessible,
            SuggestsFix = true,
        });
        using Presentation presentation = InLanguages("x-none", "fr-FR");
        LintFinding finding = Find(presentation, "PSL2706", s_accessible).Single();
        Assert.AreEqual("fr-FR", ((SetPropertiesOperation)finding.SuggestedOps.Single()).Core!["language"]);
        Assert.IsEmpty(Find(presentation, "PSL2706", s_accessible with { Export = new ExportLintSettings { Language = "de" } }), "The request has the language.");
    }

    [TestMethod]
    public void MissingLanguage_OfTextWithoutAny_HasNoFix()
    {
        LintTestKit.For().Verify(new LintFixture
        {
            RuleId = "PSL2706",
            Positive = static () => InLanguages(null, null),
            Negative = static () => InLanguages("en-US", null),
            Options = s_accessible,
        });
    }

    [TestMethod]
    public void MissingTitle_IsTheOneOfTheFirstTitledSlide()
    {
        LintTestKit.For().Verify(new LintFixture
        {
            RuleId = "PSL2707",
            Positive = static () => Titled(null),
            Negative = static () => Titled("The report"),
            Options = s_accessible,
            SuggestsFix = true,
        });
        using Presentation presentation = Titled(null);
        Assert.IsEmpty(Find(presentation, "PSL2707", s_accessible with { Export = new ExportLintSettings { Title = "Mine" } }), "The request has the title.");
        Assert.IsEmpty(Find(presentation, "PSL2707", s_pdf), "The rule is one of the accessible profiles.");
    }

    [TestMethod]
    public void EmbeddedObjects_AreReported_WhenTheyAreAskedForAndForbidden()
    {
        LintTestKit.For().Verify(new LintFixture
        {
            RuleId = "PSL2708",
            Positive = static () => WithObject(),
            Negative = static () => Deck(),
            Options = Of("export:pdf:pdfa-2b") with { Export = new ExportLintSettings { EmbedsObjects = true } },
        });
        using Presentation presentation = WithObject();
        Assert.IsEmpty(Find(presentation, "PSL2708", new LintOptions { Profile = "export:pdf:pdfa-2b" }), "Nobody asked for the data.");
        Assert.IsEmpty(Find(presentation, "PSL2708", new LintOptions { Profile = "export:pdf:pdfa-3b", Export = new ExportLintSettings { EmbedsObjects = true } }));
    }

    [TestMethod]
    public void Media_IsCounted()
    {
        LintTestKit.For().Verify(new LintFixture { RuleId = "PSL2709", Positive = static () => WithVideo(), Negative = static () => Deck(), Options = s_pdf });
        using Presentation presentation = WithVideo();
        LintFinding finding = Find(presentation, "PSL2709", s_pdf).Single();
        Assert.AreEqual(1, finding.Values.Single(static value => value.Name == "videos").Number);
        Assert.AreEqual(0, finding.Values.Single(static value => value.Name == "sounds").Number);
        presentation.Slides[0].Hidden = true;
        Assert.IsEmpty(Find(presentation, "PSL2709", s_pdf), "The slide is not exported.");
    }

    private static LintOptions Of(string profile)
    {
        return new LintOptions { Profile = profile, Rules = s_elsewhere.ToDictionary(static id => id, static _ => new LintRuleSettings { Enabled = false }) };
    }

    private static LintFinding[] Find(Presentation presentation, string rule, LintOptions options)
    {
        return [.. new DeckLinter().Lint(presentation, options with { OnlyEnabledRules = true }).Findings.Where(finding => finding.RuleId == rule)];
    }

    private static Presentation Linked(bool hidden)
    {
        Presentation presentation = Deck(2);
        Box(presentation.Slides[0], "jump").ClickAction = Hyperlink.ToSlide(presentation.Slides[1]);
        presentation.Slides[1].Hidden = hidden;
        return presentation;
    }

    private static Presentation WithLink(Hyperlink link)
    {
        Presentation presentation = Deck();
        Box(presentation.Slides[0], "link").ClickAction = link;
        return presentation;
    }

    // Two texts, the second one longer.
    private static Presentation InLanguages(string? first, string? second)
    {
        Presentation presentation = Deck();
        presentation.DefaultTextStyle.GetLevel(1)?.DefaultRunProperties.Language = null;
        foreach ((string text, string? language) in new[] { ("one", first), ("a longer text", second) })
        {
            ((Run)Box(presentation.Slides[0], text).EnsureTextBody().Paragraphs[0].Items[0]).Properties.Language = language;
        }

        return presentation;
    }

    private static Presentation Titled(string? title)
    {
        Presentation presentation = Deck();
        Title(presentation.Slides[0], "Results");
        presentation.Properties.Core.Title = title;
        return presentation;
    }

    private static Presentation WithObject()
    {
        Presentation presentation = Deck();
        _ = presentation.Slides[0].Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(new byte[] { 1, 2, 3 }, "file.bin"), s_box);
        return presentation;
    }

    private static Presentation WithVideo()
    {
        Presentation presentation = Deck();
        _ = presentation.Slides[0].Shapes.Shapes.AddVideo(MediaDecks.Film, s_box, "video/mp4");
        return presentation;
    }
}
