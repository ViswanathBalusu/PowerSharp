// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Pdf.Tests;

/// <summary>T27.20.01: pages are built ahead and written in order.</summary>
[TestClass]
public sealed class PdfExportPipelineTests
{
    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void SaveAsPdf_AnyDegreeOfParallelism_GivesTheSameBytesInPageOrder()
    {
        using Presentation deck = PipelineFixtures.UnevenDeck(12);
        byte[] sequential = Export(deck, 1);

        CollectionAssert.AreEqual(sequential, Export(deck, 2));
        CollectionAssert.AreEqual(sequential, Export(deck, 8));
        Assert.AreEqual(12, TestDeck.CountPages(sequential));
    }

    [TestMethod]
    public void SaveAsPdf_ProgressOfParallelExport_ReportsEveryPageInOrderAndTheEndOnce()
    {
        using Presentation deck = PipelineFixtures.UnevenDeck(8);
        var reports = new List<(string Phase, int Done)>();
        var runtime = new ExportRuntimeOptions { MaxDegreeOfParallelism = 4, Progress = new PipelineFixtures.OnProgress(report => reports.Add((report.Phase, report.PagesDone))) };

        using var output = new MemoryStream();
        _ = deck.SaveAsPdf(output, PipelineFixtures.Options(runtime));

        int[] eight = [.. Enumerable.Range(1, 8)];
        CollectionAssert.AreEqual(eight, reports.Where(static report => report.Phase == "scene").Select(static report => report.Done).ToArray());
        CollectionAssert.AreEqual(eight, reports.Where(static report => report.Phase == "write").Select(static report => report.Done).ToArray());
        Assert.AreEqual(1, reports.Count(static report => report.Phase == "fonts"));
        Assert.AreEqual(1, reports.Count(static report => report.Phase == "finish"));
    }

    [TestMethod]
    public async Task SaveAsPdfAsync_StreamThatIsAsynchronousOnly_GetsTheSameBytesInWritesOfAtMostOneMegabyte()
    {
        using Presentation deck = PipelineFixtures.UnevenDeck(6);
        var output = new PipelineFixtures.AsyncOnlyStream();

        _ = await deck.SaveAsPdfAsync(output, PipelineFixtures.Options(), TestContext.CancellationToken);

        CollectionAssert.AreEqual(Export(deck, 1), output.ToArray());
        Assert.IsLessThanOrEqualTo(1 << 20, output.LargestWrite);
        Assert.IsGreaterThanOrEqualTo(2, output.Writes);
    }

    [TestMethod]
    public void AsyncBridge_WritesAboveTheLimit_HandsThemOnBeforeTheNextStep()
    {
        var output = new PipelineFixtures.AsyncOnlyStream();
        using var bridge = new PdfAsyncBridgeStream(output, TestContext.CancellationToken);
        byte[] half = new byte[PdfAsyncBridgeStream.Limit / 2 + 1];

        bridge.Write(half);
        Assert.AreEqual(0, output.Writes);
        bridge.Write(half);
        Assert.AreEqual(1, output.Writes);
        Assert.AreEqual(half.Length, output.ToArray().Length);
    }

    [TestMethod]
    public async Task SaveAsPdf_SameDeckOnSeveralThreads_GivesTheSameBytes()
    {
        using Presentation deck = PipelineFixtures.UnevenDeck(6);
        byte[] expected = Export(deck, 1);

        byte[][] results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => Export(deck, 2), TestContext.CancellationToken)));

        foreach (byte[] result in results)
        {
            CollectionAssert.AreEqual(expected, result);
        }
    }

    private static byte[] Export(Presentation deck, int degree)
    {
        using var output = new MemoryStream();
        _ = deck.SaveAsPdf(output, PipelineFixtures.Options(new ExportRuntimeOptions { MaxDegreeOfParallelism = degree }));
        return output.ToArray();
    }
}
