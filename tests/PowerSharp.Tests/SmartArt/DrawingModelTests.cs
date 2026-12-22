// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.SmartArt;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-005")]
[Requirement("FR-SMA-029")]
public sealed class DrawingModelTests
{
    [TestMethod]
    [DataRow("fill")]
    [DataRow("effects")]
    [DataRow("line")]
    [DataRow("lineEffects")]
    public void Background_Edit_MarksTheDrawingStale(string member)
    {
        SmartArtDiagram diagram = CreateDiagram();
        SmartArtBackground background = diagram.Background;
        Set(background, member, false);
        Assert.AreEqual(SmartArtDrawingState.Fresh, diagram.DrawingState, "Assigning the value it has is no edit.");

        Set(background, member, true);

        Assert.AreEqual(SmartArtDrawingState.Stale, diagram.DrawingState);
        Assert.AreEqual(member == "fill", background.Fill is not null);
        Assert.AreEqual(member == "effects", background.Effects is not null);
        Assert.AreEqual(member == "line", background.Line is not null);
        Assert.AreEqual(member == "lineEffects", background.LineEffects is not null);
    }

    [TestMethod]
    public void Background_Rollback_RestoresTheState()
    {
        using var presentation = Presentation.Create();
        var frame = new SmartArtFrame { Name = "Diagram" };
        Fill(frame.Diagram);
        presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.Add(frame);

        using (var transaction = DeckTransaction.Begin(presentation))
        {
            frame.Diagram.Background.Fill = PowerSharp.Formatting.Fill.None;
            Assert.AreEqual(SmartArtDrawingState.Stale, frame.Diagram.DrawingState);
            transaction.Rollback();
        }

        Assert.IsNull(frame.Diagram.Background.Fill);
        Assert.AreEqual(SmartArtDrawingState.Fresh, frame.Diagram.DrawingState);
    }

    [TestMethod]
    public void DrawingShapes_AreThoseThatPresOfReaches_InZOrder_AlsoWhenStale()
    {
        SmartArtDiagram diagram = CreateDiagram();
        SmartArtPoint node = diagram.Data.FindPoint("1")!;

        Assert.AreEqual("lower upper", Names(diagram, node), "The shapes are in z-order, not in the order of the connections.");
        diagram.MarkStale(SmartArtStaleReason.Text);
        Assert.AreEqual("lower upper", Names(diagram, node));
        Assert.AreEqual(string.Empty, Names(diagram, diagram.Data.FindPoint("2")!), "Its presentation point has no shape.");
        Assert.HasCount(3, diagram.Drawing!.Shapes, "The decoration belongs to no node.");
    }

    [TestMethod]
    public void WithoutADrawing_ThereAreNoShapes()
    {
        SmartArtDiagram diagram = new SmartArtFrame().Diagram;
        diagram.Data.PointList.Items.AttachLast(new SmartArtPoint("1"));

        Assert.IsNull(diagram.Drawing);
        Assert.IsEmpty(diagram.GetDrawingShapes(diagram.Data.Points[0]));
    }

    [TestMethod]
    public void DrawingTypes_HaveNoPublicSetters()
    {
        Assert.IsEmpty(typeof(SmartArtDrawing).GetProperties().Where(static p => p.SetMethod is { IsPublic: true }));
        Assert.IsEmpty(typeof(SmartArtDrawingShape).GetProperties().Where(static p => p.SetMethod is { IsPublic: true }));
        Assert.IsEmpty(typeof(SmartArtShapeProperties).GetProperties().Where(static p => p.SetMethod is { IsPublic: true }));
    }

