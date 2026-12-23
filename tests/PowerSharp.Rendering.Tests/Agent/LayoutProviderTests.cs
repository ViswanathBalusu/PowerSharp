// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Agent.Lint;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-213")]
public sealed class LayoutProviderTests
{
    [TestMethod]
    public void AnOverflowingTextBox_IsDescribedWithAProvider_AndNotWithout()
    {
        using var deck = new LayoutLintDeck();
        _ = deck.Box("aaaaaaaaaaaaaaa aaaaaaaaaaaaaaa");

        string without = deck.Presentation.Describe(new DescribeOptions(DetailLevel.Layout)).ToJson();
        DeckView view = deck.Presentation.Describe(new DescribeOptions(DetailLevel.Layout) { Layout = new RenderingLayoutProvider(deck.Measurement) });
        string with = view.ToJson();

        StringAssert.Contains(without, "\"layout\":\"unavailable\"");
        Assert.IsFalse(without.Contains("textLayout", System.StringComparison.Ordinal));
        StringAssert.Contains(with, "\"layout\":\"available\"");
        StringAssert.Contains(with, "\"textLayout\":{\"overflow\":true,\"overflowPt\":24,\"overflowLines\":1,\"lines\":2,\"fontScale\":1,\"fittedSizePt\":20}");
    }

    [TestMethod]
    public void TheCellsOfATable_ThatDoNotFit_AreNamed()
    {
        using var deck = new LayoutLintDeck();
        var table = new Table([Length.FromPoints(40), Length.FromPoints(200)], [Length.FromPoints(30)]);
        deck.Slide.Shapes.Shapes.Add(table);
        table.Transform = new DeclaredTransform(new Point2D(Length.FromPoints(100), Length.FromPoints(100)), new Size2D(Length.FromPoints(240), Length.FromPoints(30)), null, null, null);
        table.SetText(0, 0, "aaaaaaaaaaaa");
        table.SetText(0, 1, "a");

        string json = deck.Presentation.Describe(new DescribeOptions(DetailLevel.Layout) { Layout = new RenderingLayoutProvider(deck.Measurement) }).ToJson();
        System.Collections.Generic.IReadOnlyList<PowerSharp.AgentInterface.Lint.ElementMeasurement> parts = new RenderingLayoutProvider(deck.Measurement).MeasureParts(table, default);

        Assert.IsTrue(parts.Count >= 2, json);
        Assert.IsTrue(parts.All(static part => part.Text!.Runs.Count == 1), string.Join(", ", parts.Select(static part => part.Ref.ToString())));
        StringAssert.Contains(json, "\"overflow\":[");
    }

    [TestMethod]
    public void TheNodesOfADiagram_HavePositionsAndRuns()
    {
        using var deck = new LayoutLintDeck();
        SmartArtFrame frame = deck.Slide.Shapes.Shapes.AddSmartArt(
            new Rect2D(Length.FromPoints(50), Length.FromPoints(50), Length.FromPoints(600), Length.FromPoints(300)),
            SmartArtLayout.BasicBlockList,
            new SmartArtCreateOptions { Nodes = [new SmartArtNodeSpec("aaa"), new SmartArtNodeSpec("bbb")] });

        System.Collections.Generic.IReadOnlyList<PowerSharp.AgentInterface.Lint.ElementMeasurement> parts = new RenderingLayoutProvider(deck.Measurement).MeasureParts(frame, default);

        Assert.AreEqual(2, parts.Count(static part => part.Text is { Runs.Count: > 0 }), string.Join(", ", parts.Select(static part => part.Ref.ToString())));
        StringAssert.Contains(deck.Presentation.Describe(new DescribeOptions(DetailLevel.Layout) { Layout = new RenderingLayoutProvider(deck.Measurement) }).ToJson(), "elementBounds");
    }
}
