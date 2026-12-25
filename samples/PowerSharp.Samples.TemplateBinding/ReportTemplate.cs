// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Samples.TemplateBinding;

/// <summary>The template of the sample. A person would draw it in a presentation program: every tag and every marker can be typed there.</summary>
internal static class ReportTemplate
{
    /// <summary>The data of the report.</summary>
    internal const string Data = """
        {
          "title": "Quarterly report",
          "date": "2026-10-01",
          "draft": false,
          "orders": [
            { "name": "Alpha", "amount": 1200.5 },
            { "name": "Beta", "amount": 310 }
          ],
          "regions": [
            { "name": "North", "notes": ["Two new shops", "One closed"] },
            { "name": "South", "notes": ["No change"] }
          ],
          "sales": {
            "categories": ["Q1", "Q2", "Q3"],
            "series": [{ "name": "2026", "values": [4, 5, 7] }]
          }
        }
        """;

    /// <summary>Makes the template.</summary>
    internal static byte[] Create()
    {
        using var deck = Presentation.Create();

        // Tags in a text, and a shape that is only there for a draft.
        Slide cover = AddSlide(deck);
        AddText(cover, 40, "{{title | upper}}", "{{date | date(\"d MMMM yyyy\")}}");
        AddText(cover, 200, "DRAFT").Name = "Stamp bind:if=draft";

        // A row for each order, and a chart.
        Slide orders = AddSlide(deck);
        Table table = orders.Shapes.Shapes.AddTable(2, 2, Box(40));
        table.SetText(0, 0, "Order");
        table.SetText(0, 1, "Amount");
        table.SetText(1, 0, "{{#each orders}}{{name}}");
        table.SetText(1, 1, "{{amount | number(\"#,##0.00\")}}{{/each}}");
        var numbers = new NewChartData(["a", "b"], [new NewChartSeries("Series", [1, 2])]);
        orders.Shapes.Shapes.AddChart(ChartType.ClusteredColumn, Box(200), numbers).Name = "Sales bind:sales";

        // A slide for each region: the marker is an empty text box, which goes away.
        Slide region = AddSlide(deck);
        AddText(region, 0, string.Empty).Name = "bind:each=regions";
        AddText(region, 40, "{{name}} ({{@index}})", "{{#each notes}}", "{{../name}}: note {{@index}}", "{{/each}}");
        return Save(deck);
    }

    /// <summary>The texts of the slides.</summary>
    internal static IEnumerable<string> Texts(Presentation deck)
    {
        foreach (Slide slide in deck.Slides)
        {
            IEnumerable<string> texts = slide.Shapes.Shapes.SelectMany(static shape => shape switch
            {
                AutoShape { TextBody: { } body } => body.Paragraphs.Select(TextOf),
                Table table => table.Rows.Select(static row => string.Join(" = ", row.Cells.Select(static cell => string.Concat(cell.TextBody!.Paragraphs.Select(TextOf))))),
                _ => [],
            });
            yield return string.Join("; ", texts);
        }
    }

    internal static byte[] Save(Presentation deck)
    {
        using var stream = new MemoryStream();
        deck.Save(stream, DocumentFormat.Pptx);
        return stream.ToArray();
    }

    private static string TextOf(RichText.Paragraph paragraph)
    {
        return string.Concat(paragraph.Items.OfType<RichText.Run>().Select(static run => run.Text));
    }

    private static Slide AddSlide(Presentation deck)
    {
        return deck.Slides.Add(deck.Layouts.First(static layout => layout.Name == "Blank"));
    }

    private static AutoShape AddText(Slide slide, double top, string first, params string[] others)
    {
        AutoShape box = slide.Shapes.Shapes.AddTextBox(Box(top), first);
        foreach (string text in others)
        {
            _ = box.TextBody!.AddParagraph(text);
        }

        return box;
    }

    private static Rect2D Box(double top)
    {
        return new Rect2D(Length.FromPoints(40), Length.FromPoints(top), Length.FromPoints(400), Length.FromPoints(140));
    }
}
