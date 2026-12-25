// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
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

/// <summary>
/// Applying the suggested operations of each core SmartArt rule clears or reduces its findings (T18.26.04, FR-SMA-331). PSL1804 and PSL1805
/// are of the rendering package and are tested there.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-331")]
public sealed class SuggestedFixTests
{
    [TestMethod]
    [DataRow("PSL1803")]
    [DataRow("PSL1806")]
    [DataRow("PSL1808")]
    [DataRow("PSL1809")]
    [DataRow("PSL1810")]
    public void TheSuggestionsOfARule_ReduceItsFindings(string rule)
    {
        using Presentation presentation = Deck();
        Break(presentation, rule);

        AssertReduces(presentation, rule);
    }

    // The split into two slides of section 12.4 needs duplicateSlide, which there is no operation for, and no layout with a definition
    // holds more nodes than another of its category yet.
    [TestMethod]
    public void PSL1801_SuggestsNoLayoutWhenNoneOfTheCategoryHoldsMore()
    {
        using Presentation presentation = Deck(SmartArtLayout.BasicProcess);
        SmartArtDiagram diagram = Frame(presentation).Diagram;
        while (diagram.Nodes.Count <= 8)
        {
            _ = diagram.AddNode("more");
        }

        Assert.IsEmpty(Findings(presentation, "PSL1801").Single().SuggestedOps);
    }

    [TestMethod]
    public void PSL1802_SuggestsAWayToShowTheHiddenNodes()
    {
        using var deck = new LayoutKit.Deck("A B", LayoutKit.Node("root", LayoutKit.Each(LayoutKit.On("ch", "node", count: "2"), LayoutKit.Shown("item", LayoutKit.On("self", "node")))));
        _ = deck.Diagram.AddNode("C");

        AssertReduces(deck.Presentation, "PSL1802");
    }

    // Spec 18 section 12.4 lists no operation: what to shorten is a decision about the content.
    [TestMethod]
    public void PSL1807_SuggestsNothing()
    {
        using Presentation presentation = Deck();
        Node(presentation, "Plan").SetText(string.Join(' ', Enumerable.Repeat("word", 20)));

        Assert.IsEmpty(Findings(presentation, "PSL1807").Single().SuggestedOps);
    }

    private static void Break(Presentation presentation, string rule)
    {
        switch (rule)
        {
            case "PSL1803":
                _ = Frame(presentation).Diagram.AddNode();
                break;
            case "PSL1806":
                Node(presentation, "Scope").SetAssistant(true);
                break;
            case "PSL1809":
                SolidFill fill = new(ColorSpec.FromScheme(SchemeColor.Accent2));
                foreach (SmartArtNode node in Frame(presentation).Diagram.GetAllNodes())
                {
                    node.Format.Primary.Fill = fill;
                }

                break;
            case "PSL1810":
                Node(presentation, "Plan").SetBranchStyle(OrgChartBranchStyle.BothHanging);
                break;
            default:
                // A new diagram has no drawing (PSL1808).
                break;
        }
    }

    private static void AssertReduces(Presentation presentation, string rule)
    {
        LintFinding[] before = Findings(presentation, rule);
        Assert.IsNotEmpty(before, rule);
        Assert.IsNotEmpty(before[0].SuggestedOps, rule);

        ApplyResult result = presentation.Apply([.. before[0].SuggestedOps], FakeLayoutService.Options);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        Assert.IsLessThan(before.Length, Findings(presentation, rule).Length, rule);
    }

    private static LintFinding[] Findings(Presentation presentation, string rule)
    {
        return [.. new DeckLinter().Lint(presentation).Findings.Where(finding => finding.RuleId == rule)];
    }
}
