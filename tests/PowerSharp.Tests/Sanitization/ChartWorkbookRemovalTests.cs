// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Inspection;
using PowerSharp.Sanitization;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Charts.Data;
using PowerSharp.Tests.Formats.Pptx.Charts;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Sanitizing;

/// <summary>Tests of the removal of the workbooks of charts: what is only in the cells must not be in the file (FR-ENH-082).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-082")]
public sealed class ChartWorkbookRemovalTests
{
    private const string OnlyInCells = "Zugspitze";
    private const double OnlyInCellsNumber = 731946.25;

    [TestMethod]
    public void WhatIsOnlyInTheWorkbook_IsNotInTheSavedFile()
    {
        byte[] file = WithSecretCells();
        Assert.IsTrue(Contains(file, OnlyInCells), "The search finds the value while the workbook is there.");
        Assert.IsTrue(Contains(file, "731946.25"));
        using Presentation deck = ObjectDecks.Load(file);
        string values = DataCharts.Values(ChartOf(deck));
        string labels = DataCharts.Labels(ChartOf(deck));

        SanitizeResult result = deck.Sanitize(SanitizeCategory.EmbeddedObjects);
        byte[] saved = deck.Bytes(DocumentFormat.Pptx);
        using Presentation loaded = deck.SaveAndLoad(DocumentFormat.Pptx);

        Assert.IsFalse(Contains(saved, OnlyInCells));
        Assert.IsFalse(Contains(saved, "731946.25"));
        Assert.IsFalse(ObjectDecks.PartNames(saved).Any(static name => name.Contains("embeddings", StringComparison.Ordinal)));
        Assert.DoesNotContain("externalData", ChartDeck.Parts(saved, "ppt/charts/chart"));
        Assert.AreEqual(values, DataCharts.Values(ChartOf(loaded)));
        Assert.AreEqual(labels, DataCharts.Labels(ChartOf(loaded)));
        Assert.IsEmpty(result.NotRemoved);
        Assert.IsFalse(loaded.Inspect(InspectionOptions.Default).Findings.Any(static finding => finding.Category == InspectionCategory.EmbeddedObjects));
    }

    [TestMethod]
    public void TheApiSaysThatThereIsNoWorkbook()
    {
        using Presentation deck = ObjectDecks.Load(WithSecretCells());

        SanitizeRemoval removal = deck.Sanitize(SanitizeCategory.EmbeddedObjects).Removals.Single();
        using Presentation loaded = deck.SaveAndLoad(DocumentFormat.Pptx);

        StringAssert.Contains(removal.Note, "no longer be edited", StringComparison.Ordinal);
        Assert.AreEqual(ElementRef.Of(FrameOf(deck)).ToString(), removal.Refs.Single().ToString());
        foreach (ChartData data in new[] { ChartOf(deck).Data, ChartOf(loaded).Data })
        {
            Assert.IsFalse(data.HasWorkbook);
            Assert.AreEqual(ChartDataSourceKind.None, data.SourceKind);
            Assert.IsNull(data.WorkbookFormat);

            // What is built from the caches has only what the chart shows.
            Assert.IsFalse(data.GetWorkbook().Worksheets.Any(static sheet => sheet[9, 9].Value.Text == OnlyInCells));
            Assert.IsTrue(data.IsWorkbookRecovered);
        }
    }

    [TestMethod]
    public void ANewChart_LosesItsWorkbookToo_AndACellThatWasEditedIsShown()
    {
        Chart chart = DataCharts.Small();
        chart.Data.GetWorkbook().Worksheets[0][1, 1].SetValue(50.0);
        chart.Data.GetWorkbook().Worksheets[0][9, 9].SetValue(OnlyInCells);

        _ = chart.Presentation!.Sanitize(SanitizeCategory.EmbeddedObjects);
        byte[] saved = ChartDeck.Save(chart.Presentation!);

        Assert.IsFalse(Contains(saved, OnlyInCells));
        using Presentation loaded = ObjectDecks.Load(saved);
        Assert.AreEqual("North 50,2 / South 3,4", DataCharts.Values(ChartOf(loaded)));
    }

    [TestMethod]
    public void AnEditAfterTheRemoval_StartsFromWhatTheChartShows()
    {
        Chart chart = DataCharts.Small();
        _ = chart.Presentation!.Sanitize(SanitizeCategory.EmbeddedObjects);

        chart.Series[0].SetValues([9.0, 2.0]);

        Assert.AreEqual("North 9,2 / South 3,4", DataCharts.Values(chart));
        Assert.IsTrue(chart.Data.HasWorkbook);
    }

