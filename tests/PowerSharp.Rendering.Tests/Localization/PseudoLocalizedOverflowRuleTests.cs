// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Rendering.Lint;
using PowerSharp.Rendering.Tests.Agent.Lint;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Localization;

/// <summary>PSL4010 (T40.20.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-142")]
[Requirement("FR-ENH-911")]
public sealed class PseudoLocalizedOverflowRuleTests
{
    private const string Words = "aaaa aaaa aaaa";

    [TestMethod]
    public void ATightBox_IsReportedWithItsOverflow_AndTheDeckStays()
    {
        using var deck = new LayoutLintDeck();
        AutoShape box = deck.Box(Words);
        long version = deck.Presentation.Version;

        LintFinding finding = deck.Findings("PSL4010").Single();

        Assert.AreEqual(ElementRef.Of(box), finding.Ref);
        Assert.IsGreaterThan(0, finding.Values.Single(static value => value.Name == "points").Number!.Value);
        Assert.IsGreaterThanOrEqualTo(1, finding.Values.Single(static value => value.Name == "lines").Number!.Value);
        Assert.AreEqual(version, deck.Presentation.Version);
        Assert.AreEqual(Words, AgentText.GetText(box.TextBody!));
        Assert.IsEmpty(deck.Findings("PSL3820"), "The text fits as it is.");
    }

    [TestMethod]
    public void ARoomyBox_IsNoFinding()
    {
        using var deck = new LayoutLintDeck();
        _ = deck.Box(Words, width: 500, height: 100);

        Assert.IsEmpty(deck.Findings("PSL4010"));
    }

    [TestMethod]
    public void NormalAutofit_IsSuggestedFirst()
    {
        using var deck = new LayoutLintDeck();
        _ = deck.Box(Words);

        LintFinding finding = deck.FixAndRecheck("PSL4010");

        Assert.AreEqual(AutofitModeJson.Normal, ((SetAutofitOperation)finding.SuggestedOps.Single()).Mode);
    }

    // The longer text is fitted again, as PowerPoint does when somebody types it.
    [TestMethod]
    public void ABoxWithAutofit_IsNoFinding()
    {
        using var deck = new LayoutLintDeck();
        AutoShape box = deck.Box(string.Join(' ', Enumerable.Repeat("aaaa", 9)), height: 50);
        box.TextBody!.Properties.Autofit = new Autofit.Normal(null, null);

        Assert.IsEmpty(deck.Findings("PSL4010"));
    }

    [TestMethod]
    public void TheRule_IsOffUntilItIsAskedFor()
    {
        using var deck = new LayoutLintDeck();
        _ = deck.Box(Words);

        LintReport report = new DeckLinter(new LintRuleRegistryBuilder().Add(new RenderingLintModule(deck.Measurement)).Build()).Lint(deck.Presentation);

        Assert.IsFalse(report.Findings.Any(static finding => finding.RuleId == "PSL4010"));
    }

    [TestMethod]
    public void TheFactor_IsAThreshold()
    {
        using var deck = new LayoutLintDeck();
        _ = deck.Box(Words, width: 300);
        var linter = new DeckLinter(new LintRuleRegistryBuilder().Add(new RenderingLintModule(deck.Measurement)).Build());

        Assert.IsFalse(Found(1.0));
        Assert.IsTrue(Found(3.0));

        bool Found(double factor)
        {
            var settings = new LintRuleSettings { Enabled = true, Thresholds = new System.Collections.Generic.Dictionary<string, double> { ["factor"] = factor } };
            return linter.Lint(deck.Presentation, LintOptions.Default.WithRule("PSL4010", settings)).Findings.Any(static finding => finding.RuleId == "PSL4010");
        }
    }
}
