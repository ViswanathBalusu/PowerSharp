// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.SmartArt;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.SmartArt.SmartArtOps;

namespace PowerSharp.Tests.Agent.Operations.SmartArt;

/// <summary>Dry runs and rollback of the SmartArt operations (T18.25.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-321")]
[Requirement("FR-SMA-322")]
public sealed class SmartArtTransactionTests
{
    [TestMethod]
    public void DryRun_IsAsTheRealRun_AndChangesNothing()
    {
        using Presentation presentation = Deck();

        // One deck for both, so that the dry run must give back the model IDs that it took.
        _ = Kit.WithSnapshot(Snapshot).DryRunThenRealRun(presentation, Batch(presentation));
    }

    [TestMethod]
    public void ABatchThatFails_LeavesTheDeckAsItWas()
    {
        using Presentation presentation = Deck();
        string before = Tree(presentation);
        string[] keys = [.. Frame(presentation).Diagram.GetAllNodes().Select(static node => node.ModelId)];

        _ = Kit.WithSnapshot(Snapshot).RollsBack(presentation, [.. Batch(presentation), new PromoteSmartArtNodeOperation { Target = "slide:999/shape:1/node:1" }]);

        Assert.AreEqual(before, Tree(presentation));
        CollectionAssert.AreEqual(keys, Frame(presentation).Diagram.GetAllNodes().Select(static node => node.ModelId).ToArray());
        Assert.AreEqual(SmartArtLayout.BasicBlockList, Frame(presentation).Diagram.Layout);
    }

    private static DeckOperation[] Batch(Presentation presentation)
    {
        string frame = FrameRef(presentation);
        return
        [
            new AddSmartArtNodeOperation { Target = frame, Text = "Ship" },
            new SetSmartArtNodeTextOperation { Target = NodeRef(presentation, "Plan"), Text = "Think" },
            new SetSmartArtStyleOperation { Target = frame, ColorStyle = "DarkFill" },
            new SetSmartArtLayoutOperation { Target = frame, Layout = "BasicProcess" },
            new DeleteSmartArtNodeOperation { Target = NodeRef(presentation, "Scope") },
            Add(presentation),
        ];
    }
}
