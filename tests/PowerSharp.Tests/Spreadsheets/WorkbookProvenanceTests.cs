// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Shapes;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>Tests of what imported tables and charts remember of their source (T31.20.05, FR-IMP-007, SR-IMP-116).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class WorkbookProvenanceTests
{
    [TestMethod]
    [Requirement("FR-IMP-007")]
    [Requirement("SR-IMP-116")]
    public void TablesAndCharts_NameTheirSource_AfterASave()
    {
        byte[] file = DrawingPackages.OneChart(DrawingPackages.BarChart());
        using Workbook workbook = SheetPackages.Open(file);
        using var host = new ImportHost();
        _ = host.Table(workbook, "Data!A1:B3", new WorkbookTableImportOptions { RecordProvenance = true });
        _ = ChartImportTests.Import(host, workbook, new WorkbookChartImportOptions { RecordProvenance = true });
        _ = host.Table(workbook, "Data!A1:B3");
        byte[] saved = host.Save();

        XElement[] frames = [.. ImportHost.Part(saved, "ppt/slides/slide1.xml").Descendants().Where(static element => element.Name.LocalName == "graphicFrame")];
        int[] expected = [1, 1, 0];
        CollectionAssert.AreEqual(
            expected,
            frames.Select(static frame => frame.Elements().First(static element => element.Name.LocalName == "nvGraphicFramePr").Elements().Where(static element => element.Name.LocalName == "nvPr")
                .Elements().Count(static element => element.Name.LocalName == "custDataLst")).ToArray());

        // The tags, as the file has them.
        string hash = Convert.ToHexStringLower(SHA256.HashData(file));
        string version = WorkbookImporter.GetVersion();
        string[] parts = ImportHost.Names(saved, "ppt/tags/");
        Assert.HasCount(2, parts);
        string[] tags = [.. parts.Select(part => string.Join(' ', ImportHost.Part(saved, part).Elements().Select(static tag => tag.Attribute("name")!.Value + "=" + tag.Attribute("val")!.Value).Order(StringComparer.Ordinal)))
            .Order(StringComparer.Ordinal)];
        CollectionAssert.AreEqual(
            new[]
            {
                "PowerSharp.Import.Chart=Data!Chart 1 PowerSharp.Import.EmbeddedWorkbook=full PowerSharp.Import.ImporterVersion=" + version + " PowerSharp.Import.Kind=workbook PowerSharp.Import.Source=" + hash,
                "PowerSharp.Import.ImporterVersion=" + version + " PowerSharp.Import.Kind=workbook PowerSharp.Import.Range=Data!A1:B3 PowerSharp.Import.Source=" + hash,
            },
            tags);

        // And as the presentation has them after it was loaded.
        using var again = Presentation.Load(new MemoryStream(saved, writable: false));
        ImportProvenance?[] read = [.. again.Slides[0].Shapes.Shapes.Select(static shape => ProvenanceTags.TryRead(shape.CustomData, out ImportProvenance? found) ? found : null)];
        CollectionAssert.AreEqual(
            new[]
            {
                new ImportProvenance(ImportSourceKind.Workbook, hash, version, range: "Data!A1:B3"),
                new ImportProvenance(ImportSourceKind.Workbook, hash, version, chart: "Data!Chart 1"),
                null,
            },
            read);
    }

    [TestMethod]
    [Requirement("FR-IMP-449")]
    [Requirement("FR-IMP-461")]
    public void ADeckThatWasSavedAndLoaded_IsRefreshed()
    {
        using var host = new ImportHost();
        using (Workbook first = SheetPackages.Open(DrawingPackages.OneChart(DrawingPackages.BarChart(), DrawingPackages.Rows(10, 20, 30))))
        {
            _ = host.Table(first, "Data!A1:B3", new WorkbookTableImportOptions { RecordProvenance = true });
            _ = ChartImportTests.Import(host, first, new WorkbookChartImportOptions { RecordProvenance = true });
        }

        using var loaded = Presentation.Load(new MemoryStream(host.Save(), writable: false));
        using Workbook second = SheetPackages.Open(DrawingPackages.OneChart(DrawingPackages.BarChart(), DrawingPackages.Rows(77, 20, 30)));
        foreach (Shape shape in loaded.Slides[0].Shapes.Shapes.ToList())
        {
            Assert.HasCount(1, WorkbookImporter.Refresh(shape, second).Units);
        }

        using var output = new MemoryStream();
        loaded.Save(output, DocumentFormat.Pptx);
        using var again = Presentation.Load(new MemoryStream(output.ToArray(), writable: false));
        Assert.AreEqual("77", again.Slides[0].Shapes.Shapes.OfType<Table>().Single()[1, 1].TextBody!.GetPlainText());
        ChartFrame chart = again.Slides[0].Shapes.Shapes.OfType<ChartFrame>().Single();
        Assert.AreEqual(77, chart.Chart.Series[0].Values.GetValue(0, 0).Number);
        Assert.AreEqual(77, chart.Chart.Data.GetWorkbook().Worksheets[0][1, 1].Value.Number);
        Assert.IsTrue(ProvenanceTags.TryRead(chart.CustomData, out ImportProvenance? provenance));
        Assert.AreEqual(second.SourceHash, provenance.SourceSha256);
    }
}
