// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Lint.DocumentLintDecks;

namespace PowerSharp.Tests.Agent.Lint.Export;

/// <summary><see cref="LintOptions.Profile"/>: which rules a profile runs and which severities it raises (T27.23.01, spec 27 section 12.5).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PDF-488")]
public sealed class ExportLintProfileTests
{
    [TestMethod]
    [DataRow("export:pdf", "PSL2701 PSL2703 PSL2704 PSL2705 PSL2709")]
    [DataRow("export:pdf:pdf-2.0", "PSL2701 PSL2703 PSL2704 PSL2705 PSL2709")]
    [DataRow("export:pdf:pdfa-1b", "PSL2701 PSL2702 PSL2703 PSL2704 PSL2705 PSL2708 PSL2709")]
    [DataRow("export:pdf:pdfa-2b", "PSL2701 PSL2703 PSL2704 PSL2705 PSL2708 PSL2709")]
    [DataRow("export:pdf:pdfa-3b", "PSL2701 PSL2703 PSL2704 PSL2705 PSL2709")]
    [DataRow("export:pdf:pdfa-4", "PSL2701 PSL2703 PSL2704 PSL2705 PSL2708 PSL2709")]
    [DataRow("export:pdf:pdfa-4f", "PSL2701 PSL2703 PSL2704 PSL2705 PSL2709")]
    [DataRow("export:pdf:pdfua-1", "PSL2701 PSL2703 PSL2704 PSL2705 PSL2706 PSL2707 PSL2709 PSL3801 PSL3810 PSL3812")]
    [DataRow("export:pdf:PDFA-2A", "PSL2701 PSL2703 PSL2704 PSL2705 PSL2706 PSL2707 PSL2708 PSL2709 PSL3801 PSL3810 PSL3812")]
    [DataRow("export:pdf:pdfa-3b+pdfua-1", "PSL2701 PSL2703 PSL2704 PSL2705 PSL2706 PSL2707 PSL2709 PSL3801 PSL3810 PSL3812")]
    [DataRow("export:xps", "PSL2701 PSL2703 PSL2704 PSL2709 PSL2801")]
    [DataRow("export:svg", "PSL2701 PSL2703 PSL2704 PSL2709 PSL2901 PSL2902")]
    [DataRow("export:emf", "PSL2701 PSL2703 PSL2704 PSL2709 PSL2903")]
    [DataRow("export:html5", "PSL2703 PSL2704 PSL2709 PSL3001 PSL3002 PSL3003 PSL3006")]
    [DataRow("export:markdown", "PSL2703 PSL2704 PSL2709 PSL3004")]
    [DataRow("export:gif", "PSL2703 PSL2704 PSL2709 PSL3002 PSL3005")]
    [DataRow("export:png", "")]
    public void Profile_HasItsRules(string text, string rules)
    {
        Assert.IsTrue(ExportLintProfile.TryParse(text, out ExportLintProfile? profile));
        Assert.AreEqual(rules, string.Join(' ', profile.Rules));
        new LintOptions { Profile = text }.Validate();
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("pdf")]
    [DataRow("export:")]
    [DataRow("export:docx")]
    [DataRow("export:pdf:")]
    [DataRow("export:pdf:pdfa-9")]
    [DataRow("export:pdf:pdfa-2b:x")]
    [DataRow("export:svg:pdfa-2b")]
    public void WrongProfile_IsRefused_WithTheFormats(string text)
    {
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(new LintOptions { Profile = text }.Validate);
        Assert.Contains("markdown", exception.Message);
    }

    [TestMethod]
    public void ExportRules_RunOnlyWithAProfileThatHasThem()
    {
        using Presentation presentation = LinkedToHidden();
        Assert.IsEmpty(Find(presentation, new LintOptions(), "PSL2703"));
        Assert.IsEmpty(Find(presentation, new LintOptions().WithRule("PSL2703", new LintRuleSettings { Enabled = true }), "PSL2703"));
        Assert.IsEmpty(Find(presentation, new LintOptions { Profile = "export:png" }, "PSL2703"));
        Assert.HasCount(1, Find(presentation, new LintOptions { Profile = "export:pdf" }, "PSL2703"));
        Assert.HasCount(1, Find(presentation, new LintOptions { Profile = "export:svg", OnlyEnabledRules = true }, "PSL2703"));
        Assert.IsEmpty(Find(presentation, new LintOptions { Profile = "export:pdf" }.WithRule("PSL2703", new LintRuleSettings { Enabled = false }), "PSL2703"));
    }

    [TestMethod]
    public void OnlyEnabledRules_LeavesTheRulesOfTheProfileAlone()
    {
        using Presentation presentation = LinkedToHidden();
        LintReport report = new DeckLinter().Lint(presentation, new LintOptions { Profile = "export:pdf", OnlyEnabledRules = true });
        Assert.IsTrue(report.Findings.All(static finding => finding.RuleId.StartsWith("PSL27", StringComparison.Ordinal)), string.Join(", ", report.Findings.Select(static finding => finding.RuleId)));
    }

    [TestMethod]
    public void AccessibleProfile_MakesMissingTitlesAnError()
    {
        using Presentation presentation = Deck(1);
        Assert.AreEqual(DiagnosticSeverity.Warning, Find(presentation, new LintOptions(), "PSL3801").Single().Severity);
        Assert.AreEqual(DiagnosticSeverity.Warning, Find(presentation, new LintOptions { Profile = "export:pdf:pdfa-2b" }, "PSL3801").Single().Severity);
        Assert.AreEqual(DiagnosticSeverity.Error, Find(presentation, new LintOptions { Profile = "export:pdf:pdfua-1", OnlyEnabledRules = true }, "PSL3801").Single().Severity);
        LintOptions own = new LintOptions { Profile = "export:pdf:pdfua-1" }.WithRule("PSL3801", new LintRuleSettings { Severity = DiagnosticSeverity.Info });
        Assert.AreEqual(DiagnosticSeverity.Info, Find(presentation, own, "PSL3801").Single().Severity, "What the caller sets wins.");
    }

    [TestMethod]
    public void RuleOfAnotherPackage_IsNoted()
    {
        using Presentation presentation = Deck(1);
        LintReport report = new DeckLinter().Lint(presentation, new LintOptions { Profile = "export:xps" });
        Assert.IsTrue(report.Notes.Any(static note => note is { Kind: LintNoteKind.RuleNotRegistered, RuleId: "PSL2801" }));
    }

    private static Presentation LinkedToHidden()
    {
        Presentation presentation = Deck(2);
        Box(presentation.Slides[0], "jump").ClickAction = Hyperlink.ToSlide(presentation.Slides[1]);
        presentation.Slides[1].Hidden = true;
        return presentation;
    }

    private static LintFinding[] Find(Presentation presentation, LintOptions options, string rule)
    {
        return [.. new DeckLinter().Lint(presentation, options).Findings.Where(finding => finding.RuleId == rule)];
    }
}
