// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting.Effective;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-202")]
public sealed class LineChainTests
{
    [TestMethod]
    public void WidthOnly_TakesTheRestFromTheStyle()
    {
        var deck = new FormatDeck();
        deck.Slide.Style = FormatDeck.Style(2, 0, 0);
        deck.Slide.Format.Line = new LineProperties(new Length(38_100));

        EffectiveLine line = deck.Slide.GetEffectiveFormat().Line;

        Assert.IsTrue(line.IsVisible);
        Assert.AreEqual(new Length(38_100), line.Width.Value);
        Assert.AreEqual(SourceLevel.Declared, line.Width.Source);
        Assert.AreEqual(Fill.Solid(FormatDeck.Blue), line.Fill.Value);
        Assert.AreEqual(SourceLevel.ShapeStyle, line.Fill.Source);
        Assert.AreEqual(LineDash.Preset(PresetLineDash.Dash), line.Dash.Value);
        Assert.AreEqual(new BevelJoin(), line.Join.Value);
        Assert.AreEqual(LineCap.Flat, line.Cap.Value);
        Assert.AreEqual(SourceLevel.BuiltInDefault, line.Cap.Source);
    }

    [TestMethod]
    public void EveryProperty_ResolvesOnItsOwn()
    {
        var deck = new FormatDeck();
        deck.Master.Format.Line = new LineProperties(cap: LineCap.Round, compound: CompoundLine.Double);
        deck.Layout.Format.Line = new LineProperties(alignment: PenAlignment.Inset, head: new LineEnd(LineEndType.Arrow));
        deck.Slide.Format.Line = new LineProperties(tail: new LineEnd(LineEndType.Oval, LineEndSize.Large, LineEndSize.Small));

        EffectiveLine line = deck.Slide.GetEffectiveFormat().Line;

        Assert.IsFalse(line.IsVisible, "No level declares a fill.");
        Assert.AreEqual(new Length(9_525), line.Width.Value);
        Assert.AreEqual(LineCap.Round, line.Cap.Value);
        Assert.AreEqual(SourceLevel.Master, line.Cap.Source);
        Assert.AreEqual(CompoundLine.Double, line.Compound.Value);
        Assert.AreEqual(PenAlignment.Inset, line.Alignment.Value);
        Assert.AreEqual(SourceLevel.Layout, line.Alignment.Source);
        Assert.AreEqual(new LineEnd(LineEndType.Arrow, LineEndSize.Medium, LineEndSize.Medium), line.Head.Value);
        Assert.AreEqual(new LineEnd(LineEndType.Oval, LineEndSize.Large, LineEndSize.Small), line.Tail.Value);
        Assert.AreEqual(LineDash.Solid, line.Dash.Value);
        Assert.AreEqual(LineDefaults.Join, line.Join.Value);
        Assert.IsNull(line.Sketch.Value);
    }
}
