// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet;
using PowerSharp.Tests.Formats.Pptx.Charts;

namespace PowerSharp.Tests.Charts.Data;

[TestClass]
public sealed class WorkbookReplacementTests
{
    private static byte[] WorkbookOf(Chart chart)
    {
        using var bytes = new MemoryStream();
        chart.Data.CopyWorkbookTo(bytes);
        return bytes.ToArray();
    }

    private static byte[] Other()
    {
        Chart other = DataCharts.Small();
        other.Data.GetWorkbook().Worksheets[0][1, 1].SetValue(99.0);
        return WorkbookOf(other);
    }

    [TestMethod]
    public void ReplaceTakesTheNewCellsIntoTheCachesAndTheFile()
    {
        Chart chart = DataCharts.Reload(DataCharts.Small());
        byte[] other = Other();

        chart.Data.ReplaceWorkbook(new MemoryStream(other));
        Chart reloaded = DataCharts.Reload(chart);

        Assert.AreEqual("North 99,2 / South 3,4", DataCharts.Values(reloaded));
        CollectionAssert.AreEqual(other, WorkbookOf(reloaded));
    }

    [TestMethod]
    public void ReplaceWithoutRefreshKeepsTheCachesAndMarksThemStale()
    {
        Chart chart = DataCharts.Small();

        chart.Data.ReplaceWorkbook(new MemoryStream(Other()), refreshCaches: false);

        Assert.AreEqual("North 1,2 / South 3,4", DataCharts.Values(chart));
        Assert.IsTrue(chart.Series[0].Values.IsCacheStale);
    }

    [TestMethod]
    public void UndoBringsTheOldWorkbookBack()
    {
        Chart chart = DataCharts.Small();
        chart.Data.ReplaceWorkbook(new MemoryStream(Other()));

        chart.Presentation!.History!.Undo();

        Assert.AreEqual("North 1,2 / South 3,4", DataCharts.Values(chart));
        Assert.AreEqual(1, chart.Data.GetWorkbook().Worksheets[0][1, 1].Value.Number);
    }

    [TestMethod]
    public void WhatIsNoWorkbookIsRefusedAndNothingChanges()
    {
        Chart chart = DataCharts.Small();

        _ = Assert.ThrowsExactly<UnsupportedFormatException>(() => chart.Data.ReplaceWorkbook(new MemoryStream([1, 2, 3])));

        Assert.AreEqual(1, chart.Data.GetWorkbook().Worksheets[0][1, 1].Value.Number);
    }

    [TestMethod]
    public void AnEmbeddedWorkbookIsCopiedByteForByte()
    {
        Chart chart = DataCharts.Reload(DataCharts.Small());
        byte[] saved = ChartDeck.Save(chart.Presentation!);
        string name = ChartDeck.Parts(saved, "ppt/embeddings/");

        CollectionAssert.AreEqual(ChartDeck.Bytes(saved, "ppt/embeddings/" + name), WorkbookOf(chart));
    }

    [TestMethod]
    public void TheArgumentsAreChecked()
    {
        Chart chart = DataCharts.Small();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => chart.Data.ReplaceWorkbook(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => chart.Data.CopyWorkbookTo(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => chart.Data.LinkExternalWorkbook(null!));
    }
}
