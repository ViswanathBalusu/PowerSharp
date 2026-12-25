// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Importing;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Spreadsheets;

namespace PowerSharp.Tests.Importing.Operations;

/// <summary>Tests of <c>refreshImported</c> and <c>mergeTextBoxes</c> (T31.28.04, FR-IMP-474, FR-IMP-475).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RefreshAndMergeOperationTests
{
    private static ImportSourceJson Source(double first, string type = "application/octet-stream")
    {
        byte[] file = type == "text/csv" ? "a,b"u8.ToArray() : DrawingPackages.OneChart(DrawingPackages.BarChart(), DrawingPackages.Rows(first, 20, 30));
        return new ImportSourceJson { DataUri = "data:" + type + ";base64," + Convert.ToBase64String(file) };
    }

    private static Workbook Book(double first)
    {
        return SheetPackages.Open(DrawingPackages.OneChart(DrawingPackages.BarChart(), DrawingPackages.Rows(first, 20, 30)));
    }

    private static AutoShape Box(ImportHost host, string text, double left, double top)
    {
        AutoShape box = host.Shapes.AddTextBox(new Rect2D(Length.FromPoints(left), Length.FromPoints(top), Length.FromPoints(100), Length.FromPoints(20)));
        box.EnsureTextBody().SetText(text);
        return box;
    }

    private static string Ref(object node)
    {
        return ElementRef.Of(node).ToString();
    }

    private static string Codes(ApplyResult result)
    {
        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        return string.Join(" | ", result.Errors.Select(static error => error.Code + " " + error.JsonPointer));
    }

    [TestMethod]
    [Requirement("FR-IMP-474")]
    public void Refresh_UpdatesTablesAndCharts()
    {
        using var host = new ImportHost();
        Table table;
        ChartFrame chart;
        using (Workbook workbook = Book(10))
        {
            table = host.Table(workbook, "Data!A1:B3", new WorkbookTableImportOptions { RecordProvenance = true });
            chart = ChartImportTests.Import(host, workbook, new WorkbookChartImportOptions { RecordProvenance = true }).Chart;
        }

        ApplyResult result = host.Presentation.Apply(
        [
            new RefreshImportedOperation { Target = Ref(table), Source = Source(77) },
            new RefreshImportedOperation { Target = Ref(chart), Source = Source(77) },
        ]);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join(" | ", result.Errors));
        Assert.AreEqual("77", table[1, 1].TextBody!.GetPlainText());
        Assert.AreEqual(77, chart.Chart.Series[0].Values.GetValue(0, 0).Number);
        Assert.AreEqual(ElementRef.Of(table), result.Operations[0].Changed.Single());
        Assert.AreEqual("chart:Data!Chart 1", result.Operations[1].Data!.Value.GetProperty("units")[0].GetProperty("unit").GetString());
    }

    [TestMethod]
    [Requirement("FR-IMP-474")]
    public void Refresh_NeedsProvenanceOfTheSameKind()
    {
        using var host = new ImportHost();
        using Workbook workbook = Book(10);
        Table plain = host.Table(workbook, "Data!A1:B3");
        Table table = host.Table(workbook, "Data!A1:B3", new WorkbookTableImportOptions { RecordProvenance = true });
        AutoShape box = Box(host, "x", 0, 0);

        Assert.AreEqual("PSA3114 /ops/0/target", Codes(host.Presentation.Apply([new RefreshImportedOperation { Target = Ref(plain), Source = Source(1) }])));
        Assert.AreEqual("PSA3114 /ops/0/target", Codes(host.Presentation.Apply([new RefreshImportedOperation { Target = Ref(box), Source = Source(1) }])));
        Assert.AreEqual("PSA3114 /ops/0/target", Codes(host.Presentation.Apply([new RefreshImportedOperation { Target = Ref(table), Source = Source(1, "text/csv") }])));
    }

    [TestMethod]
    [Requirement("FR-IMP-448")]
    [Requirement("FR-IMP-474")]
    public void Refresh_ToARangeThatIsTooLarge_IsRejected()
    {
        using var host = new ImportHost();
        using Workbook workbook = SheetPackages.Open(SheetPackages.File(TableRefreshTests.LastCell, "<definedName name=\"Area\">Data!$A$1:$B$2</definedName>"));
        Table table = host.Table(workbook, "Area", new WorkbookTableImportOptions { RecordProvenance = true });
        byte[] huge = SheetPackages.File(TableRefreshTests.LastCell, "<definedName name=\"Area\">Data!$A$1:$XFD$1048576</definedName>");
        var source = new ImportSourceJson { DataUri = "data:application/octet-stream;base64," + Convert.ToBase64String(huge) };

        Assert.AreEqual("PSA3108 /ops/0/target", Codes(host.Presentation.Apply([new RefreshImportedOperation { Target = Ref(table), Source = source }])));
        Assert.HasCount(2, table.Rows);
    }

    [TestMethod]
    [Requirement("FR-IMP-475")]
    [DataRow(TextBoxOrder.Reading, "one|two|three")]
    [DataRow(TextBoxOrder.Given, "three|one|two")]
    public void Merge_JoinsTheTextsInTheirOrder(TextBoxOrder order, string expected)
    {
        using var host = new ImportHost();
        AutoShape two = Box(host, "two", 20, 50);
        AutoShape three = Box(host, "three", 10, 90);
        AutoShape one = Box(host, "one", 30, 10);
        two.TextBody!.Paragraphs[0].Runs.First().Properties.Bold = true;
        AutoShape first = order == TextBoxOrder.Reading ? one : three;

        ApplyResult result = host.Presentation.Apply([new MergeTextBoxesOperation { Targets = [Ref(three), Ref(one), Ref(two)], Order = order }]);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join(" | ", result.Errors));
        Assert.AreSame(first, host.Shapes.Single());
        Assert.AreEqual(expected, first.TextBody!.GetPlainText(new PlainTextOptions { ParagraphSeparator = "|" }));
        Assert.IsTrue(first.TextBody.Paragraphs.Single(static paragraph => paragraph.Runs.First().Text == "two").Runs.First().Properties.Bold);
        ShapeFrame frame = first.GetEffectiveFrame().Value;
        Assert.AreEqual((10d, 10d, 120d, 100d), (frame.X.ToPoints(), frame.Y.ToPoints(), frame.Width.ToPoints(), frame.Height.ToPoints()));
        Assert.HasCount(2, result.Operations[0].Deleted);
    }

    [TestMethod]
    [Requirement("FR-IMP-475")]
    public void Merge_TakesOnlyTextBoxesOfOnePlace()
    {
        using var host = new ImportHost();
        Slide other = host.Presentation.Slides.Add(host.Presentation.Slides[0].Layout!);
        AutoShape a = Box(host, "a", 0, 0);
        AutoShape shape = host.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.Zero, Length.Zero, Length.FromPoints(10), Length.FromPoints(10)));
        AutoShape far = other.Shapes.Shapes.AddTextBox(new Rect2D(Length.Zero, Length.Zero, Length.FromPoints(10), Length.FromPoints(10)));

        Assert.AreEqual("PSA3112 /ops/0/targets/1", Codes(Merge(a, shape)));
        Assert.AreEqual("PSA3112 /ops/0/targets/1", Codes(Merge(a, far)));
        Assert.AreEqual("PSA3112 /ops/0/targets/1", Codes(Merge(a, a)));
        Assert.AreEqual("PSA3806 /ops/0/targets", Codes(Merge(a)));

        ApplyResult Merge(params AutoShape[] shapes)
        {
            return host.Presentation.Apply([new MergeTextBoxesOperation { Targets = [.. shapes.Select(Ref)] }]);
        }
    }
}
