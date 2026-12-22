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

/// <summary>The operations on the tree of nodes (T18.25.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-314")]
[Requirement("FR-SMA-320")]
public sealed class NodeStructureOperationTests
{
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
}
