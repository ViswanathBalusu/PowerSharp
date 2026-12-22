// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using BoundsOperation = PowerSharp.AgentInterface.Operations.Shapes.SetBoundsOperation;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Shapes;
using static PowerSharp.Tests.Agent.Operations.Shapes.ShapeOps;

namespace PowerSharp.Tests.Agent.Operations.Shapes;

/// <summary>Tests of setBounds (T09.14.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-414")]
[Requirement("TR-SHP-012")]
public sealed class SetBoundsTests
{
    private const long M = 1_000_000;

    private static LengthJson Emu(long value)
    {
        return LengthJson.FromEmu(value);
    }

    private static (long, long, long, long) Frame(Shape shape)
    {
        ShapeFrame frame = shape.GetEffectiveFrame().Value;
        return (frame.X.Emu, frame.Y.Emu, frame.Width.Emu, frame.Height.Emu);
    }

    // Box A is at (100, 200) with the size 400 x 100; its center is (300, 250).
    [TestMethod]
    [DataRow(500L, null, null, null, BoundsAnchor.TopLeft, false, 500L, 200L, 400L, 100L)]
    [DataRow(null, 50L, null, 300L, BoundsAnchor.TopLeft, false, 100L, 50L, 400L, 300L)]
    [DataRow(null, null, 800L, null, BoundsAnchor.Center, false, -100L, 200L, 800L, 100L)]
    [DataRow(1000L, 1000L, 200L, 200L, BoundsAnchor.Center, false, 900L, 900L, 200L, 200L)]
    [DataRow(null, null, 800L, null, BoundsAnchor.TopLeft, true, 100L, 200L, 800L, 200L)]
    [DataRow(null, null, null, 50L, BoundsAnchor.TopLeft, true, 100L, 200L, 200L, 50L)]
    [DataRow(null, null, 800L, 150L, BoundsAnchor.TopLeft, true, 100L, 200L, 600L, 150L)]
    public void Apply_Values(long? x, long? y, long? width, long? height, BoundsAnchor anchor, bool keepAspect, long left, long top, long wide, long high)
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();
        var operation = new BoundsOperation
        {
            Target = Ref(a),
            X = x is { } px ? Emu(px) : null,
            Y = y is { } py ? Emu(py) : null,
            Width = width is { } w ? Emu(w) : null,
            Height = height is { } h ? Emu(h) : null,
            Anchor = anchor,
            KeepAspect = keepAspect,
            Snap = new SnapJson { Enabled = true },
        };

        _ = Kit.Apply(deck.Presentation, operation).Applied();

        Assert.AreEqual((left, top, wide, high), Frame(a));
    }

    [TestMethod]
    public void Apply_PercentOfTheSlide()
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();
        long slide = deck.Presentation.SlideSize.Width.Emu;

        _ = Kit.ApplyJson(deck.Presentation, $$"""{ "ops": [ { "op": "setBounds", "target": "{{Ref(a)}}", "width": "50%" } ] }""").Applied();

        Assert.AreEqual(slide / 2, a.GetEffectiveFrame().Value.Width.Emu);
    }

    [TestMethod]
    public void Apply_AspectLock_KeepsTheRatioAndWarns()
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();
        a.Locks = ShapeLockFlags.AspectRatio;

        ApplyResult result = Kit.Apply(deck.Presentation, new BoundsOperation { Target = Ref(a), Width = Emu(800) }).Applied().Result;

        Assert.AreEqual((100L, 200L, 800L, 200L), Frame(a));
        Assert.AreEqual(1, result.Operations[0].Diagnostics.Count);
        _ = Kit.Apply(deck.Presentation, new BoundsOperation { Target = Ref(a), Width = Emu(10), OverrideLocks = true }).Applied();
        Assert.AreEqual((100L, 200L, 10L, 200L), Frame(a));
    }

    // Glued right of A to left of B, then B moves below A.
    [TestMethod]
    [DataRow(BoundsConnectorMode.Follow, 3, 1, true)]
    [DataRow(BoundsConnectorMode.Reroute, 2, 0, true)]
    [DataRow(BoundsConnectorMode.None, 3, 1, false)]
    public void Apply_Connectors(BoundsConnectorMode mode, int start, int end, bool changes)
    {
        var deck = new ShapeDeck();
        AutoShape a = ShapeDeck.Add(deck.Slide, new AutoShape(), transform: ShapeDeck.Full(0, 0, M, M));
        AutoShape b = ShapeDeck.Add(deck.Slide, new AutoShape(), transform: ShapeDeck.Full(3 * M, 0, M, M));
        _ = Kit.Apply(deck.Presentation, new ConnectShapesOperation { Start = new() { Shape = Ref(a) }, End = new() { Shape = Ref(b) } }).Applied();
        Connector connector = deck.Slide.Shapes.Shapes.OfType<Connector>().Single();
        DeclaredTransform? before = connector.Transform;

        ApplyResult result = Kit.Apply(deck.Presentation, new BoundsOperation { Target = Ref(b), X = Emu(0), Y = Emu(3 * M), Connectors = mode }).Applied().Result;

        Assert.AreEqual((start, end), (connector.Start!.Value.SiteIndex, connector.End!.Value.SiteIndex));
        Assert.AreEqual(changes, !Equals(before, connector.Transform));
        Assert.AreEqual(changes ? 2 : 1, result.Operations[0].Changed.Count);
        Assert.AreEqual(ConnectorUpdate.FollowEndpoints, deck.Presentation.ConnectorUpdate);
    }

    [TestMethod]
    public void Apply_DryRunUndoRollback()
    {
        DryRunUndoAndRollback(static deck => new BoundsOperation { Target = Ref(deck.Slide.Shapes.Shapes[0]), Width = Emu(7) });
    }

    [TestMethod]
    public void Apply_Errors()
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();
        string target = Ref(a);

        Assert.AreEqual("PSA3805", SingleError(deck, new BoundsOperation { Target = target }).Code);
        Assert.AreEqual("PSA3803", SingleError(deck, new BoundsOperation { Target = "slide:999/shape:1", X = Emu(1) }).Code);
        Assert.AreEqual("PSA3806", SingleError(deck, new BoundsOperation { Target = target, Width = Emu(-1) }).Code);
        Assert.AreEqual("PSA0917", SingleError(deck, new BoundsOperation { Target = target, X = Emu(30_000_000_000_000) }).Code);
        a.Locks = ShapeLockFlags.Move;
        Assert.AreEqual("PSA0905", SingleError(deck, new BoundsOperation { Target = target, X = Emu(1) }).Code);
        a.Locks = ShapeLockFlags.Resize;
        Assert.AreEqual("PSA0905", SingleError(deck, new BoundsOperation { Target = target, Height = Emu(1) }).Code);
        _ = Kit.Apply(deck.Presentation, new BoundsOperation { Target = target, Height = Emu(1), OverrideLocks = true }).Applied();
    }
}
