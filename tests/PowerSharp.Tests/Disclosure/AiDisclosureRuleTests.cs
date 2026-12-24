// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Disclosure;
using PowerSharp.Inspection;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.SecurityScanning;

namespace PowerSharp.Tests.Disclosure;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-165")]
[Requirement("FR-ENH-914")]
public sealed class AiDisclosureRuleTests
{
    private static readonly LintOptions s_visible = new() { AiDisclosure = AiDisclosurePolicy.VisibleText };

    [TestMethod]
    public void TheSuggestion_ClearsTheFinding()
    {
        LintTestKit.For().Verify(new LintFixture { RuleId = "PSL4020", Positive = ProvenanceDecks.Generated, Negative = Disclosed, Options = s_visible, SuggestsFix = true });
    }

    [TestMethod]
    public void WithoutAPolicy_TheRuleIsOff()
    {
        using Presentation deck = ProvenanceDecks.Generated();

        Assert.IsEmpty(Find(deck, new LintOptions()));
        LintFinding finding = Find(deck, s_visible).Single();
        Assert.AreEqual(ElementRef.Of(deck.Slides[0]), finding.Ref);
    }

    [TestMethod]
    public void ATextOfAPerson_IsADisclosure_AHiddenOneIsNot()
    {
        using Presentation deck = ProvenanceDecks.Generated();
        AutoShape text = deck.Slides[0].Shapes.Shapes.AddTextBox(ScanDecks.Box, "Note: contains ai-generated CONTENT.");

        Assert.IsEmpty(Find(deck, s_visible));
        text.IsHidden = true;
        Assert.HasCount(1, Find(deck, s_visible));
    }

    [TestMethod]
    public void AManifestPolicy_HasNoOperationToSuggest()
    {
        using Presentation deck = Disclosed();

        LintFinding finding = Find(deck, new LintOptions { AiDisclosure = AiDisclosurePolicy.Manifest }).Single();

        Assert.IsEmpty(finding.SuggestedOps);
        Assert.Contains("credentials", finding.Message);
        Assert.IsEmpty(Find(deck, new LintOptions { AiDisclosure = AiDisclosurePolicy.VisibleTextOrManifest }));
    }

    [TestMethod]
    public void TheInspector_ReportsTheSlides_OnlyWhenAsked()
    {
        using Presentation deck = ProvenanceDecks.Generated();
        var options = new InspectionOptions { Categories = [InspectionCategory.AiContentWithoutDisclosure] };

        InspectionFinding finding = deck.Inspect(options).Findings.Single();

        Assert.AreEqual(1, finding.Count);
        Assert.AreEqual(ElementRef.Of(deck.Slides[0]), finding.Refs.Single());
        Assert.DoesNotContain(InspectionCategory.AiContentWithoutDisclosure, deck.Inspect().InspectedCategories);
        Assert.IsEmpty(deck.Inspect(options with { AiDisclosure = AiDisclosurePolicy.None }).Findings);
        _ = DisclosureStamper.Stamp(deck);
        Assert.IsEmpty(deck.Inspect(options).Findings);
    }

    [TestMethod]
    public void UndefinedPolicies_AreRefused()
    {
        using Presentation deck = ScanDecks.Create();
        _ = Assert.Throws<ArgumentException>(() => new LintOptions { AiDisclosure = (AiDisclosurePolicy)9 }.Validate());
        _ = Assert.Throws<ArgumentException>(() => new LintOptions { AiDisclosureText = "" }.Validate());
        _ = Assert.Throws<ArgumentException>(() => deck.Inspect(new InspectionOptions { AiDisclosure = (AiDisclosurePolicy)9 }));
    }

    private static Presentation Disclosed()
    {
        Presentation deck = ProvenanceDecks.Generated();
        _ = DisclosureStamper.Stamp(deck);
        return deck;
    }

    private static LintFinding[] Find(Presentation deck, LintOptions options)
    {
        return [.. LintTestKit.For().Linter.Lint(deck, options).Findings.Where(static finding => finding.RuleId == "PSL4020")];
    }
}
