// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.AgentInterface.Operations.SmartArt;
using PowerSharp.Primitives;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.SmartArt;
using static PowerSharp.Tests.Agent.Operations.SmartArt.SmartArtOps;

namespace PowerSharp.Tests.Agent.Operations.SmartArt;

/// <summary>The SmartArt operations (T18.25.02 to T18.25.05, spec 18 section 12.3).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-311")]
[Requirement("FR-SMA-312")]
[Requirement("FR-SMA-313")]
[Requirement("FR-SMA-314")]
[Requirement("FR-SMA-320")]
public sealed class SmartArtOperationTests
{
    [TestMethod]
    public void AddSmartArt_MakesTheDiagram_AndListsTheNodesInPreOrder()
    {
        using Presentation presentation = Deck();

        ApplyResult result = Applied(presentation, Add(presentation) with
        {
            Layout = "BasicProcess",
            ColorStyle = "DarkFill",
            Nodes = [new() { Text = "Design", Children = [new() { Text = "Sketch" }] }, new() { Text = "Ship" }],
            Name = "Flow",
            AltText = "Two steps",
        });

        SmartArtFrame frame = Frame(presentation);
        Assert.AreEqual(("Flow", "Two steps"), (frame.Name, frame.AltText));
        Assert.AreEqual(SmartArtLayout.BasicProcess, frame.Diagram.Layout);
        Assert.AreEqual(SmartArtColorStyle.DarkFill, frame.Diagram.ColorStyle);
        Assert.AreEqual("Design,-Sketch,Ship", Tree(presentation));
        string[] expected = [FrameRef(presentation), NodeRef(presentation, "Design"), NodeRef(presentation, "Sketch"), NodeRef(presentation, "Ship")];
        CollectionAssert.AreEqual(expected, result.Operations[0].Created.Select(static reference => reference.ToString()).ToArray());
    }

    [TestMethod]
    public void AddSmartArt_RefusesWhatCannotBeMade()
    {
        using Presentation presentation = Deck();

        OpError layout = Error(presentation, Add(presentation) with { Layout = "Process" });
        Assert.AreEqual("PSA1803", layout.Code);
        Assert.Contains("BasicProcess", layout.Found!);
        Assert.AreEqual("PSA1803", Error(presentation, Add(presentation) with { Layout = "auto" }).Code);
        Assert.AreEqual("PSA1804", Error(presentation, Add(presentation) with { ColorStyle = "Rainbow" }).Code);
        Assert.AreEqual("PSA1804", Error(presentation, Add(presentation) with { QuickStyle = "3" }).Code);
        OpError assistant = Error(presentation, Add(presentation) with { Nodes = [new() { Text = "a", IsAssistant = true }] });
        Assert.AreEqual(("PSA1805", "/ops/0/nodes/0/isAssistant"), (assistant.Code, assistant.JsonPointer));
        Assert.AreEqual("PSA1805", Error(presentation, Add(presentation) with { Nodes = [new() { Text = new string('x', 4_001) }] }).Code);
        Assert.AreEqual("PSA1805", Error(presentation, Add(presentation) with { Nodes = [.. Enumerable.Repeat(new SmartArtNodeSpecJson { Text = "a" }, 501)] }).Code);
        Assert.AreEqual("PSA3806", Error(presentation, Add(presentation) with { Nodes = [new() { Text = "\u0001" }] }).Code);
    }

    [TestMethod]
    public void SetSmartArtNodes_KeepsNodesByTheirIds()
    {
        using Presentation presentation = Deck();
        string build = NodeRef(presentation, "Build");
        long id = Node(presentation, "Build").Key.Value;
        string plan = NodeRef(presentation, "Plan");

        ApplyResult result = Applied(presentation, new SetSmartArtNodesOperation { Target = FrameRef(presentation), Nodes = [new() { Text = "Build", Id = id }, new() { Text = "Ship" }] });

        Assert.AreEqual("Build,Ship", Tree(presentation));
        Assert.AreEqual(build, NodeRef(presentation, "Build"));
        Assert.IsTrue(result.Operations[0].Deleted.Any(reference => reference.ToString() == plan));
        Assert.IsTrue(result.Operations[0].Created.Any(reference => reference.ToString() == NodeRef(presentation, "Ship")));
    }

