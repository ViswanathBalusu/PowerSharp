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

/// <summary>The operations on a whole diagram (T18.25.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-313")]
[Requirement("FR-SMA-320")]
public sealed class DiagramOperationTests
{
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
    public void ANodeThatTheLayoutDoesNotShow_IsWarned()
    {
        using var deck = new LayoutKit.Deck("A B", LayoutKit.Node("root", LayoutKit.Each(LayoutKit.On("ch", "node", count: "2"), LayoutKit.Shown("item", LayoutKit.On("self", "node")))));

        ApplyResult result = Applied(deck.Presentation, new AddSmartArtNodeOperation { Target = FrameRef(deck.Presentation), Text = "C" });

        Assert.IsTrue(deck.Diagram.GetAllNodes().Any(static node => node.IsHidden));
        Assert.AreEqual("PSA1818", result.Operations[0].Diagnostics.Single().Code.ToString());
    }
}
