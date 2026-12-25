// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.SmartArt;

namespace PowerSharp.Tests.SmartArt;

/// <summary>The branch styles of organization charts and where a file keeps them (T18.20.04, T18.20.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-230")]
[Requirement("FR-SMA-231")]
[Requirement("FR-SMA-232")]
[Requirement("FR-SMA-233")]
public sealed class BranchStyleTests
{
    [TestMethod]
    [DataRow(OrgChartBranchStyle.Standard, "std")]
    [DataRow(OrgChartBranchStyle.BothHanging, "hang")]
    [DataRow(OrgChartBranchStyle.LeftHanging, "l")]
    [DataRow(OrgChartBranchStyle.RightHanging, "r")]
    [DataRow(OrgChartBranchStyle.Initial, "init")]
    public void Style_IsWrittenAndReadBack(OrgChartBranchStyle style, string token)
    {
        using Presentation presentation = Deck(SmartArtLayout.OrganizationChart, out SmartArtDiagram diagram);
        diagram.Nodes[0].SetBranchStyle(style == OrgChartBranchStyle.Initial ? OrgChartBranchStyle.Standard : OrgChartBranchStyle.Initial);
        diagram.Nodes[0].SetBranchStyle(style);

        using Presentation again = SmartArtDeck.Reload(presentation);
        SmartArtNode node = Read(again).Nodes[0];

        Assert.AreEqual(style, node.BranchStyle);
        Assert.AreEqual(token, VariableOf(node)!.Value);
        Assert.AreEqual(OrgChartBranchStyle.Initial, node.Children[0].BranchStyle, "The nodes below keep their own.");
    }

    [TestMethod]
    public void Change_IsOneStep_AndMakesTheDrawingStale()
    {
        using Presentation presentation = Deck(SmartArtLayout.OrganizationChart, out SmartArtDiagram diagram);
        long version = presentation.Version;

        diagram.Nodes[0].SetBranchStyle(OrgChartBranchStyle.LeftHanging);
        diagram.Nodes[0].SetBranchStyle(OrgChartBranchStyle.LeftHanging);

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.IsTrue(diagram.IsPresentationStale);
        Assert.AreNotEqual(SmartArtDrawingState.Fresh, diagram.DrawingState);
    }

    [TestMethod]
    public void Null_RemovesTheDeclaration_AndTheNodeInherits()
    {
        using Presentation presentation = Deck(SmartArtLayout.OrganizationChart, out SmartArtDiagram diagram);
        SmartArtNode top = diagram.Nodes[0];
        SmartArtNode child = top.Children[0];
        top.SetBranchStyle(OrgChartBranchStyle.RightHanging);
        child.SetBranchStyle(null);

        Assert.IsNull(child.BranchStyle);
        Assert.IsNull(VariableOf(child));
        Assert.AreEqual(OrgChartBranchStyle.RightHanging, child.GetEffectiveBranchStyle());

        // Nothing below the layout declares one now; that of the layout is left.
        top.SetBranchStyle(null);
        Assert.AreEqual(OrgChartBranchStyle.Initial, child.GetEffectiveBranchStyle());
    }

    [TestMethod]
    public void UnknownToken_IsKept()
    {
        using Presentation presentation = Deck(SmartArtLayout.OrganizationChart, out SmartArtDiagram diagram);
        diagram.Nodes[0].SetBranchStyle(OrgChartBranchStyle.LeftHanging);
        VariableOf(diagram.Nodes[0])!.Value = "spiral";

        using Presentation again = SmartArtDeck.Reload(presentation);

        Assert.AreEqual(OrgChartBranchStyle.Unknown, Read(again).Nodes[0].BranchStyle);
        Assert.AreEqual("spiral", VariableOf(Read(again).Nodes[0])!.Value);
    }

    [TestMethod]
    public void LayoutWithoutHierarchy_KeepsTheStyle()
    {
        using Presentation presentation = Deck(SmartArtLayout.BasicBlockList, out SmartArtDiagram diagram);
        Assert.AreEqual((null, OrgChartBranchStyle.Standard), (diagram.Nodes[0].BranchStyle, diagram.Nodes[0].GetEffectiveBranchStyle()));

        diagram.Nodes[0].SetBranchStyle(OrgChartBranchStyle.BothHanging);
        using Presentation again = SmartArtDeck.Reload(presentation);

        Assert.AreEqual(OrgChartBranchStyle.BothHanging, Read(again).Nodes[0].BranchStyle);
    }

    [TestMethod]
    [DataRow(OrgChartBranchStyle.Unknown)]
    [DataRow((OrgChartBranchStyle)99)]
    public void UndefinedStyle_IsRejected(OrgChartBranchStyle style)
    {
        using Presentation presentation = Deck(SmartArtLayout.OrganizationChart, out SmartArtDiagram diagram);

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => diagram.Nodes[0].SetBranchStyle(style));
    }

    private static PointLayoutVariable? VariableOf(SmartArtNode node)
    {
        return node.Diagram.FindBranchPoint(node.Point)!.PropertySet!.LayoutVariables?.Find("hierBranch");
    }

    private static SmartArtDiagram Read(Presentation presentation)
    {
        return presentation.Slides[0].Shapes.Shapes.OfType<SmartArtFrame>().Single().Diagram;
    }

    private static Presentation Deck(SmartArtLayout layout, out SmartArtDiagram diagram)
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        var bounds = new Rect2D(Point2D.Zero, new Size2D(new Length(6_096_000), new Length(4_064_000)));
        diagram = slide.Shapes.Shapes.AddSmartArt(bounds, layout, new SmartArtCreateOptions { Nodes = [new("a", [new("b"), new("c")])] }).Diagram;
        return presentation;
    }
}
