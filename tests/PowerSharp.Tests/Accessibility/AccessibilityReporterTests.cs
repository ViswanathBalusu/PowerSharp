// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using PowerSharp.Accessibility;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.Media;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Accessibility;

/// <summary>The accessibility report (T40.27.02, T35.18.04) and the tool <c>checkAccessibility</c>, with a deck for each status.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-220")]
[Requirement("NFR-NFR-218")]
public sealed class AccessibilityReporterTests
{
    private static readonly Rect2D s_box = new(Length.FromPoints(100), Length.FromPoints(100), Length.FromPoints(200), Length.FromPoints(100));

    [TestMethod]
    public void ACriterionWithAFinding_FailsWithTheFindingAndItsOperations()
    {
        using Presentation deck = NewDeck();
        Shape picture = deck.Slides[0].Shapes.Shapes.AddPicture(deck.Images.Add(ObjectDecks.Png).Reference);
        picture.AltText = null;
        picture.AltTextTitle = "A red dot";
        long version = deck.Version;

        AccessibilityReport report = new AccessibilityReporter().Create(deck);

        AccessibilityCriterionResult result = Of(report, "1.1.1");
        Assert.AreEqual(AccessibilityStatus.Fail, result.Status);
        Assert.AreEqual("10.1.1.1", result.Clause);
        LintFinding finding = Assert.ContainsSingle(result.Findings);
        Assert.AreEqual("PSL3810", finding.RuleId);
        Assert.AreEqual(ElementRef.Of(picture), finding.Ref);
        Assert.AreEqual(version, report.Version);
        Assert.AreEqual(version, deck.Version);

        ApplyResult applied = deck.Apply([.. finding.SuggestedOps]);
        Assert.AreEqual(ApplyStatus.Applied, applied.Status);
        Assert.AreEqual(AccessibilityStatus.Pass, Of(new AccessibilityReporter().Create(deck), "1.1.1").Status);
    }

    [TestMethod]
    public void ACriterionWithNothingToApplyTo_IsNotApplicable()
    {
        using Presentation deck = NewDeck();

        AccessibilityReport report = new AccessibilityReporter().Create(deck);

        // Neither the automatic criteria nor the manual ones concern a deck without the content.
        foreach (string id in new[] { "1.1.1", "1.2.1", "1.2.2", "1.2.3", "1.2.5", "1.4.2", "1.4.5", "2.2.1", "2.2.2", "2.3.1", "2.4.4" })
        {
            Assert.AreEqual(AccessibilityStatus.NotApplicable, Of(report, id).Status, id);
            Assert.IsNull(Of(report, id).Reason, id);
        }
    }

    [TestMethod]
    public void AManualCriterion_NeedsReview()
    {
        using Presentation deck = NewDeck();

        AccessibilityReport report = new AccessibilityReporter().Create(deck);

        foreach (string id in new[] { "1.3.3", "2.4.3", "2.4.6", "3.1.1" })
        {
            Assert.AreEqual(AccessibilityStatus.NeedsReview, Of(report, id).Status, id);
            Assert.IsNotNull(Of(report, id).Reason, id);
        }
    }

    [TestMethod]
    public void ACriterionWhoseRulesRanWithoutAFinding_Passes()
    {
        using Presentation deck = NewDeck();

        AccessibilityReport report = new AccessibilityReporter().Create(deck);

        Assert.AreEqual(AccessibilityStatus.Pass, Of(report, "1.3.2").Status);
        Assert.AreEqual(AccessibilityStatus.Pass, Of(report, "3.1.2").Status);
        Assert.AreEqual(report.Criteria.Count, Enum.GetValues<AccessibilityStatus>().Sum(report.Count));
    }

    [TestMethod]
    public void WithoutTheLayoutRules_ContrastNeedsReview()
    {
        using Presentation deck = NewDeck();

        AccessibilityReport report = new AccessibilityReporter().Create(deck);

        AccessibilityCriterionResult contrast = Of(report, "1.4.3");
        Assert.IsFalse(report.IsLayoutAvailable);
        Assert.AreEqual(AccessibilityStatus.NeedsReview, contrast.Status);
        Assert.Contains("PSL3823", contrast.Reason!);
    }

