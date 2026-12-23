// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations.Fonts;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Tests.Agent.Lint.Fixtures;
using PowerSharp.Rendering.Tests.Fonts;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Lint;

/// <summary>PSL1201, PSL1202 and PSL1205 (T12.20.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-456")]
public sealed class FontResolutionRuleTests
{
    [TestMethod]
    public void MissingFont_IsReportedOncePerSlide()
    {
        using var deck = new FontLintDeck();
        TextBody first = deck.Box("one", "Nowhere Sans");
        _ = deck.Box("two", "Nowhere Sans");
        _ = deck.Box("three");

        LintFinding finding = deck.Findings("PSL1201").Single();

        Assert.AreEqual(DiagnosticSeverity.Warning, finding.Severity);
        Assert.AreEqual(ElementRef.Of(first.Paragraphs[0].Items[0]), finding.Ref);
        StringAssert.Contains(finding.Message, "Nowhere Sans is drawn as Main Font in 2 places.");
        var fix = (ReplaceFontOperation)finding.SuggestedOps.Single();
        Assert.AreEqual(("Nowhere Sans", FontLintDeck.Main, false), (fix.From, fix.To, fix.IncludeTheme));
    }

    [TestMethod]
    [DataRow("Arial", "Liberation Sans", 0)]
    [DataRow("Cambria", "Caladea", 0)]
    [DataRow("Calibri Light", "Carlito", 1, DisplayName = "Carlito has the widths of Calibri, not of its light face")]
    [DataRow("Nowhere Sans", "Liberation Sans", 1)]
    public void SubstituteWithTheSameWidths_IsNotReported(string font, string installed, int expected)
    {
        using var deck = new FontLintDeck(EmbeddingTestFont.Create(installed));
        _ = deck.Box("text", font);

        Assert.HasCount(expected, deck.Findings("PSL1201"));
    }

    [TestMethod]
    public void MissingCharacters_AreNamedPerRun()
    {
        using var deck = new FontLintDeck();
        TextBody body = deck.Box("a\u4E2Db\u0416\u4E2D");
        _ = deck.Box("plain");

        LintFinding finding = deck.Findings("PSL1202").Single();

        Assert.AreEqual(DiagnosticSeverity.Error, finding.Severity);
        Assert.AreEqual(ElementRef.Of(body.Paragraphs[0].Items[0]), finding.Ref);
        StringAssert.Contains(finding.Message, "2 characters are missing: U+0416 U+4E2D.");
        Assert.IsEmpty(finding.SuggestedOps, "No available font has them.");
    }

    [TestMethod]
    public void SynthesizedBold_IsReplacedByAFontThatHasIt()
    {
        using var deck = new FontLintDeck(EmbeddingTestFont.Create("Two Styles"), EmbeddingTestFont.Create("Two Styles", bold: true));
        TextBody body = deck.Box("strong");
        body.Paragraphs[0].Runs.First().Properties.Bold = true;
        TextBody real = deck.Box("strong", "Two Styles");
        real.Paragraphs[0].Runs.First().Properties.Bold = true;

        LintFinding finding = deck.Findings("PSL1205").Single();

        Assert.AreEqual(DiagnosticSeverity.Info, finding.Severity);
        Assert.AreEqual(ElementRef.Of(body.Paragraphs[0].Items[0]), finding.Ref);
        StringAssert.Contains(finding.Message, "Main Font has no bold face; it is synthesized in 1 places.");
        Assert.AreEqual("Two Styles", ((ReplaceFontOperation)finding.SuggestedOps.Single()).To);
    }

    [TestMethod]
    public void SynthesizedItalic_WithoutAnotherFont_HasNoSuggestion()
    {
        using var deck = new FontLintDeck();
        deck.Box("slanted").Paragraphs[0].Runs.First().Properties.Italic = true;

        LintFinding finding = deck.Findings("PSL1205").Single();

        StringAssert.Contains(finding.Message, "no italic face");
        Assert.IsEmpty(finding.SuggestedOps);
    }
}
