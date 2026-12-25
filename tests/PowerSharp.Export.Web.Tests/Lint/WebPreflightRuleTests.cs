// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Lint.Export;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Animation;
using PowerSharp.Export.Web.Lint;
using PowerSharp.Export.Web.Tests.Html5;
using PowerSharp.Imaging;
using PowerSharp.Media;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Transitions;

namespace PowerSharp.Export.Web.Tests.Lint;

/// <summary>PSL3001 to PSL3006, what pages, films and Markdown files show in another way (T30.26.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-347")]
public sealed class WebPreflightRuleTests
{
    [TestMethod]
    [Requirement("FR-WEB-164")]
    public void EffectsThatFallBack_AreListed()
    {
        using Presentation deck = Html5Deck.Create(2);
        _ = Html5Deck.Add(deck, 0, 0, Html5Deck.FlyIn);
        Assert.IsEmpty(Find(deck, "PSL3001", "export:html5"));

        _ = Html5Deck.Add(deck, 0, 1, EffectPresets.Resolve(EffectType.Dissolve, effectClass: EffectClass.Entrance));
        LintFinding finding = Find(deck, "PSL3001", "export:html5").Single();
        Assert.Contains("1 effects", finding.Message);
        Assert.Contains("dissolve", finding.Message.ToLowerInvariant());
        Assert.IsEmpty(finding.SuggestedOps);

        // Without animations nothing plays.
        Assert.IsEmpty(Find(deck, "PSL3001", "export:html5", new ExportLintSettings { Options = new Html5ExportOptions { AnimateShapes = false } }));
        Assert.IsEmpty(Find(deck, "PSL3001", "export:html"));
    }

    [TestMethod]
    [Requirement("FR-WEB-164")]
    public void TransitionsThatFallBack_AreReported_AndAFadeClearsThem()
    {
        using Presentation deck = Html5Deck.Create(1, 1);
        deck.Slides[1].GetOrCreateTransition().Set(TransitionKind.Push);
        Assert.IsEmpty(Find(deck, "PSL3002", "export:html5"));

        deck.Slides[1].GetOrCreateTransition().Set(TransitionKind.Vortex);
        LintFinding finding = Find(deck, "PSL3002", "export:html5").Single();
        Assert.Contains("vortex", finding.Message);
        Assert.AreEqual(ApplyStatus.Applied, new OperationEngine(OperationRegistry.Core).Apply(deck, [.. finding.SuggestedOps], new ApplyOptions { Lint = false }).Status);
        Assert.AreEqual(TransitionKind.Fade, deck.Slides[1].Transition!.Kind);
        Assert.IsEmpty(Find(deck, "PSL3002", "export:html5"));
    }

    // The rule is in the core and does not see the player, so the two lists are compared here.
    [TestMethod]
    [Requirement("FR-WEB-164")]
    public void TheRuleKnowsTheTransitionsOfThePlayer()
    {
        using Presentation deck = Html5Deck.Create(1, 1);
        foreach (TransitionKind kind in Enum.GetValues<TransitionKind>().Where(static kind => kind != TransitionKind.Unknown))
        {
            deck.Slides[1].GetOrCreateTransition().Set(kind);
            _ = Html5Deck.Export(deck, null, out WebExportResult result);
            Assert.AreEqual(HtmlDeck.CountOf(result, "PS3012") == 0, UnsupportedTransitionRule.IsInPlayer(kind), kind.ToString());
        }
    }

    [TestMethod]
    public void MediaThatAPageDoesNotHold_IsReported()
    {
        using Presentation deck = Html5Deck.Create(0);
        MediaFrame film = deck.Slides[0].Shapes.Shapes.AddVideo(new byte[2 * 1024 * 1024], HtmlDeck.Box(10, 10, 100, 100), "video/mp4");
        Assert.IsEmpty(Find(deck, "PSL3003", "export:html5"));
        Assert.Contains("2 MB", Find(deck, "PSL3003", "export:html5", new ExportLintSettings { MaxEmbeddedMediaBytes = 1024 * 1024 }).Single().Message);
        Assert.IsEmpty(Find(deck, "PSL3003", "export:html5", new ExportLintSettings { MaxEmbeddedMediaBytes = 1024 * 1024, HasMediaFiles = true }));

        film.Source = new LinkedMedia(new Uri("https://media.example/film.mp4"));
        LintFinding finding = Find(deck, "PSL3003", "export:html").Single();
        Assert.Contains("linked", finding.Message);
        Assert.IsEmpty(finding.SuggestedOps);
    }

