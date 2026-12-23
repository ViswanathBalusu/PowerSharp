// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Pdf.Tests.Budgets;

/// <summary>
/// T27.20.04: NFR-PDF-002 and NFR-PDF-010. The bytes in use are those of the process, so the tests run alone; they do not measure time.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class StreamingBudgetTests
{
    private const int Slides = 500;

    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void SaveAsPdf_500Slides_StaysUnderTheMemoryBudgetAndKeepsUnder2KBPerPage()
    {
        using Presentation deck = TestDeck.Create(Slides);

        // A first export reads what the loaded deck keeps of its own slides afterwards, which is not the export's.
        deck.SaveAsPdf(Stream.Null);
        var live = new Dictionary<int, long>();
        var runtime = new ExportRuntimeOptions
        {
            Progress = new PipelineFixtures.OnProgress(report =>
            {
                if (report.Phase is "write" && report.PagesDone % 50 == 0)
                {
                    live[report.PagesDone] = GC.GetTotalMemory(forceFullCollection: true);
                }
            }),
        };
        long before = GC.GetTotalMemory(forceFullCollection: true);
        long allocated = GC.GetTotalAllocatedBytes();

        deck.SaveAsPdf(Stream.Null, new PdfExportOptions { Runtime = runtime });

        long perPage = (live[Slides] - live[100]) / (Slides - 100);
        long peak = 0;
        foreach (long bytes in live.Values)
        {
            peak = Math.Max(peak, bytes - before);
        }

        TestContext.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"Peak {peak / 1024} KB above the loaded deck, {perPage} bytes kept per page, {(GC.GetTotalAllocatedBytes() - allocated) / Slides / 1024} KB allocated per page."));
        Assert.IsLessThan(64L << 20, peak);
        Assert.IsLessThan(2048, perPage);
    }

    [TestMethod]
    public void SaveAsPdf_Sequential_TheFirstPageReachesTheOutputBeforeTheSecondIsBuilt()
    {
        using Presentation deck = TestDeck.Create(2);
        using var output = new MemoryStream();
        long atSecondScene = 0;
        var runtime = new ExportRuntimeOptions
        {
            Progress = new PipelineFixtures.OnProgress(report =>
            {
                if (report is { Phase: "scene", PagesDone: 2 })
                {
                    atSecondScene = output.Length;
                }
            }),
        };

        _ = deck.SaveAsPdf(output, PipelineFixtures.Options(runtime));

        string head = TestDeck.ExportedPdfText(output.ToArray()[..(int)atSecondScene]);
        Assert.StartsWith("%PDF-", head);
        Assert.Contains("endstream", head);
    }
}
