// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Tests.Formats.Pptx.Charts;

namespace PowerSharp.Tests.Charts.Data;

[TestClass]
public sealed class StaleCacheTests
{
    [TestMethod]
    public void ADirectCellEditMarksOnlyTheReferencesThatCoverTheCell()
    {
        Chart chart = DataCharts.Small();

        chart.Data.GetWorkbook().Worksheets[0][1, 2].SetValue(30.0);

        Assert.IsFalse(chart.Series[0].Values.IsCacheStale);
        Assert.IsTrue(chart.Series[1].Values.IsCacheStale);
        Assert.IsFalse(chart.Series[1].Categories.IsCacheStale);
    }

    [TestMethod]
    public void ASaveWritesStaleCachesFromTheCells()
    {
        var sink = new CollectingDiagnosticsSink();
        Chart chart = DataCharts.Small(sink: sink);
        chart.Data.GetWorkbook().Worksheets[0][1, 1].SetValue(10.0);

        Chart reloaded = DataCharts.Reload(chart);

        Assert.AreEqual("North 10,2 / South 3,4", DataCharts.Values(reloaded));
        Assert.IsFalse(sink.Diagnostics.Any(static one => one.Code.ToString() == "PS1612"));
    }

    [TestMethod]
    public void ASaveThatDoesNotRefreshReportsEachStaleChartOnce()
    {
        Chart chart = DataCharts.Small();
        chart.Data.GetWorkbook().Worksheets[0][1, 1].SetValue(10.0);
        chart.Data.GetWorkbook().Worksheets[0][1, 2].SetValue(30.0);
        var sink = new CollectingDiagnosticsSink();

        byte[] saved = ChartDeck.Save(chart.Presentation!, new SaveOptions { Charts = new ChartSaveOptions { RefreshStaleCaches = false }, Diagnostics = new DiagnosticsOptions { Sink = sink } });

        Assert.AreEqual(1, sink.Diagnostics.Count(static one => one.Code.ToString() == "PS1612"));
        Chart reloaded = ChartDeck.FrameOf(Presentation.Load(new System.IO.MemoryStream(saved))).Chart;
        Assert.AreEqual("North 1,2 / South 3,4", DataCharts.Values(reloaded));
        Assert.AreEqual(10, reloaded.Data.GetWorkbook().Worksheets[0][1, 1].Value.Number);
    }

    [TestMethod]
    public void ASaveDoesNotReadAWorkbookThatNothingOpened()
    {
        Chart chart = DataCharts.Reload(DataCharts.Small());
        var sink = new CollectingDiagnosticsSink();

        _ = ChartDeck.Save(chart.Presentation!, new SaveOptions { Charts = new ChartSaveOptions { RefreshStaleCaches = false }, Diagnostics = new DiagnosticsOptions { Sink = sink } });

        Assert.IsFalse(sink.Diagnostics.Any(static one => one.Code.ToString() == "PS1612"));
    }
}