    [TestMethod]
    public void WhatTheFlavorHasNoSyntaxFor_IsCounted()
    {
        using Presentation deck = HtmlDeck.Create(["AB"]);
        _ = HtmlDeck.AddTable(deck.Slides[0], [["A", "B"]]);
        Assert.IsEmpty(Find(deck, "PSL3004", "export:markdown"));
        LintFinding finding = Find(deck, "PSL3004", "export:markdown", new ExportLintSettings { MissingConstructs = MarkdownConstructs.Tables | MarkdownConstructs.Math }).Single();
        Assert.Contains("tables", finding.Message);
        Assert.Contains("1 places", finding.Message);
        Assert.IsEmpty(finding.SuggestedOps);
    }

    [TestMethod]
    public void AGreatFilm_IsReported_WithItsFramesAndSize()
    {
        using Presentation deck = Html5Deck.Create(1, 1);
        Assert.IsEmpty(Find(deck, "PSL3005", "export:gif"));

        // Two slides without animations are two frames, so only the pixels count.
        LintFinding size = Find(deck, "PSL3005", "export:gif", new ExportLintSettings { Options = new GifExportOptions { FrameSize = new PixelSize(8000, 6000) } }).Single();
        Assert.Contains(" MB", size.Message);
        Assert.IsEmpty(size.SuggestedOps);

        _ = Html5Deck.Add(deck, 0, 0, Html5Deck.FadeIn, ms: 300_000);
        Assert.HasCount(1, Find(deck, "PSL3005", "export:gif", new ExportLintSettings { Options = new GifExportOptions { AnimateShapes = true, FrameSize = new PixelSize(16, 12) } }));
        Assert.IsEmpty(Find(deck, "PSL3005", "export:gif", new ExportLintSettings { Options = new GifExportOptions { FrameSize = new PixelSize(16, 12) } }));
    }

    [TestMethod]
    [Requirement("FR-WEB-073")]
    public void FontsThatThePageDoesNotHave_AreReported()
    {
        const int Restricted = 2;
        using Presentation deck = HtmlDeck.Create(["AB", "BA"]);
        Assert.IsEmpty(Find(deck, "PSL3006", "export:html", Options(new HtmlFontOptions(), 0)));

        LintFinding license = Find(deck, "PSL3006", "export:html", Options(new HtmlFontOptions(), Restricted)).Single();
        Assert.Contains("not embeddable", license.Message);
        Assert.Contains("2 places", license.Message);
        Assert.Contains("excluded", Find(deck, "PSL3006", "export:html5", Options(new HtmlFontOptions { ExcludedFamilies = [HtmlDeck.Family] }, 0, isHtml5: true)).Single().Message);

        // Who asks for a page without fonts knows it.
        Assert.IsEmpty(Find(deck, "PSL3006", "export:html", Options(new HtmlFontOptions { Embedding = HtmlFontEmbedding.None }, Restricted)));

        static ExportLintSettings Options(HtmlFontOptions fonts, int license, bool isHtml5 = false)
        {
            return new ExportLintSettings
            {
                Options = isHtml5 ? new Html5ExportOptions { Fonts = fonts, Rendering = HtmlDeck.Hermetic(license) } : new HtmlExportOptions { Fonts = fonts, Rendering = HtmlDeck.Hermetic(license) },
            };
        }
    }

    private static LintFinding[] Find(Presentation presentation, string rule, string profile, ExportLintSettings? settings = null)
    {
        LintReport report = new DeckLinter(new LintRuleRegistryBuilder().AddCore().Add(new WebLintModule()).Build()).Lint(presentation, new LintOptions { Profile = profile, OnlyEnabledRules = true, Export = settings });
        Assert.IsFalse(report.Notes.Any(static note => note.Kind == LintNoteKind.RuleFailed), string.Join("; ", report.Notes.Select(static note => note.Message)));
        return [.. report.Findings.Where(finding => finding.RuleId == rule)];
    }
}