    [TestMethod]
    public void ALinkToAWorkbook_GoesWithTheExternalLinks_AndSoDoesItsNameInTheReferences()
    {
        Chart chart = DataCharts.Small();
        chart.Data.LinkExternalWorkbook(new Uri("file:///c:/data/zugspitze.xlsx"), new ExternalWorkbookLinkOptions { UpdateChartData = false, AutoUpdate = true });
        ChartReferences.SetFormula(chart.Series[0].Values, "'C:\\data\\[zugspitze.xlsx]Sheet1'!$B$2:$B$3");
        byte[] file = ChartDeck.Save(chart.Presentation!);
        Assert.IsTrue(Contains(file, "zugspitze"));
        using Presentation deck = ObjectDecks.Load(file);

        SanitizeResult embedded = deck.Sanitize(SanitizeCategory.EmbeddedObjects);
        Assert.IsEmpty(embedded.Removals);
        SanitizeResult result = deck.Sanitize(SanitizeCategory.ExternalLinks);
        byte[] saved = deck.Bytes(DocumentFormat.Pptx);
        using Presentation loaded = deck.SaveAndLoad(DocumentFormat.Pptx);

        Assert.IsFalse(Contains(saved, "zugspitze"));
        Assert.IsEmpty(result.NotRemoved);
        Assert.IsNotNull(result.Removals.Single().Note);
        Assert.IsEmpty(loaded.GetExternalResources());
        Assert.IsNull(ChartOf(loaded).Data.ExternalWorkbook);
        Assert.IsFalse(ChartOf(loaded).Data.AutoUpdate);
        Assert.AreEqual("North 1,2 / South 3,4", DataCharts.Values(ChartOf(loaded)));
    }

    [TestMethod]
    public void AnExtendedChart_KeepsItsValues()
    {
        Chart chart = DataCharts.New(ChartType.Waterfall);
        chart.Data.GetWorkbook().Worksheets[0][9, 9].SetValue(OnlyInCells);
        using Presentation deck = ObjectDecks.Load(ChartDeck.Save(chart.Presentation!));
        string values = DataCharts.Values(ChartOf(deck));

        _ = deck.Sanitize(SanitizeCategory.EmbeddedObjects);
        byte[] saved = ChartDeck.Save(deck);
        using Presentation loaded = ObjectDecks.Load(saved);

        Assert.IsFalse(Contains(saved, OnlyInCells));
        Assert.AreEqual(values, DataCharts.Values(ChartOf(loaded)));
        Assert.IsFalse(ChartOf(loaded).Data.HasWorkbook);
    }

    [TestMethod]
    public void AFailure_GivesTheWorkbookBack()
    {
        using Presentation deck = ObjectDecks.Load(WithSecretCells());
        using (var transaction = DeckTransaction.Begin(deck))
        {
            _ = deck.Sanitize(SanitizeCategory.EmbeddedObjects);
            Assert.IsFalse(ChartOf(deck).Data.HasWorkbook);
            transaction.Rollback();
        }

        Assert.IsTrue(ChartOf(deck).Data.HasWorkbook);
        Assert.AreEqual(OnlyInCells, ChartOf(deck).Data.GetWorkbook().Worksheets[0][9, 9].Value.Text);
    }

    [TestMethod]
    [DataRow("Sheet1!$A$1", "Sheet1!$A$1")]
    [DataRow("[a.xlsx]Sheet1!$A$1:$A$3", "Sheet1!$A$1:$A$3")]
    [DataRow("'C:\\x\\[a.xlsx]Sheet 1'!$A$1", "'Sheet 1'!$A$1")]
    [DataRow("('[a.xlsx]O''Hara'!$A$1,[a.xlsx]B!$A$2)", "('O''Hara'!$A$1,B!$A$2)")]
    [DataRow("'C:\\x\\a.xlsx'!Total", "Total")]
    [DataRow("[a.xlsx]!Total", "Total")]
    [DataRow("'O''Hara'!$A$1", "'O''Hara'!$A$1")]
    [DataRow("Table1[Column]", "Table1[Column]")]
    [DataRow("", "")]
    public void AReference_LosesTheNameOfAnotherWorkbook(string formula, string expected)
    {
        Assert.AreEqual(expected, WorkbookQualifiers.Remove(formula));
    }

    private static byte[] WithSecretCells()
    {
        Chart chart = DataCharts.Small();
        chart.Data.GetWorkbook().Worksheets[0][9, 9].SetValue(OnlyInCells);
        chart.Data.GetWorkbook().Worksheets[0][10, 9].SetValue(OnlyInCellsNumber);
        return ChartDeck.Save(chart.Presentation!);
    }

    private static ChartFrame FrameOf(Presentation deck)
    {
        return deck.Slides[0].Shapes.Descendants().OfType<ChartFrame>().Single();
    }

    private static Chart ChartOf(Presentation deck)
    {
        return FrameOf(deck).Chart;
    }

    // Looks into every part, and into the packages inside of parts.
    private static bool Contains(byte[] package, string text)
    {
        using var archive = new ZipArchive(new MemoryStream(package, writable: false), ZipArchiveMode.Read);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            using Stream stream = entry.Open();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            byte[] bytes = copy.ToArray();
            if (entry.FullName.Contains(text, StringComparison.OrdinalIgnoreCase)
                || Encoding.UTF8.GetString(bytes).Contains(text, StringComparison.OrdinalIgnoreCase)
                || Encoding.Unicode.GetString(bytes).Contains(text, StringComparison.OrdinalIgnoreCase)
                || (bytes.AsSpan().StartsWith("PK\u0003\u0004"u8) && Contains(bytes, text)))
            {
                return true;
            }
        }

        return false;
    }
}
