// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.AgentInterface.Operations.Slides;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Lint;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-052")]
public sealed class TypographyRulesTests
{
    [TestMethod]
    public void TextOfTwelvePoints_AndAlignedEdges_AreNoFinding()
    {
        using var deck = new LayoutLintDeck();
        _ = deck.Box("aaaa", y: 100, size: 12);
        _ = deck.Box("bbbb", y: 200, size: 12);

        Assert.IsEmpty(deck.Findings("PSL3824"));
        Assert.IsEmpty(deck.Findings("PSL3825"));
    }

    [TestMethod]
    public void SmallText_IsSetToTheMinimum()
    {
        using var deck = new LayoutLintDeck();
        _ = deck.Box("aaaa", size: 8);

        LintFinding finding = deck.FixAndRecheck("PSL3824");

        Assert.AreEqual(12, ((FormatTextOperation)finding.SuggestedOps.Single()).Format.Size);
    }

    [TestMethod]
    public void AnEdgeOnePointOff_IsAligned()
    {
        using var deck = new LayoutLintDeck();
        _ = deck.Box("aaaa", x: 100, y: 100);
        AutoShape second = deck.Box("bbbb", x: 101, y: 200, width: 150);

        LintFinding finding = deck.FixAndRecheck("PSL3825");

        Assert.AreEqual(ElementRef.Of(second), finding.Ref);
        Assert.AreEqual(Length.FromPoints(100), second.Transform!.Offset!.Value.X);
    }

    [TestMethod]
    public void SmallTextOfATableCell_IsSetToTheMinimum_AndThatOfADiagramIsLeftToPSL1804()
    {
        using var deck = new LayoutLintDeck();
        var table = new PowerSharp.Tables.Table([Length.FromPoints(200)], [Length.FromPoints(30)]);
        deck.Slide.Shapes.Shapes.Add(table);
        table.Transform = new DeclaredTransform(
            new PowerSharp.Primitives.Geometry.Point2D(Length.FromPoints(100), Length.FromPoints(400)), new PowerSharp.Primitives.Geometry.Size2D(Length.FromPoints(200), Length.FromPoints(30)), null, null, null);
        table.SetText(0, 0, "a");
        table[0, 0].TextBody!.Paragraphs[0].Runs.Single().Properties.Size = Length.FromPoints(8);

        _ = deck.FixAndRecheck("PSL3824");

        _ = deck.Slide.Shapes.Shapes.AddSmartArt(
            new PowerSharp.Primitives.Geometry.Rect2D(Length.FromPoints(50), Length.FromPoints(50), Length.FromPoints(120), Length.FromPoints(60)),
            PowerSharp.SmartArt.SmartArtLayout.BasicBlockList,
            new PowerSharp.SmartArt.SmartArtCreateOptions { Nodes = [new PowerSharp.SmartArt.SmartArtNodeSpec("aaaaaaaaaaaa"), new PowerSharp.SmartArt.SmartArtNodeSpec("bbbbbbbbbbbb")] });
        // FR-SMA-333: the small text of a diagram is one finding, that of PSL1804.
        Assert.IsEmpty(deck.Findings("PSL3824"));
        Assert.IsNotEmpty(deck.Findings("PSL1804"));
    }
}
