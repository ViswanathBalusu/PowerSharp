// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.SmartArt.Accessibility;

/// <summary>The accessible summary (T18.32.01, spec 18 section 6.15).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-270")]
[Requirement("FR-SMA-271")]
public sealed class SummaryTests
{
    [TestMethod]
    [DataRow(SmartArtLayout.BasicProcess, SmartArtCategory.Process, "Basic Process diagram with 3 steps: Plan, Build, Test.")]
    [DataRow(SmartArtLayout.BasicChevronProcess, SmartArtCategory.Process, "Basic Chevron Process diagram with 3 steps: Plan, Build, Test.")]
    [DataRow(SmartArtLayout.BasicBlockList, SmartArtCategory.List, "Basic Block List diagram with 3 items: Plan, Build, Test.")]
    [DataRow(SmartArtLayout.VerticalBulletList, SmartArtCategory.List, "Vertical Bullet List diagram with 3 items: Plan, Build, Test.")]
    [DataRow(SmartArtLayout.OrganizationChart, SmartArtCategory.Hierarchy, "Organization Chart diagram with 3 entries: Plan, Build, Test.")]
    public void Sentence_NamesTheLayoutTheCountAndTheTopTexts(SmartArtLayout layout, SmartArtCategory category, string expected)
    {
        using var presentation = Presentation.Create();

        SmartArtAccessibleSummary summary = Diagram(presentation, layout, [new("Plan"), new("Build"), new("Test")]).GetAccessibleSummary();

        Assert.AreEqual(expected, summary.AltTextCandidate);
        Assert.AreEqual((category, 3), (summary.Category, summary.VisibleNodeCount));
        Assert.AreEqual("- Plan\n- Build\n- Test", summary.ReadingOrderText);
    }

    [TestMethod]
    public void ReadingOrder_IsIndented_AndCountsEveryVisibleNode()
    {
        using var presentation = Presentation.Create();

        SmartArtAccessibleSummary summary = Diagram(presentation, SmartArtLayout.VerticalBulletList, [new("A", [new("B")]), new("C")]).GetAccessibleSummary();

        Assert.AreEqual("- A\n  - B\n- C", summary.ReadingOrderText);
        Assert.AreEqual("Vertical Bullet List diagram with 3 items: A, C.", summary.AltTextCandidate);
    }

    [TestMethod]
    public void LongTexts_AreCutAtAWord()
    {
        using var presentation = Presentation.Create();
        SmartArtDiagram diagram = Diagram(presentation, SmartArtLayout.BasicProcess, [new(string.Join(' ', Enumerable.Repeat("word", 30)))]);

        string cut = diagram.GetAccessibleSummary(new AccessibleSummaryOptions(MaxAltTextLength: 50)).AltTextCandidate;

        // "Basic Process diagram with 1 step: " has 35 characters; two words and their space fit before the ellipsis.
        Assert.AreEqual("Basic Process diagram with 1 step: word word word\u2026", cut);
        Assert.AreEqual(50, cut.Length);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => diagram.GetAccessibleSummary(new AccessibleSummaryOptions(MaxAltTextLength: 1)));
    }

    [TestMethod]
    public void CallerTemplates_AreUsed_AndItemsAreLeftOutWithoutTexts()
    {
        using var presentation = Presentation.Create();
        var options = new AccessibleSummaryOptions(Templates: new SummaryTemplates { Process = new SummaryTemplate("{count} Schritt: {items}", "{count} Schritte ({layout}): {items}") });
        SmartArtDiagram diagram = Diagram(presentation, SmartArtLayout.BasicProcess, [new("{count}"), new("Bauen")]);

        Assert.AreEqual("2 Schritte (Basic Process): {count}, Bauen", diagram.GetAccessibleSummary(options).AltTextCandidate);

        diagram.SetNodes([new SmartArtNodeSpec(string.Empty)]);
        Assert.AreEqual("Basic Process diagram with 1 step.", diagram.GetAccessibleSummary().AltTextCandidate);
    }

    private static SmartArtDiagram Diagram(Presentation presentation, SmartArtLayout layout, SmartArtNodeSpec[] nodes)
    {
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        return slide.Shapes.Shapes.AddSmartArt(TextToSmartArtTests.Bounds(), layout, new SmartArtCreateOptions { Nodes = nodes }).Diagram;
    }
}
