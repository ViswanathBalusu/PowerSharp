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

/// <summary><c>setSmartArtNodes</c> (T18.25.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-312")]
[Requirement("FR-SMA-320")]
[Requirement("FR-SMA-322")]
public sealed class SetSmartArtNodesOperationTests
{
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
    public void SetSmartArtNodes_DryRunIsAsTheRealRun()
    {
        using Presentation presentation = Deck();
        var operation = new SetSmartArtNodesOperation { Target = FrameRef(presentation), Nodes = [new() { Text = "Build", Id = Node(presentation, "Build").Key.Value }, new() { Text = "Ship" }] };

        _ = Kit.WithSnapshot(Snapshot).DryRunThenRealRun(presentation, operation);

        Assert.AreEqual("Build,Ship", Tree(presentation));
    }

    [TestMethod]
    public void SetSmartArtNodes_IsRolledBack()
    {
        using Presentation presentation = Deck();
        string before = Tree(presentation);
        string plan = NodeRef(presentation, "Plan");

        _ = Kit.WithSnapshot(Snapshot).RollsBack(
            presentation,
            new SetSmartArtNodesOperation { Target = FrameRef(presentation), Nodes = [new() { Text = "Ship" }] },
            new DeleteSmartArtNodeOperation { Target = "slide:999/shape:1/node:1" });

        Assert.AreEqual(before, Tree(presentation));
        Assert.AreEqual(plan, NodeRef(presentation, "Plan"));
    }
}