    [TestMethod]
    public void WithTheLayoutRules_ContrastIsTested()
    {
        using Presentation deck = NewDeck();
        string[] missing = [.. CriterionCatalog.All.Single(static criterion => criterion.Id == "1.4.3").Rules.Where(static rule => !LintRuleRegistry.Core.TryGetRule(rule, out _))];
        LintRuleRegistry quiet = new LintRuleRegistryBuilder().AddCore().Add(new LayoutModule(true, [.. missing.Select(static rule => new FakeRule(rule, false))])).Build();
        LintRuleRegistry loud = new LintRuleRegistryBuilder().AddCore().Add(new LayoutModule(true, [.. missing.Select(static rule => new FakeRule(rule, true))])).Build();
        LintRuleRegistry without = new LintRuleRegistryBuilder().AddCore().Add(new LayoutModule(false, [.. missing.Select(static rule => new FakeRule(rule, true))])).Build();

        Assert.AreEqual(AccessibilityStatus.Pass, Of(new AccessibilityReporter(quiet).Create(deck), "1.4.3").Status);
        Assert.AreEqual(AccessibilityStatus.Fail, Of(new AccessibilityReporter(loud).Create(deck), "1.4.3").Status);
        Assert.AreEqual(AccessibilityStatus.NeedsReview, Of(new AccessibilityReporter(without).Create(deck), "1.4.3").Status);
    }

    [TestMethod]
    public void Media_MakesItsCriteriaApply()
    {
        using Presentation deck = MediaOps.Deck();

        AccessibilityReport report = new AccessibilityReporter().Create(deck);

        Assert.AreEqual(AccessibilityStatus.Fail, Of(report, "1.2.2").Status);
        foreach (string id in new[] { "1.2.1", "1.2.3", "1.2.5", "1.4.2", "2.1.1" })
        {
            Assert.AreEqual(AccessibilityStatus.NeedsReview, Of(report, id).Status, id);
        }
    }

    [TestMethod]
    public void AnEmptyDeck_HasNothingToTest()
    {
        using var deck = Presentation.Create();

        AccessibilityReport report = new AccessibilityReporter().Create(deck);

        Assert.AreEqual(0, report.Count(AccessibilityStatus.Pass));
        Assert.AreEqual(0, report.Count(AccessibilityStatus.NeedsReview));
    }

