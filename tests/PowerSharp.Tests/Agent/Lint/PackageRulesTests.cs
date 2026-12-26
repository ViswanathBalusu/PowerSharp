// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations;
using PowerSharp.Tests.Agent.Views;
using PowerSharp.Tests.Formats.Pptx;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using PowerSharp.Tests.SecurityScanning;

namespace PowerSharp.Tests.Agent.Lint;

/// <summary>The rules PSL2101 to PSL2105 about what a save in a format keeps and what the load found (T21.15.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-303")]
public sealed class PackageRulesTests
{
    private static Presentation Macros()
    {
        Presentation deck = ScanDecks.Create();
        deck.EnsureVbaProject().Modules.AddStandardModule("Helpers").SourceCode = "Sub Work()\r\nEnd Sub";
        return deck;
    }

    private static Presentation Vml(OoxmlConformance conformance)
    {
        Presentation deck = ObjectDecks.Load(StrictConstraintsTests.DeckWithVml());
        deck.SourceConformance = conformance;
        return deck;
    }

    private static LintOptions To(params DocumentFormat[] formats)
    {
        return new LintOptions { TargetFormats = formats };
    }

    [TestMethod]
    public void Psl2101_MacrosAndATargetWithoutThem_SuggestTheSaveRequest()
    {
        LintTestKit.For().Verify(new LintFixture { RuleId = "PSL2101", Positive = Macros, Negative = ScanDecks.Create, Options = To(DocumentFormat.Pptx) });

        using Presentation deck = Macros();
        Assert.Contains("""{"format":"pptm"}""", PackageRuleTests.Run(deck, "PSL2101", To(DocumentFormat.Pptx)).Single().Message);
        Assert.Contains("""{"format":"ppsm"}""", PackageRuleTests.Run(deck, "PSL2101", To(DocumentFormat.Ppsx, DocumentFormat.Pptm)).Single().Message);
        Assert.IsEmpty(PackageRuleTests.Run(deck, "PSL2101", To(DocumentFormat.Pptm, DocumentFormat.Ppt)));
        Assert.IsEmpty(PackageRuleTests.Run(deck, "PSL2101"));
        using Presentation loaded = ViewJson.Reload(deck, DocumentFormat.Pptm);
        Assert.IsEmpty(PackageRuleTests.Run(loaded, "PSL2101"));
        Assert.IsNotEmpty(PackageRuleTests.Run(loaded, "PSL2101", To(DocumentFormat.Potx)));
        Assert.IsTrue(loaded.IsVbaProjectUntouched);
    }

    [TestMethod]
    public void Psl2102_PreservedContentAndAnotherFormat_CountsByKind()
    {
        LintTestKit.For().Verify(new LintFixture { RuleId = "PSL2102", Positive = static () => RemovePreservedContentTests.Load(), Negative = ScanDecks.Create, Options = To(DocumentFormat.Odp) });

        using Presentation deck = RemovePreservedContentTests.Load();
        PreservedContentInventory content = deck.PreservedContent;
        Assert.Contains((content.Items.Count + content.Parts.Count) + " items", PackageRuleTests.Run(deck, "PSL2102", To(DocumentFormat.Ppt)).Single().Message);
        Assert.IsEmpty(PackageRuleTests.Run(deck, "PSL2102", To(DocumentFormat.Pptm)));
        Assert.IsEmpty(PackageRuleTests.Run(deck, "PSL2102"));
    }

    [TestMethod]
    public void Psl2103_ARepair_IsReportedWithItsCodeAndPart()
    {
        LintTestKit.For().Verify(new LintFixture
        {
            RuleId = "PSL2103",
            Positive = static () => ObjectDecks.Load(RepairFixturePackages.Build("ps2104-relationship-target-missing")),
            Negative = static () => RemovePreservedContentTests.Load(),
        });

        using Presentation deck = ObjectDecks.Load(RepairFixturePackages.Build("ps2104-relationship-target-missing"));
        LintFinding[] findings = PackageRuleTests.Run(deck, "PSL2103");
        Assert.HasCount(deck.LoadReport.Repairs.Count, findings);
        Assert.Contains("PS2104", findings[0].Message);
        Assert.Contains(deck.LoadReport.Repairs[0].PartName, findings[0].Message);
    }

    [TestMethod]
    public void Psl2104_AStrictDeckWithTransitionalContent_SuggestsTheSaveRequest()
    {
        LintTestKit.For().Verify(new LintFixture { RuleId = "PSL2104", Positive = static () => Vml(OoxmlConformance.Strict), Negative = static () => Vml(OoxmlConformance.Transitional) });

        using Presentation deck = Vml(OoxmlConformance.Strict);
        long version = deck.Version;
        Assert.Contains("\"conformance\":\"transitional\"", PackageRuleTests.Run(deck, "PSL2104", To(DocumentFormat.Pptx)).Single().Message);
        Assert.IsEmpty(PackageRuleTests.Run(deck, "PSL2104", To(DocumentFormat.Odp)));
        Assert.AreEqual(version, deck.Version);
    }

    [TestMethod]
    public void Psl2105_Links_AreCountedAndNamedOnce()
    {
        LintTestKit.For().Verify(new LintFixture { RuleId = "PSL2105", Positive = static () => ScanDecks.WithLink("Click", "https://example.com/a?token=1"), Negative = ScanDecks.Create });

        using Presentation deck = ScanDecks.WithLink("Click", "https://example.com/a?token=1");
        string message = PackageRuleTests.Run(deck, "PSL2105").Single().Message;
        Assert.Contains("https://example.com/a", message);
        Assert.DoesNotContain("token", message);
    }
}
