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

/// <summary><c>addSmartArt</c> (T18.25.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-311")]
[Requirement("FR-SMA-320")]
public sealed class AddSmartArtOperationTests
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
        Assert.AreEqual("PSA1803", Error(presentation, Add(presentation) with { Layout = "automatic" }).Code);
        Assert.AreEqual("PSA1804", Error(presentation, Add(presentation) with { ColorStyle = "Rainbow" }).Code);
        Assert.AreEqual("PSA1804", Error(presentation, Add(presentation) with { QuickStyle = "3" }).Code);
        OpError assistant = Error(presentation, Add(presentation) with { Nodes = [new() { Text = "a", IsAssistant = true }] });
        Assert.AreEqual(("PSA1805", "/ops/0/nodes/0/isAssistant"), (assistant.Code, assistant.JsonPointer));
        Assert.AreEqual("PSA1805", Error(presentation, Add(presentation) with { Nodes = [new() { Text = new string('x', 4_001) }] }).Code);
        Assert.AreEqual("PSA1805", Error(presentation, Add(presentation) with { Nodes = [.. Enumerable.Repeat(new SmartArtNodeSpecJson { Text = "a" }, 501)] }).Code);
        Assert.AreEqual("PSA3806", Error(presentation, Add(presentation) with { Nodes = [new() { Text = "\u0001" }] }).Code);
    }

    [TestMethod]
    public void AddSmartArt_RefusesBadBounds()
    {
        using Presentation presentation = Deck();
        AddSmartArtOperation add = Add(presentation);

        foreach (BoundsJson bounds in new[] { add.Bounds with { Width = LengthJson.FromEmu(-1) }, add.Bounds with { Height = LengthJson.FromEmu(-1) }, add.Bounds with { X = LengthJson.FromEmu(long.MaxValue) } })
        {
            OpError error = Error(presentation, add with { Bounds = bounds });

            Assert.StartsWith("/ops/0/bounds", error.JsonPointer!);
        }
    }

    [TestMethod]
    public void AddSmartArt_DryRunsAndRollsBack()
    {
        using Presentation presentation = Deck();
        _ = Kit.WithSnapshot(Snapshot).DryRunThenRealRun(presentation, Add(presentation) with { Nodes = [new() { Text = "a" }] });

        _ = Kit.WithSnapshot(Snapshot).RollsBack(presentation, Add(presentation), new DeleteSmartArtNodeOperation { Target = "slide:999/shape:1/node:1" });
    }
}