    [TestMethod]
    [Requirement("FR-ENH-906")]
    public void Json_MatchesTheSchemaAndNamesTheCriteriaByStandard()
    {
        using Presentation deck = NewDeck();
        deck.Slides[0].Shapes.Shapes.AddPicture(deck.Images.Add(ObjectDecks.Png).Reference).AltTextTitle = "A red dot";
        AccessibilityReport report = new AccessibilityReporter().Create(deck);

        foreach (AccessibilityStandard standard in Enum.GetValues<AccessibilityStandard>())
        {
            string json = report.ToJson(OperationRegistry.Core, standard);
            Assert.AreEqual(json, report.ToJson(OperationRegistry.Core, standard));
            Assert.IsTrue(AgentSchemas.TryGetText("accessibility-report", out string? schema), "Run PowerSharp.SchemaGen.");
            Assert.IsTrue(JsonSchemaValidator.Create(JsonElement.Parse(schema)).Validate(JsonElement.Parse(json)).IsValid);
        }

        var wcag = JsonElement.Parse(report.ToJson(OperationRegistry.Core));
        var en = JsonElement.Parse(report.ToJson(OperationRegistry.Core, AccessibilityStandard.En301549));
        Assert.AreEqual("wcag22|2.2", wcag.GetProperty("standard").GetString() + "|" + wcag.GetProperty("edition").GetString());
        Assert.AreEqual("en301549|3.2.1", en.GetProperty("standard").GetString() + "|" + en.GetProperty("edition").GetString());
        JsonElement first = wcag.GetProperty("criteria")[0];
        Assert.AreEqual("1.1.1|10.1.1.1|fail", string.Join('|', first.GetProperty("id").GetString(), first.GetProperty("equivalent").GetString(), first.GetProperty("status").GetString()));
        Assert.AreEqual("setAltText", first.GetProperty("findings")[0].GetProperty("suggestedOps")[0].GetProperty("op").GetString());
        Assert.AreEqual("10.1.1.1", en.GetProperty("criteria")[0].GetProperty("id").GetString());
        Assert.AreEqual(report.Count(AccessibilityStatus.Fail), wcag.GetProperty("summary").GetProperty("fail").GetInt32());
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => report.ToJson(OperationRegistry.Core, (AccessibilityStandard)9));
    }

    [TestMethod]
    [Requirement("FR-ENH-903")]
    [Requirement("FR-ENH-900")]
    public void TheTool_WritesTheReportInBothFormats()
    {
        using Presentation deck = NewDeck();
        deck.Slides[0].Shapes.Shapes.AddPicture(deck.Images.Add(ObjectDecks.Png).Reference).AltText = null;

        Assert.AreEqual(new AccessibilityReporter().Create(deck).ToJson(OperationRegistry.Core), CheckAccessibilityTool.Run(deck).Report);
        Assert.Contains("\"id\":\"10.1.1.1\"", CheckAccessibilityTool.Run(deck, "en301549", "json").Report!);
        JsonElement run = JsonElement.Parse(CheckAccessibilityTool.Run(deck, "wcag22", "sarif").Report!).GetProperty("runs")[0];
        Assert.IsTrue(run.GetProperty("results").EnumerateArray().Any(static result =>
            result.GetProperty("ruleId").GetString() == "PSL3810" && result.GetProperty("message").GetProperty("text").GetString()!.Contains("WCAG 1.1.1", StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-ENH-900")]
    [DataRow("wcag21", null, "/standard")]
    [DataRow("", null, "/standard")]
    [DataRow(null, "SARIF", "/format")]
    public void TheTool_RefusesAnUnknownStandardOrFormat(string? standard, string? format, string expected)
    {
        using Presentation deck = NewDeck();

        CheckAccessibilityResult result = CheckAccessibilityTool.Run(deck, standard, format);

        Assert.AreEqual("PSA3805", result.ErrorCode);
        Assert.AreEqual(expected, result.JsonPointer);
        Assert.IsNull(result.Report);
    }

    [TestMethod]
    public void Cancellation_StopsTheRun()
    {
        using Presentation deck = NewDeck();

        _ = Assert.Throws<OperationCanceledException>(() => new AccessibilityReporter().Create(deck, cancellationToken: new CancellationToken(true)));
    }

    // One slide with a text box, in one language.
    private static Presentation NewDeck()
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[6]);
        slide.Shapes.Shapes.Clear();
        ((Run)slide.Shapes.Shapes.AddTextBox(s_box, "Our goals").TextBody!.Paragraphs[0].Items[0]).Properties.Language = "en-US";
        return presentation;
    }

    private static AccessibilityCriterionResult Of(AccessibilityReport report, string id)
    {
        return report.Criteria.Single(criterion => criterion.Id == id);
    }

    private sealed class LayoutModule(bool providesLayout, IReadOnlyList<ILintRule> rules) : ILintRuleModule
    {
        public string Name => "Layout";

        public IReadOnlyList<ILintRule> Rules => rules;

        public bool ProvidesLayout => providesLayout;
    }

    private sealed class FakeRule(string id, bool reports) : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new(id, LintRuleTarget.Slide, requiresLayout: true);

        public void Check(LintContext context)
        {
            if (reports)
            {
                context.Report(ElementRef.Of(context.Slide));
            }
        }
    }
}
