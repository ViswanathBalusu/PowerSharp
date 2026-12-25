// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Binding;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;
using PowerSharp.Tests.Binding.Fixtures;
using PowerSharp.Tests.Charts.Data;

namespace PowerSharp.Tests.Binding;

/// <summary>Data for charts (T40.08.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-045")]
public sealed class ChartBinderTests
{
    private static readonly Fill s_red = new SolidFill(ColorSpec.FromSrgb(200, 0, 0));
    private static readonly Fill s_blue = new SolidFill(ColorSpec.FromSrgb(0, 0, 200));

    // North 1, 2 in red and South 3, 4 in blue, for a and b.
    private static (Presentation Deck, Chart Chart) Deck()
    {
        Chart chart = DataCharts.Small();
        chart.Series[0].Format.Fill = s_red;
        chart.Series[1].Format.Fill = s_blue;
        Presentation deck = chart.Presentation!;
        deck.Slides[0].Shapes.Shapes.Single().Name = "Sales bind:sales";
        return (deck, chart);
    }

    private static string Cells(Chart chart, int rows, int columns)
    {
        Worksheet sheet = chart.Data.GetWorkbook().Worksheets[0];
        return string.Join(" ; ", Enumerable.Range(0, rows).Select(row => string.Join('|', Enumerable.Range(0, columns).Select(column =>
        {
            CellValue value = sheet[row, column].Value;
            return value.Kind == CellValueKind.Number ? value.Number.ToString(CultureInfo.InvariantCulture) : value.Text;
        }))));
    }

    private static string Fills(Chart chart)
    {
        return string.Concat(chart.Series.Select(static series => Equals(series.Format.Fill, s_red) ? 'r' : Equals(series.Format.Fill, s_blue) ? 'b' : '-'));
    }

    [TestMethod]
    [DataRow("""{ "categories": [ "x", "y" ], "series": [ { "name": "A", "values": [ 5, 6 ] }, { "name": "B", "values": [ 7, 8 ] } ] }""", "A 5,6 / B 7,8", "rb", 3, 3, "Column1|A|B ; x|5|7 ; y|6|8")]
    [DataRow("""{ "categories": [ "x", "y", "z" ], "series": [ { "name": "A", "values": [ 1, 2, 3 ] }, { "name": "B", "values": [ 4, 5, 6 ] }, { "name": "C", "values": [ 7, 8, 9 ] } ] }""", "A 1,2,3 / B 4,5,6 / C 7,8,9", "rbb", 4, 4, "Column1|A|B|C ; x|1|4|7 ; y|2|5|8 ; z|3|6|9")]
    [DataRow("""{ "categories": [ "x" ], "series": [ { "name": "A", "values": [ 1.5 ] } ] }""", "A 1.5", "r", 2, 2, "Column1|A ; x|1.5")]
    public void TheData_ResizesTheChartAndKeepsTheLookOfItsSeries(string data, string values, string fills, int rows, int columns, string cells)
    {
        (Presentation deck, Chart chart) = Deck();
        using (deck)
        {
            _ = BindingDecks.Bind(deck, "{ \"sales\": " + data + " }");

            Assert.AreEqual(values, DataCharts.Values(chart));
            Assert.AreEqual(fills, Fills(chart));
            Assert.AreEqual(cells, Cells(chart, rows, columns));
            Assert.AreEqual("Sales", deck.Slides[0].Shapes.Shapes.Single().Name);

            // The caches and the workbook of the file say the same.
            using var reloaded = Presentation.Load(BindingDecks.Save(deck));
            Chart read = reloaded.Slides[0].Shapes.Shapes.OfType<ChartFrame>().Single().Chart;
            Assert.AreEqual(values, DataCharts.Values(read));
            Assert.AreEqual(fills, Fills(read));
            Assert.AreEqual(cells, Cells(read, rows, columns));
        }
    }

    [TestMethod]
    public void MissingValuesAndNames_AreGaps()
    {
        (Presentation deck, Chart chart) = Deck();
        using (deck)
        {
            _ = BindingDecks.Bind(deck, """{ "sales": { "categories": [ "x", null, 3 ], "series": [ { "values": [ 1, null ] } ] } }""");

            Assert.AreEqual("Series 1", chart.Series.Single().Name.PlainText);
            Assert.AreEqual(1, chart.Data.GetWorkbook().Worksheets[0][1, 1].Value.Number);
            Assert.AreEqual(CellValueKind.Empty, chart.Data.GetWorkbook().Worksheets[0][2, 1].Value.Kind);
            Assert.AreEqual(CellValueKind.Empty, chart.Data.GetWorkbook().Worksheets[0][3, 1].Value.Kind);
        }
    }

    [TestMethod]
    [DataRow("5")]
    [DataRow("[]")]
    [DataRow("{}")]
    [DataRow("""{ "categories": [], "series": [ { "values": [] } ] }""")]
    [DataRow("""{ "categories": [ "a" ], "series": [] }""")]
    [DataRow("""{ "categories": [ {} ], "series": [ { "values": [ 1 ] } ] }""")]
    [DataRow("""{ "categories": [ "a" ], "series": [ 1 ] }""")]
    [DataRow("""{ "categories": [ "a" ], "series": [ { "name": 1, "values": [ 1 ] } ] }""")]
    [DataRow("""{ "categories": [ "a" ], "series": [ { "values": [ 1, 2 ] } ] }""")]
    [DataRow("""{ "categories": [ "a" ], "series": [ { "values": [ "1" ] } ] }""")]
    public void OtherData_IsAnError(string data)
    {
        (Presentation deck, Chart _) = Deck();
        using (deck)
        {
            Assert.AreEqual("PSA4003", BindingDecks.Fail(deck, "{ \"sales\": " + data + " }").Single().Code);
        }
    }

    [TestMethod]
    public void WithoutData_ThePolicyDecides()
    {
        (Presentation deck, Chart chart) = Deck();
        using (deck)
        {
            Assert.AreEqual("sales", BindingDecks.Bind(deck, "{}").UnresolvedPaths.Single().Path);
            Assert.AreEqual("North 1,2 / South 3,4", DataCharts.Values(chart));

            _ = BindingDecks.Bind(deck, "{}", new BindOptions { Unresolved = UnresolvedPolicy.Blank });
            Assert.IsEmpty(deck.Slides[0].Shapes.Shapes);
        }
    }
}