    [TestMethod]
    public void SetSmartArtNodes_RefusesBadTrees()
    {
        using Presentation presentation = Deck();
        string frame = FrameRef(presentation);
        long id = Node(presentation, "Build").Key.Value;

        Assert.AreEqual("PSA1813", Error(presentation, new SetSmartArtNodesOperation { Target = frame, Nodes = [new() { Text = "a", Id = id }, new() { Text = "b", Id = id }] }).Code);
        Assert.AreEqual("PSA1802", Error(presentation, new SetSmartArtNodesOperation { Target = frame, Nodes = [new() { Text = "a", Id = 1 }] }).Code);
        Assert.AreEqual("PSA1801", Error(presentation, new SetSmartArtNodesOperation { Target = SlideRef(presentation), Nodes = [] }).Code);
    }

    [TestMethod]
    public void DiagramOperations_ChangeStyleLayoutAndDirection()
    {
        using Presentation presentation = Deck();
        string frame = FrameRef(presentation);

        _ = Applied(presentation, new SetSmartArtStyleOperation { Target = frame, ColorStyle = "DarkFill", QuickStyle = "WhiteOutline" });
        _ = Applied(presentation, new SetSmartArtLayoutOperation { Target = frame, Layout = "BasicProcess" });
        _ = Applied(presentation, new SetSmartArtReversedOperation { Target = frame, Reversed = true });

        SmartArtDiagram diagram = Frame(presentation).Diagram;
        Assert.AreEqual((SmartArtColorStyle.DarkFill, SmartArtQuickStyle.WhiteOutline), (diagram.ColorStyle!.Value, diagram.QuickStyle!.Value));
        Assert.AreEqual(SmartArtLayout.BasicProcess, diagram.Layout);
        Assert.IsTrue(diagram.IsReversed);
        Assert.AreEqual("Plan,-Scope,Build", Tree(presentation));
        Assert.AreEqual("PSA3805", Error(presentation, new SetSmartArtStyleOperation { Target = frame }).Code);
    }

    [TestMethod]
    public void NodeOperations_ChangeTheTree()
    {
        using Presentation presentation = Deck();
        string frame = FrameRef(presentation);

        _ = Applied(presentation, new AddSmartArtNodeOperation { Target = frame, Position = 0, Text = "Idea" });
        ApplyResult added = Applied(presentation, new AddSmartArtNodeOperation { Target = NodeRef(presentation, "Build"), Text = "Test", Children = [new() { Text = "Unit" }] });
        Assert.AreEqual("Idea,Plan,-Scope,Build,-Test,--Unit", Tree(presentation));
        Assert.HasCount(2, added.Operations[0].Created);

        _ = Applied(presentation, new MoveSmartArtNodeOperation { Target = NodeRef(presentation, "Test"), Parent = frame, Position = 0 });
        Assert.AreEqual("Test,-Unit,Idea,Plan,-Scope,Build", Tree(presentation));
        _ = Applied(presentation, new DemoteSmartArtNodeOperation { Target = NodeRef(presentation, "Idea") });
        Assert.AreEqual("Test,-Unit,-Idea,Plan,-Scope,Build", Tree(presentation));
        _ = Applied(presentation, new PromoteSmartArtNodeOperation { Target = NodeRef(presentation, "Idea") });
        Assert.AreEqual("Test,-Unit,Idea,Plan,-Scope,Build", Tree(presentation));
        _ = Applied(presentation, new SetSmartArtNodeAssistantOperation { Target = NodeRef(presentation, "Scope"), IsAssistant = true });
        Assert.IsTrue(Node(presentation, "Scope").IsAssistant);
        string test = NodeRef(presentation, "Test");
        ApplyResult deleted = Applied(presentation, new DeleteSmartArtNodeOperation { Target = test, Mode = SmartArtDeleteMode.PromoteChildren });
        Assert.AreEqual("Unit,Idea,Plan,-Scope,Build", Tree(presentation));
        Assert.AreEqual(test, deleted.Operations[0].Deleted.Single().ToString());
        _ = Applied(presentation, new DeleteSmartArtNodeOperation { Target = NodeRef(presentation, "Plan") });
        Assert.AreEqual("Unit,Idea,Build", Tree(presentation));
    }

