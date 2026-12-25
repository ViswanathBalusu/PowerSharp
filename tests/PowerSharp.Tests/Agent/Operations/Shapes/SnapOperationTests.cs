// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Shapes;
using static PowerSharp.Tests.Agent.Operations.Shapes.ShapeOps;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Agent.Operations.Shapes;

/// <summary>
/// The snap member of setBounds, alignShapes and addShape (FR-SHP-238, T09.20.04). The boxes are A (100, 200, 400 x 100), B (1000, 500, 200 x 300) and
/// C (2000, 900, 100 x 100) in EMU.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-238")]
public sealed class SnapOperationTests
{
    [TestMethod]
    public void SetBounds_SnapsAMove_AndReportsTheGuides()
    {
        (ShapeDeck deck, AutoShape a, AutoShape b, _) = Three();

        ApplyResult result = Apply(deck, "{\"op\":\"setBounds\",\"target\":\"" + Ref(a) + "\",\"x\":1003,\"y\":3000,\"snap\":{\"tolerance\":5}}");

        Assert.AreEqual(Box(1000, 3000, 400, 100), a.GetSlideBounds());
        JsonElement guide = result.Operations[0].Data!.Value.GetProperty("guides")[0];
        Assert.AreEqual("x", guide.GetProperty("axis").GetString());
        Assert.AreEqual("edge", guide.GetProperty("kind").GetString());
        Assert.AreEqual(1000, guide.GetProperty("at").GetInt64());
        Assert.AreEqual(Ref(b), guide.GetProperty("refs")[0].GetString());
    }

    [TestMethod]
    public void SetBounds_SnapsTheEdgeThatAResizeMoves()
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();

        // The right edge would be 1197, 3 from the right edge of B.
        _ = Apply(deck, "{\"op\":\"setBounds\",\"target\":\"" + Ref(a) + "\",\"width\":1097,\"snap\":{\"tolerance\":5}}");

        Assert.AreEqual(Box(100, 200, 1100, 100), a.GetSlideBounds());
    }

    [TestMethod]
    public void WithoutSnap_OrWhenItIsOff_NothingSnaps()
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();

        ApplyResult result = Apply(deck, "{\"op\":\"setBounds\",\"target\":\"" + Ref(a) + "\",\"x\":1003,\"snap\":{\"enabled\":false,\"tolerance\":5}}");

        Assert.AreEqual(Box(1003, 200, 400, 100), a.GetSlideBounds());
        Assert.IsNull(result.Operations[0].Data);
    }

    [TestMethod]
    public void AlignShapes_SnapsTheSharedLineToAnotherShape()
    {
        (ShapeDeck deck, AutoShape a, AutoShape b, AutoShape c) = Three();
        _ = Apply(deck, "{\"op\":\"setBounds\",\"target\":\"" + Ref(c) + "\",\"x\":103}");

        // A and B align left at 100, which snaps to the left edge of C at 103.
        _ = Apply(deck, "{\"op\":\"alignShapes\",\"targets\":[\"" + Ref(a) + "\",\"" + Ref(b) + "\"],\"alignment\":\"left\",\"snap\":{\"tolerance\":5}}");

        Assert.AreEqual(Box(103, 200, 400, 100), a.GetSlideBounds());
        Assert.AreEqual(Box(103, 500, 200, 300), b.GetSlideBounds());
    }

    [TestMethod]
    public void AddShape_SnapsItsPositionAndKeepsItsSize()
    {
        (ShapeDeck deck, _, _, _) = Three();

        ApplyResult result = Apply(deck, "{\"op\":\"addShape\",\"parent\":\"" + ElementRef.Of(deck.Slide) + "\",\"kind\":\"autoShape\",\"bounds\":{\"x\":1002,\"y\":3000,\"width\":50,\"height\":50},\"snap\":{\"tolerance\":5}}");

        Shape added = deck.Slide.Shapes.Shapes[3];
        Assert.AreEqual(Box(1000, 3000, 50, 50), added.GetSlideBounds());
        Assert.AreEqual(1, result.Operations[0].Data!.Value.GetProperty("guides").GetArrayLength());
    }

    [TestMethod]
    public void ANegativeTolerance_IsRefused()
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();

        ApplyResult result = Kit.ApplyJson(deck.Presentation, "{\"ops\":[{\"op\":\"setBounds\",\"target\":\"" + Ref(a) + "\",\"x\":1,\"snap\":{\"tolerance\":-1}}]}").Result;

        Assert.AreNotEqual(ApplyStatus.Applied, result.Status);
    }

    private static ApplyResult Apply(ShapeDeck deck, string operation)
    {
        return Kit.ApplyJson(deck.Presentation, "{\"ops\":[" + operation + "]}").Applied().Result;
    }
}
