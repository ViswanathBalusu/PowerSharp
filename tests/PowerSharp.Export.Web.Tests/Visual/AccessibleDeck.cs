// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Export.Web.Tests.Visual;

/// <summary>The deck of corpus/accessibility: everything that has a role in a page, as an author who cares would make it. It uses the public model only.</summary>
internal static class AccessibleDeck
{
    public const string Title = "Quarterly report";

    /// <summary>Makes the deck: a title, a list with a link, figures, a table, and a slide without a title.</summary>
    public static Presentation Create()
    {
        var deck = Presentation.Create();
        deck.Properties.Core.Title = Title;
        deck.Properties.Core.Language = "en-US";

        Slide opening = AddSlide(deck, "Results of the quarter");
        AutoShape list = opening.Shapes.Shapes.AddTextBox(Box(60, 150, 600, 160), "Revenue grew\nCosts fell");
        foreach (Paragraph paragraph in list.TextBody!.Paragraphs)
        {
            paragraph.Properties.Bullet = new Bullet.Character("\u2022");
        }

        AutoShape link = opening.Shapes.Shapes.AddTextBox(Box(60, 330, 600, 50), "Read ");
        link.TextBody!.Paragraphs[0].AppendRun("the whole report").Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com/report") with { Tooltip = "Opens the report" };
        Run foreign = opening.Shapes.Shapes.AddTextBox(Box(60, 400, 600, 50), "Guten Tag").TextBody!.Paragraphs[0].Runs.First();
        foreign.Properties.Language = "de-DE";
        opening.EnsureNotes().Text = "Say hello first.";
        _ = opening.Comments.Add(deck.CommentAuthors.Add("Ada", "A"), "Is this the final number?", new CommentOptions { Created = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero) });

        Slide figures = AddSlide(deck, "Figures");
        var pixels = new RgbaImage(8, 8);
        pixels.Pixels.AsSpan().Fill(0x80);
        figures.Shapes.Shapes.AddPicture(deck.Images.Add(TestPng.Write(pixels)).Reference, Box(60, 150, 200, 120), PictureFit.Stretch).AltText = "The office in the north, seen from the harbor";
        figures.Shapes.Shapes.AddChart(ChartType.ClusteredColumn, Box(280, 150, 300, 200), new NewChartData(["Q1", "Q2"], [new NewChartSeries("North", [3, 4])])).AltText = "Revenue by quarter: 3 and 4 million";
        AutoShape star = figures.Shapes.Shapes.AddAutoShape(PresetShape.Star5, Box(620, 150, 80, 80));
        star.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(200, 160, 20));
        star.IsDecorative = true;

        Slide costs = AddSlide(deck, "Costs of the regions");
        Table table = costs.Shapes.Shapes.AddTable(3, 2, Box(60, 150, 400, 120));
        table.AltText = "Costs of the regions";
        table.Options = table.Options with { FirstRow = true };
        string[][] cells = [["Region", "Costs"], ["North", "12"], ["South", "9"]];
        for (int row = 0; row < cells.Length; row++)
        {
            for (int column = 0; column < cells[row].Length; column++)
            {
                table.Rows[row].Cells[column].EnsureTextBody().SetText(cells[row][column]);
            }
        }

        Slide untitled = deck.Slides.Add(deck.Layouts[^1]);
        untitled.Shapes.Shapes.Clear();
        _ = untitled.Shapes.Shapes.AddTextBox(Box(60, 60, 600, 100), "Questions?");
        _ = deck.Sections.Add("Results", opening);
        _ = deck.Sections.Add("Details", figures);
        return deck;
    }

    private static Rect2D Box(double left, double top, double width, double height)
    {
        return new Rect2D(Length.FromPoints(left), Length.FromPoints(top), Length.FromPoints(width), Length.FromPoints(height));
    }

    private static Slide AddSlide(Presentation deck, string title)
    {
        Slide slide = deck.Slides.Add(deck.Layouts.First(static layout => layout.LayoutType == SlideLayoutType.TitleOnly));
        slide.Shapes.Shapes.OfType<AutoShape>().First(static shape => shape.Placeholder is not null).EnsureTextBody().SetText(title);
        return slide;
    }
}
