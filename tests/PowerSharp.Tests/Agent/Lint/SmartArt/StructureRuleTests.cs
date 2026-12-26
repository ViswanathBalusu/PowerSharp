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

/// <summary>PSL1801 to PSL1803 and their suggestions (T18.26.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-330")]
[Requirement("FR-SMA-331")]
public sealed class StructureRuleTests
{
    [TestMethod]
    public void TooManyNodes_AreReported_AndTheSuggestionClearsIt()
    {
        using Presentation presentation = Deck(SmartArtLayout.BasicProcess);
        SmartArtLayoutInfo info = SmartArtLibrary.BuiltIn.Layouts.Single(static layout => layout.Layout == SmartArtLayout.BasicProcess);
        Assert.IsEmpty(Findings(presentation, "PSL1801"));
        SmartArtDiagram diagram = Frame(presentation).Diagram;
        while (diagram.Nodes.Count <= info.RecommendedMaxNodes)
        {
            _ = diagram.AddNode("more");
        }

        LintFinding finding = Findings(presentation, "PSL1801").Single();

        Assert.AreEqual(FrameRef(presentation), finding.Ref.ToString());
        bool roomier = SmartArtLibrary.BuiltIn.Layouts.Any(layout => layout.IsAvailable && layout.Category == info.Category && layout.RecommendedMaxNodes >= diagram.Nodes.Count);

        // Without a roomier layout the nodes go to a copy of the slide: duplicateSlide, and setSmartArtNodes on both.
        Assert.AreEqual(roomier ? 1 : 3, finding.SuggestedOps.Count);
        Apply(presentation, finding);
        Assert.IsEmpty(Findings(presentation, "PSL1801"));
    }

    [TestMethod]
    public void HiddenNodes_AreReported_AndTheSuggestionShowsThem()
    {
        using var deck = new LayoutKit.Deck("A B", LayoutKit.Node("root", LayoutKit.Each(LayoutKit.On("ch", "node", count: "2"), LayoutKit.Shown("item", LayoutKit.On("self", "node")))));
        Assert.IsEmpty(Findings(deck.Presentation, "PSL1802"));
        _ = deck.Diagram.AddNode("C");

        Apply(deck.Presentation, Findings(deck.Presentation, "PSL1802").Single());

        Assert.IsEmpty(Findings(deck.Presentation, "PSL1802"));
    }

    [TestMethod]
    public void EmptyNodes_AreReported_AndDeletingClearsIt()
    {
        using Presentation presentation = Deck();
        Assert.IsEmpty(Findings(presentation, "PSL1803"));
        _ = Frame(presentation).Diagram.AddNode();

        Apply(presentation, Findings(presentation, "PSL1803").Single());

        Assert.IsEmpty(Findings(presentation, "PSL1803"));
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
