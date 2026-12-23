// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Pdf.Tests;

/// <summary>T27.20.03: the spans and instruments. The source and the meter are of the process, so these tests run alone.</summary>
[TestClass]
[DoNotParallelize]
public sealed class PdfTelemetryTests
{
    [TestMethod]
    public void SaveAsPdf_WithListeners_EmitsOneSpanPerPageAndTheInstruments()
    {
        using Presentation deck = PipelineFixtures.IslandDeck(3);
        var activities = new ConcurrentQueue<Activity>();
        using var activityListener = new ActivityListener
        {
            ShouldListenTo = static source => source.Name == "PowerSharp",
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activities.Enqueue,
        };
        ActivitySource.AddActivityListener(activityListener);
        var measured = new ConcurrentDictionary<string, long>();
        using var meterListener = new MeterListener
        {
            InstrumentPublished = static (instrument, listener) =>
            {
                if (instrument.Meter.Name == "PowerSharp")
                {
                    listener.EnableMeasurementEvents(instrument);
                }
            },
        };
        meterListener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
        {
            if (tags.ToArray().Any(static tag => tag.Key == PowerSharpTelemetry.TagNames.Format && (string?)tag.Value == "pdf"))
            {
                _ = measured.AddOrUpdate(instrument.Name, value, (_, sum) => sum + value);
            }
        });
        meterListener.Start();

        using var output = new MemoryStream();
        PdfExportResult result = deck.SaveAsPdf(output, PipelineFixtures.Options());

        List<Activity> pages = [.. activities.Where(static activity => activity.OperationName == "powersharp.export.page" && (string?)activity.GetTagItem("powersharp.format") == "pdf")];
        Assert.AreEqual("0,1,2", string.Join(',', pages.Select(static activity => (int)activity.GetTagItem("powersharp.page_index")!)));
        int islands = pages.Sum(static activity => (int)activity.GetTagItem("powersharp.islands")!);
        Assert.IsGreaterThanOrEqualTo(3, islands);
        Assert.AreEqual(output.Length, measured["powersharp.io.bytes_written"]);
        Assert.AreEqual(3, measured["powersharp.export.pages"]);
        Assert.AreEqual(islands, measured["powersharp.export.raster_islands"]);
        Assert.AreEqual(result.Statistics.FontsSubset + result.Statistics.FontsFull, measured["powersharp.export.fonts_embedded"]);
        Assert.IsGreaterThanOrEqualTo(1, result.Statistics.FontsSubset);
    }
}
