// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Text;

/// <summary>Tables, charts and alternative text in text extraction (spec 34 section 6.5 rules 3 and 4, T34.07.04). The nodes of SmartArt are in <see cref="SmartArtTextTests"/>.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-126")]
public sealed class StructuredContentTextTests
{
    private static readonly Rect2D s_bounds = new(Length.Zero, Length.Zero, Length.FromCentimeters(12), Length.FromCentimeters(6));
    private static readonly TextExtractionOptions s_charts = new(IncludeChartText: true);

    [TestMethod]
    public void ATable_IsRowsOfCells()
    {
        using Presentation presentation = Deck(static shapes => AddTable(shapes));

        Assert.AreEqual("before\nName\tCount\nTwo words\t2\nafter", Text(presentation, new TextExtractionOptions()));
        Assert.AreEqual("before\nafter", Text(presentation, new TextExtractionOptions(IncludeTables: false)));
    }

    [TestMethod]
    public void CellsThatAreMergedAway_AreSkipped()
    {
        using Presentation presentation = Deck(static shapes =>
        {
            Table table = shapes.AddTable(3, 3, s_bounds);
            _ = table.MergeCells(new TableRange(0, 0, 1, 2));
            _ = table.MergeCells(new TableRange(1, 2, 2, 1));
            for (int row = 0; row < 3; row++)
            {
                for (int column = 0; column < 3; column++)
                {
                    if (table[row, column].MergeOrigin == table[row, column])
                    {
                        table.SetText(row, column, "r" + row + "c" + column);
                    }
                }
            }
        });

        Assert.AreEqual("before\nr0c0\tr0c2\nr1c0\tr1c1\tr1c2\nr2c0\tr2c1\nafter", Text(presentation, new TextExtractionOptions()));
    }

    [TestMethod]
    public void AnEmptyTable_HasNoText_AndAnEmptyCellKeepsItsPlace()
    {
        using Presentation empty = Deck(static shapes => shapes.AddTable(2, 2, s_bounds));
        Assert.AreEqual("before\nafter", Text(empty, new TextExtractionOptions()));

        using Presentation partly = Deck(static shapes => shapes.AddTable(1, 3, s_bounds).SetText(0, 2, "last"));
        Assert.AreEqual("before\n\t\tlast\nafter", Text(partly, new TextExtractionOptions()));
    }

    [TestMethod]
    public void AChart_IsTitleAxesSeriesAndCategories()
    {
        using Presentation presentation = Deck(static shapes => AddChart(shapes));

        Assert.AreEqual("before\nafter", Text(presentation, new TextExtractionOptions()), "Chart text is off by default.");
        Assert.AreEqual("before\nSales by quarter\nQuarter\nUnits\nNorth\nSouth\nQ1\nQ2\nafter", Text(presentation, s_charts));
    }

    [TestMethod]
    public void AltText_FollowsTheTextOfTheShape()
    {
        using Presentation presentation = Deck(static shapes =>
        {
            AddTable(shapes).AltText = "Counts\r\nby name";
            Shape empty = shapes.AddTextBox(s_bounds, string.Empty);
            empty.AltText = "A line";
            Shape decoration = shapes.AddTextBox(s_bounds, "Border");
            decoration.AltText = "Not said";
            decoration.IsDecorative = true;
        });

        Assert.AreEqual("before\nName\tCount\nTwo words\t2\n[alt: Counts by name]\n[alt: A line]\nBorder\nafter", Text(presentation, new TextExtractionOptions(IncludeAltText: true)));
        Assert.DoesNotContain("[alt", Text(presentation, new TextExtractionOptions()));
    }

    [TestMethod]
    public void ReadingOrderAndSavedDecks_GiveTheSameText()
    {
        using Presentation presentation = Deck(static shapes =>
        {
            _ = AddTable(shapes);
            AddChart(shapes);
        });
        var options = new TextExtractionOptions(IncludeChartText: true, IncludeAltText: true);
        string expected = Text(presentation, options);
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx);
        stream.Position = 0;

        Assert.AreEqual(expected, PresentationText.Extract(stream, options).Slides[0].Text);
        string[] lines = Text(presentation, options with { Arrangement = TextArrangement.ReadingOrder }).Split('\n');
        CollectionAssert.AreEquivalent(expected.Split('\n'), lines);
    }

    private static Table AddTable(ShapeCollection shapes)
    {
        Table table = shapes.AddTable(2, 2, s_bounds);
        table.SetText(0, 0, "Name");
        table.SetText(0, 1, "Count");
        table.SetText(1, 0, "Two\nwords");
        table.SetText(1, 1, "2");
        return table;
    }

    private static void AddChart(ShapeCollection shapes)
    {
        _ = shapes.AddChart(
            new ChartSpec
            {
                Title = "Sales by quarter",
                Data = new ChartSpecData
                {
                    Categories = ["Q1", "Q2"],
                    Series = [new ChartSpecSeries { Name = "North", Values = [1, 2] }, new ChartSpecSeries { Name = "South", Values = [3, 4] }],
                },
                Axes = [new ChartSpecAxis { Role = AxisRole.PrimaryCategory, Title = "Quarter" }, new ChartSpecAxis { Role = AxisRole.PrimaryValue, Title = "Units" }],
            },
            s_bounds);
    }

    private static Presentation Deck(Action<ShapeCollection> change)
    {
        var presentation = Presentation.Create();
        ShapeCollection shapes = presentation.Slides.Add(presentation.Masters[0].Layouts[^1]).Shapes.Shapes;
        _ = shapes.AddTextBox(s_bounds, "before");
        change(shapes);
        _ = shapes.AddTextBox(s_bounds, "after");
        return presentation;
    }

    private static string Text(Presentation presentation, TextExtractionOptions options)
    {
        return PresentationText.Extract(presentation, options).Slides[0].Text;
    }
}
