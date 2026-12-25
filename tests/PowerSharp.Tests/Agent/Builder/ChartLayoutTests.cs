// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.Charts;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Builder;

/// <summary>Chart slides take layouts with a place for the chart, and the chart fills it (T38.13.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-184")]
public sealed class ChartLayoutTests
{
    private const string Chart = """{ "type": "pie", "categories": ["a", "b"], "series": [ { "name": "s", "values": [1, 2] } ] }""";

    [TestMethod]
    public void TheChart_TakesThePlaceOfTheContentPlaceholder()
    {
        DeckBuildResult result = DeckBuilder.Build(DeckOutline.FromJson("""{ "slides": [ { "title": "Share", "chart": ~ } ] }""".Replace("~", Chart, System.StringComparison.Ordinal)));
        using Presentation deck = result.Presentation!;
        Slide slide = deck.Slides[0];
        Assert.AreEqual("Title and Content", slide.Layout!.Name);
        ChartFrame frame = slide.Shapes.Shapes.OfType<ChartFrame>().Single();
        Assert.AreEqual(PlaceholderType.Object, frame.Placeholder?.Type);
        Shape area = slide.Layout.Shapes.Descendants().Single(static shape => shape.Placeholder?.Type == PlaceholderType.Object);
        Assert.AreEqual(area.GetSlideBounds(), frame.GetSlideBounds());
        Assert.IsEmpty(slide.Shapes.Descendants().OfType<AutoShape>().Where(static shape => shape.Placeholder?.Type == PlaceholderType.Object).ToList());
    }

    [TestMethod]
    public void ChartAndText_TakeTwoPlaces()
    {
        DeckBuildResult result = DeckBuilder.Build(DeckOutline.FromJson("""{ "slides": [ { "title": "Share", "bullets": [ { "text": "note" } ], "chart": ~ } ] }""".Replace("~", Chart, System.StringComparison.Ordinal)));
        using Presentation deck = result.Presentation!;
        Assert.HasCount(1, deck.Slides);
        Assert.AreEqual("Two Content", deck.Slides[0].Layout!.Name);
        Assert.HasCount(1, deck.Slides[0].Shapes.Shapes.OfType<ChartFrame>().ToList());
    }
}