    [TestMethod]
    public void Copy_KeepsTheBackgroundAndTheDrawing_AndSharesNoNode()
    {
        var frame = new SmartArtFrame();
        SmartArtDiagram diagram = frame.Diagram;
        Fill(diagram);
        diagram.Data.Background.IsWholeDeclared = true;
        diagram.Background.Line = new LineProperties { Width = Length.FromPoints(2) };
        var payload = PreservedPayload.CreateRecord(PreservedAnchor.BeforeChild(0), "x", "x"u8);
        diagram.Drawing!.GroupPropertiesNode.Preserved.Add(payload);
        diagram.Drawing.Shapes[0].Preserved.Add(payload);

        SmartArtDiagram copy = frame.Copy().Diagram;

        Assert.AreEqual(Length.FromPoints(2), copy.Background.Line?.Width);
        Assert.IsTrue(copy.Data.Background.IsWholeDeclared);
        Assert.IsFalse(copy.Data.Background.IsAreaDeclared);
        Assert.AreSame(payload, copy.Drawing!.GroupProperties![0]);
        SmartArtDrawingShape original = diagram.Drawing.Shapes[0];
        SmartArtDrawingShape shape = copy.Drawing.Shapes[0];
        Assert.AreNotSame(original, shape);
        Assert.AreSame(payload, shape.Preserved[0]);
        Assert.AreEqual((original.ModelId, original.Name, original.Transform, original.TextTransform), (shape.ModelId, shape.Name, shape.Transform, shape.TextTransform));
        Assert.AreEqual("Alpha", shape.Text!.GetPlainText());
        Assert.AreNotSame(original.Text, shape.Text);
        Assert.IsNotNull(shape.Style);
        Assert.AreEqual("lower upper", Names(copy, copy.Data.FindPoint("1")!));
        copy.Background.Line = null;
        Assert.IsNotNull(diagram.Background.Line);
    }

    private static void Set(SmartArtBackground background, string member, bool declared)
    {
        switch (member)
        {
            case "fill":
                background.Fill = declared ? PowerSharp.Formatting.Fill.None : null;
                break;
            case "effects":
                background.Effects = declared ? EffectList.Empty : null;
                break;
            case "line":
                background.Line = declared ? new LineProperties() : null;
                break;
            default:
                background.LineEffects = declared ? EffectList.Empty : null;
                break;
        }
    }

    private static string Names(SmartArtDiagram diagram, SmartArtPoint point)
    {
        return string.Join(' ', diagram.GetDrawingShapes(point).Select(static s => s.Name));
    }

    private static SmartArtDiagram CreateDiagram()
    {
        SmartArtDiagram diagram = new SmartArtFrame().Diagram;
        Fill(diagram);
        return diagram;
    }

    // Node 1 is shown by the points 12 and 11, node 2 by 13, which has no shape; 14 is a decoration.
    private static void Fill(SmartArtDiagram diagram)
    {
        SmartArtDataModel data = diagram.Data;
        foreach (string id in (string[])["1", "2"])
        {
            data.PointList.Items.AttachLast(new SmartArtPoint(id));
        }

        foreach (string id in (string[])["11", "12", "13", "14"])
        {
            data.PointList.Items.AttachLast(new SmartArtPoint(id, PointType.Presentation));
        }

        Connect("101", ConnectionType.PresentationOf, "1", "12");
        Connect("102", ConnectionType.PresentationOf, "1", "11");
        Connect("103", ConnectionType.PresentationOf, "2", "13");
        Connect("104", ConnectionType.ParentOf, "1", "14");
        var transform = new DeclaredTransform(null, null, Angle.Quarter, null, null);
        var text = new TextBody();
        text.SetText("Alpha");
        diagram.Load(new SmartArtDrawing(
        [
            new SmartArtDrawingShape("11", "lower", new SmartArtShapeProperties { Transform = transform }, new ShapeStyleReference(), text, transform),
            new SmartArtDrawingShape("14", "decoration"),
            new SmartArtDrawingShape("12", "upper"),
        ]));

        void Connect(string id, ConnectionType type, string source, string destination)
        {
            data.ConnectionList.Items.AttachLast(new SmartArtConnection(id, type, source, destination));
        }
    }
}
