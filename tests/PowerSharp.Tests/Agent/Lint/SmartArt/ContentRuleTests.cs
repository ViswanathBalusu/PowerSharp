// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.SmartArt;
using PowerSharp.Tests.SmartArt;
using static PowerSharp.Tests.Agent.Operations.SmartArt.SmartArtOps;

namespace PowerSharp.Tests.Agent.Lint.SmartArt;

/// <summary>PSL1806 to PSL1809 (T18.26.02) and the generic alternative text rule.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-330")]
[Requirement("FR-SMA-331")]
[Requirement("FR-SMA-333")]
public sealed class ContentRuleTests
{
    [TestMethod]
    public void AssistantsWithoutAPlace_AreReported_AndNormalNodesClearIt()
    {
        using Presentation presentation = Deck();
        Assert.IsEmpty(Findings(presentation, "PSL1806"));
        Node(presentation, "Scope").SetAssistant(true);

        Apply(presentation, Findings(presentation, "PSL1806").Single());

        Assert.IsEmpty(Findings(presentation, "PSL1806"));
    }

    [TestMethod]
    public void LongText_IsReportedOverTheThreshold()
    {
        using Presentation presentation = Deck();
        Node(presentation, "Plan").SetText(string.Join(' ', Enumerable.Repeat("word", 15)));
        Assert.IsEmpty(Findings(presentation, "PSL1807"));
        Frame(presentation).Diagram.Nodes[0].SetText(string.Join(' ', Enumerable.Repeat("word", 16)));

        Assert.HasCount(1, Findings(presentation, "PSL1807"));
        LintOptions options = LintOptions.Default.WithRule("PSL1807", new LintRuleSettings { Thresholds = new System.Collections.Generic.Dictionary<string, double> { ["maxWords"] = 20 } });
        Assert.IsEmpty(new DeckLinter().Lint(presentation, options).Findings.Where(static finding => finding.RuleId == "PSL1807"));
    }

    [TestMethod]
    public void AnAbsentDrawing_IsReported_AndRefreshingClearsIt()
    {
        using Presentation presentation = Deck();

        LintFinding finding = Findings(presentation, "PSL1808").Single();

        ApplyResult result = presentation.Apply([.. finding.SuggestedOps], FakeLayoutService.Options);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        Assert.IsEmpty(Findings(presentation, "PSL1808"));
    }

    [TestMethod]
    public void OverridesOnMostNodes_AreReported_AndResettingClearsIt()
    {
        using Presentation presentation = Deck();
        SmartArtDiagram diagram = Frame(presentation).Diagram;
        SmartArtNode[] more = [diagram.AddNode("one"), diagram.AddNode("two")];
        SolidFill fill = new(ColorSpec.FromScheme(SchemeColor.Accent2));
        diagram.Nodes[1].Format.Primary.Fill = fill;
        Assert.IsEmpty(Findings(presentation, "PSL1809"));
        foreach (SmartArtNode node in more)
        {
            node.Format.Primary.Fill = fill;
        }

        Apply(presentation, Findings(presentation, "PSL1809").Single());

        Assert.IsEmpty(Findings(presentation, "PSL1809"));
    }

    [TestMethod]
    public void ADiagramWithoutAlternativeText_IsReportedByTheGenericRule()
    {
        using Presentation presentation = Deck();

        Assert.AreEqual(FrameRef(presentation), Findings(presentation, "PSL3810").Single().Ref.ToString());
    }

    private static LintFinding[] Findings(Presentation presentation, string rule)
    {
        return [.. new DeckLinter().Lint(presentation).Findings.Where(finding => finding.RuleId == rule)];
    }

    private static void Apply(Presentation presentation, LintFinding finding)
    {
        ApplyResult result = presentation.Apply([.. finding.SuggestedOps], ApplyOptions.Default);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
    }
}
