// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Objects;
using PowerSharp.Objects;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.Objects.ObjectFixture;
using static PowerSharp.Tests.Agent.Operations.Objects.ObjectKit;

namespace PowerSharp.Tests.Agent.Operations.Objects;

/// <summary>Tests of addInk and setInkBrush (T15.18.03, FR-MED-416). A point is 12,700 EMU.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-416")]
public sealed class InkOperationTests
{
    private static AddInkOperation Add(ObjectFixture deck)
    {
        return new AddInkOperation
        {
            Parent = deck.Parent,
            Units = InkUnit.Pt,
            Traces =
            [
                new InkTraceJson { Points = [[10, 10], [110, 60]] },
                new InkTraceJson { Points = [[10, 60, 0.5], [110, 10, 1]], Brush = new InkBrushJson { Width = LengthJson.FromEmu(36000), Highlighter = true } },
            ],
        };
    }

    private static string Added(ObjectFixture deck)
    {
        _ = Kit.Apply(deck.Presentation, Add(deck)).Applied();
        return ElementRef.Of(deck.Single<InkShape>()).ToString();
    }

    [TestMethod]
    public void Add_ConvertsUnitsAndBrushes()
    {
        var deck = new ObjectFixture();

        _ = Added(deck);

        InkShape ink = deck.Single<InkShape>();
        Assert.AreEqual(2, ink.Traces.Count);
        Assert.AreEqual(18000, ink.Traces[0].Brush.Width.Emu);
        Assert.AreEqual(36000, ink.Traces[1].Brush.Width.Emu);
        Assert.AreEqual(36000, ink.Traces[1].Brush.Height.Emu);
        Assert.IsTrue(ink.Traces[1].Brush.IsHighlighter);

        // The box of the points: 100 by 50 points, one unit of 360 EMU more.
        Assert.AreEqual(1_270_360, ink.DeclaredTransform!.Extent!.Value.Width.Emu);
        Assert.AreEqual(635_360, ink.DeclaredTransform!.Extent!.Value.Height.Emu);
    }

    [TestMethod]
    public void Add_InvalidData_IsPsa1509()
    {
        var deck = new ObjectFixture();

        OpError error = deck.SingleError(Add(deck) with { Traces = [new InkTraceJson { Points = [[1, 2], [3]] }] });

        Assert.AreEqual("PSA1509", error.Code);
        StringAssert.EndsWith(error.JsonPointer, "/traces/0/points/1", System.StringComparison.Ordinal);
        Assert.AreEqual("PSA1509", deck.SingleError(Add(deck) with { Traces = [] }).Code);
        Assert.AreEqual("PSA1509", deck.SingleError(Add(deck) with { Traces = [new InkTraceJson { Points = [[1, 2, 3]] }] }).Code);
    }

    [TestMethod]
    public void Brush_OneOrAllTraces()
    {
        var deck = new ObjectFixture();
        string target = Added(deck);
        InkShape ink = deck.Single<InkShape>();

        _ = Kit.Apply(deck.Presentation, new SetInkBrushOperation { Target = target, Trace = JsonElement.Parse("0"), Brush = new InkBrushJson { Width = LengthJson.FromEmu(100) } }).Applied();
        Assert.AreEqual(100, ink.Traces[0].Brush.Width.Emu);
        Assert.AreEqual(36000, ink.Traces[1].Brush.Width.Emu);

        _ = Kit.Apply(deck.Presentation, new SetInkBrushOperation { Target = target, Trace = JsonElement.Parse("\"all\""), Brush = new InkBrushJson { Transparency = 25 } }).Applied();
        Assert.IsTrue(ink.Traces.All(static trace => trace.Brush.Transparency.Percent == 25));
        Assert.AreEqual(100, ink.Traces[0].Brush.Width.Emu);
    }

    [TestMethod]
    public void Brush_Errors()
    {
        var deck = new ObjectFixture();
        string target = Added(deck);

        Assert.AreEqual("PSA1509", deck.SingleError(new SetInkBrushOperation { Target = target, Trace = JsonElement.Parse("2"), Brush = new InkBrushJson() }).Code);
        Assert.AreEqual("PSA1509", deck.SingleError(new SetInkBrushOperation { Target = target, Brush = new InkBrushJson { Transparency = 101 } }).Code);
        _ = Kit.Apply(deck.Presentation, new AddZoomOperation { Parent = deck.Parent, Kind = ZoomKind.Section, Target = JsonElement.Parse("\"section:1\""), Bounds = Box(0, 0, 100, 100) }).Applied();
        Assert.AreEqual("PSA1514", deck.SingleError(new SetInkBrushOperation { Target = ElementRef.Of(deck.Single<SectionZoomFrame>()).ToString(), Brush = new InkBrushJson() }).Code);
    }

    [TestMethod]
    public void Apply_DryRunUndoRollback()
    {
        DryRunUndoAndRollback(static deck => Add(deck));
        DryRunUndoAndRollback(static deck => new SetInkBrushOperation { Target = Added(deck), Brush = new InkBrushJson { Width = LengthJson.FromEmu(100) } });
    }
}