    [TestMethod]
    public void NodeOperations_RefuseWhatTheTreeDoesNotAllow()
    {
        using Presentation presentation = Deck();
        string frame = FrameRef(presentation);
        string plan = NodeRef(presentation, "Plan");

        Assert.AreEqual("PSA1806", Error(presentation, new PromoteSmartArtNodeOperation { Target = plan }).Code);
        Assert.AreEqual("PSA1807", Error(presentation, new DemoteSmartArtNodeOperation { Target = plan }).Code);
        Assert.AreEqual("PSA1808", Error(presentation, new MoveSmartArtNodeOperation { Target = plan, Parent = NodeRef(presentation, "Scope"), Position = 0 }).Code);
        Assert.AreEqual("PSA1809", Error(presentation, new MoveSmartArtNodeOperation { Target = plan, Parent = frame, Position = 2 }).Code);
        Assert.AreEqual("PSA1809", Error(presentation, new AddSmartArtNodeOperation { Target = frame, Position = 3 }).Code);
        Assert.AreEqual("PSA1805", Error(presentation, new SetSmartArtNodeAssistantOperation { Target = plan, IsAssistant = true }).Code);
        Assert.AreEqual("PSA1805", Error(presentation, new AddSmartArtNodeOperation { Target = frame, IsAssistant = true }).Code);
        Assert.AreEqual("PSA1802", Error(presentation, new DeleteSmartArtNodeOperation { Target = frame + "/node:1" }).Code);
        Assert.AreEqual("PSA1802", Error(presentation, new DeleteSmartArtNodeOperation { Target = frame }).Code);
    }

    [TestMethod]
    public void SetSmartArtNodeText_HonoursTheExpectedText()
    {
        using Presentation presentation = Deck();
        string plan = NodeRef(presentation, "Plan");

        Assert.AreEqual("PSA3802", Error(presentation, new SetSmartArtNodeTextOperation { Target = plan, Text = "Think", ExpectText = "Other" }).Code);
        ApplyResult result = Applied(presentation, new SetSmartArtNodeTextOperation { Target = plan, Text = "Think", ExpectText = "Plan" });

        Assert.AreEqual("Think,-Scope,Build", Tree(presentation));
        Assert.IsTrue(result.Operations[0].Changed.Any(reference => reference.ToString() == plan));
    }

    [TestMethod]
    public void SetSmartArtNodeFormat_ResetsThenChanges()
    {
        using Presentation presentation = Deck();
        string plan = NodeRef(presentation, "Plan");

        _ = Applied(presentation, new SetSmartArtNodeFormatOperation { Target = plan, Geometry = "ellipse", Placement = new() { ScaleX = 150 } });
        SmartArtShapeFormat shape = Node(presentation, "Plan").Format.Primary;
        Assert.IsNotNull(shape.Geometry);
        Assert.AreEqual(Ratio.FromPercent(150), shape.Placement.ScaleX);
        _ = Applied(presentation, new SetSmartArtNodeFormatOperation { Target = plan, Reset = true, Placement = new() { ScaleY = 50 } });
        shape = Node(presentation, "Plan").Format.Primary;
        Assert.IsNull(shape.Geometry);
        Assert.IsNull(shape.Placement.ScaleX);
        Assert.AreEqual(Ratio.FromPercent(50), shape.Placement.ScaleY);

        Assert.AreEqual("PSA1812", Error(presentation, new SetSmartArtNodeFormatOperation { Target = plan, Shape = "nothing", Reset = true }).Code);
        Assert.AreEqual("PSA1814", Error(presentation, new SetSmartArtNodeFormatOperation { Target = plan, Geometry = "blob" }).Code);
        Assert.AreEqual("PSA3805", Error(presentation, new SetSmartArtNodeFormatOperation { Target = plan }).Code);
        Assert.AreEqual("PSA3806", Error(presentation, new SetSmartArtNodeFormatOperation { Target = plan, Placement = new() { Degrees = 4_000 } }).Code);
    }

    [TestMethod]
    public void ANodeThatTheLayoutDoesNotShow_IsWarned()
    {
        using var deck = new LayoutKit.Deck("A B", LayoutKit.Node("root", LayoutKit.Each(LayoutKit.On("ch", "node", count: "2"), LayoutKit.Shown("item", LayoutKit.On("self", "node")))));

        ApplyResult result = Applied(deck.Presentation, new AddSmartArtNodeOperation { Target = FrameRef(deck.Presentation), Text = "C" });

        Assert.IsTrue(deck.Diagram.GetAllNodes().Any(static node => node.IsHidden));
        Assert.AreEqual("PSA1818", result.Operations[0].Diagnostics.Single().Code.ToString());
    }

    [TestMethod]
    public void SetSmartArtNodePicture_NeedsAPictureShape()
    {
        using Presentation presentation = Deck();
        var image = new ImageSourceSpecJson { DataUri = "data:image/png;base64," + Convert.ToBase64String(ObjectDecks.Png) };

        Assert.AreEqual("PSA1815", Error(presentation, new SetSmartArtNodePictureOperation { Target = NodeRef(presentation, "Plan"), Image = image }).Code);
    }
}