// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Tests.Agent.Charts;
using PowerSharp.Tests.Charts.Data;
using PowerSharp.Tests.Formats.Pptx.Charts;

#pragma warning disable CA1861

namespace PowerSharp.Tests.Charts.Binding;

[TestClass]
public sealed class ChartBinderTests
{
    private const string Csv = "q,South,East\nx,7,8\ny,9,10\nz,11,";

    [TestMethod]
    public void ARejectedCellChangesNothing()
    {
        Chart chart = DataCharts.Small();
        byte[] before = ChartDeck.Save(chart.Presentation!);
        ChartBindingResult result = chart.Data.Bind(ChartDataBinding.FromCsv("q,North\nx,1\ny,many"));
        Assert.IsFalse(result.IsApplied);
        Assert.AreEqual((3, 2), (result.RejectedCells[0].Row, result.RejectedCells[0].Column));
        Assert.IsEmpty(result.UpdatedSeries);
        CollectionAssert.AreEqual(before, ChartDeck.Save(chart.Presentation!));
    }

    [TestMethod]
    public void NamesMatchAndExtraSeriesGo()
    {
        Chart chart = DataCharts.Small();
        ChartSeries south = chart.Series[1];
        ChartBindingResult result = chart.Data.Bind(ChartDataBinding.FromCsv(Csv, new CsvBindingOptions { MatchSeriesBy = ChartBindingMatch.Name, RemoveExtraSeries = true }));
        Assert.IsTrue(result.IsApplied);
        Assert.AreSame(south, chart.Series[0]);
        CollectionAssert.AreEqual(new[] { "South", "East" }, chart.Series.Select(static series => series.GetEffectiveName()).ToArray());
        Assert.AreEqual(new ChartBoundSeries(0, "South"), result.UpdatedSeries.Single());
        Assert.AreEqual(new ChartBoundSeries(1, "East"), result.CreatedSeries.Single());
        Assert.AreEqual(3, chart.Data.Categories.Count);
        Assert.AreEqual(11, chart.Series[0].Values[2].Number);
        Assert.AreEqual(ChartValueKind.Blank, chart.Series[1].Values[2].Kind);
        Assert.AreEqual(chart.Data.GetDataRange(), result.DataRange);
        Assert.IsNotNull(result.DataRange);
    }

    [TestMethod]
    public void BindingTwiceGivesTheSameParts()
    {
        Chart chart = DataCharts.Small();
        var binding = ChartDataBinding.FromCsv(Csv);
        _ = chart.Data.Bind(binding);
        byte[] first = ChartDeck.Save(chart.Presentation!);
        ChartBindingResult again = chart.Data.Bind(binding);
        byte[] second = ChartDeck.Save(chart.Presentation!);
        Assert.IsEmpty(again.CreatedSeries);
        using var one = new System.IO.Compression.ZipArchive(new MemoryStream(first));
        using var two = new System.IO.Compression.ZipArchive(new MemoryStream(second));
        foreach (System.IO.Compression.ZipArchiveEntry entry in one.Entries.Where(static entry => entry.FullName.Contains("chart", System.StringComparison.Ordinal) || entry.FullName.Contains("embeddings", System.StringComparison.Ordinal)))
        {
            CollectionAssert.AreEqual(Bytes(entry), Bytes(two.GetEntry(entry.FullName)!), entry.FullName);
        }
    }

    [TestMethod]
    public void ScatterTakesNumbersAsXValuesAndReloads()
    {
        Chart chart = DataCharts.Small(ChartType.ScatterWithMarkers);
        _ = chart.Data.Bind(ChartDataBinding.FromCsv("x,North,South\n1.5,1,2\n2.5,3,4"));
        using Presentation deck = ChartOps.Load(ChartDeck.Save(chart.Presentation!));
        Chart read = ChartOps.ChartOf(deck);
        Assert.AreEqual(2.5, read.Series[0].XValues[1].Number);
        Assert.AreEqual(3, read.Series[0].Values[1].Number);
    }

    private static byte[] Bytes(System.IO.Compression.ZipArchiveEntry entry)
    {
        using Stream stream = entry.Open();
        var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
