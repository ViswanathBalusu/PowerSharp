// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Chunking;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Builder;
using PowerSharp.Tests.Charts.Model;

namespace PowerSharp.Tests.Agent.Chunking;

/// <summary>The text of retrieval chunks (T38.09.02), written out in full.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-190")]
public sealed class ChunkTextBuilderTests
{
    [TestMethod]
    public void TextTablesPicturesAndNotes_AreInReadingOrder()
    {
        const string Outline = """
            { "title": "Deck", "sections": [ { "name": "Part", "slides": [
              { "title": "Text", "bullets": [ { "text": "One **bold**", "items": [ { "text": "Two" } ] } ], "notes": "First.\nSecond." },
              { "title": "Table", "table": { "headerRow": true, "rows": [["A", "B"], ["1", "x y"]] } },
              { "title": "Columns", "left": { "heading": "L", "body": "left" }, "right": { "heading": "R", "image": { "source": "p", "altText": "A red\n dot" } } } ] } ] }
            """;
        using Presentation deck = DeckBuilder.Build(DeckOutline.FromJson(Outline), new BuildOptions { ResolveImage = static _ => TestPng.Create(20, 10) }).Presentation!;
        string[] texts = [.. DeckChunker.Chunk(deck).Select(static chunk => chunk.Text)];

        Assert.AreEqual("Deck > Part > Text\n\nOne bold\n  Two\nNotes: First.\nSecond.", texts[0]);
        Assert.AreEqual("Deck > Part > Table\n\nA | B\n1 | x y", texts[1]);
        Assert.AreEqual("Deck > Part > Columns\n\nL\nleft\nR\nPicture: A red dot", texts[2]);
        Assert.IsFalse(DeckChunker.Chunk(deck, new ChunkOptions { IncludeNotes = false })[0].Text.Contains("Notes", System.StringComparison.Ordinal));
    }

    [TestMethod]
    public void ShapesOutOfOrder_AreReadAsTheEyeSeesThem()
    {
        using var deck = Presentation.Create();
        ShapeCollection shapes = NewSlide(deck);
        _ = shapes.AddTextBox(Box(50, 400), "third");
        _ = shapes.AddTextBox(Box(50, 250), "second");
        _ = shapes.AddTextBox(Box(50, 100), "first");
        Assert.AreEqual("first\nsecond\nthird", DeckChunker.Chunk(deck).Single().Text);
    }

    [TestMethod]
    public void HiddenAndDecorativeContent_IsLeftOut()
    {
        using var deck = Presentation.Create();
        ShapeCollection shapes = NewSlide(deck);
        shapes.AddTextBox(Box(50, 100), "hidden").IsHidden = true;
        Shape ornament = shapes.AddTextBox(Box(50, 200), string.Empty);
        ornament.AltText = "Swirl";
        ornament.IsDecorative = true;
        shapes.AddTextBox(Box(50, 300), "shown").AltText = "A label";
        Assert.AreEqual("Description: A label\nshown", DeckChunker.Chunk(deck).Single().Text);
    }

    [TestMethod]
    public void AMergedCell_ShowsItsTextOnce()
    {
        using Presentation deck = DeckBuilder.Build(DeckOutline.FromJson("""{ "slides": [ { "table": { "rows": [["a", ""], ["b", "c"]] } } ] }""")).Presentation!;
        _ = TableOf(deck).MergeCells(new TableRange(0, 0, 1, 2));
        Assert.AreEqual("a | \nb | c", DeckChunker.Chunk(deck).Single().Text);
    }

    [TestMethod]
    public void AChart_IsSummarized()
    {
        using var deck = Presentation.Create();
        Chart chart = ChartFixtures.NewChart();
        chart.Frame.Transform = new DeclaredTransform(Box(50, 100).Location, Box(50, 100).Size, null, null, null);
        BarChartGroup bars = chart.AddGroup(new BarChartGroup(is3D: false));
        _ = bars.AddSeries(0, name: "North", points: 3);
        _ = bars.AddSeries(1, points: 20);
        NewSlide(deck).Add(chart.Frame);
        chart.MarkLoaded();
        chart.Frame.AltText = "Sales";

        // The fixture gives point n the value n and the category Cn.
        Assert.AreEqual(
            "Description: Sales\nChart (clusteredColumn)\n  North: C1 1, C2 2, C3 3\n  Series 2: 20 values, first C1 1, last C20 20, smallest C1 1, largest C20 20",
            DeckChunker.Chunk(deck).Single().Text);
    }

    [TestMethod]
    public void ADiagram_GivesItsNodes()
    {
        using var deck = Presentation.Create();
        SmartArtFrame frame = NewSlide(deck).AddSmartArt(Box(50, 100));
        frame.Diagram.Nodes[0].SetText("Plan");
        string text = DeckChunker.Chunk(deck).Single().Text;
        StringAssert.StartsWith(text, "Plan");
        Assert.AreEqual(SmartArtChunkText.Get(frame.Diagram).Trim(), text);
    }

    private static Table TableOf(Presentation deck)
    {
        return deck.Slides[0].Shapes.Descendants().OfType<Table>().Single();
    }

    private static ShapeCollection NewSlide(Presentation deck)
    {
        return deck.Slides.Add(deck.Masters[0].Layouts.Single(static layout => layout.Name == "Blank")).Shapes.Shapes;
    }

    private static Rect2D Box(double left, double top)
    {
        return new Rect2D(Length.FromPoints(left), Length.FromPoints(top), Length.FromPoints(200), Length.FromPoints(60));
    }
}
