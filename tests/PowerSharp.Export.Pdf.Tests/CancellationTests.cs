// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Pdf.Tests;

/// <summary>T27.20.02: cancellation and cleanup.</summary>
[TestClass]
public sealed class CancellationTests
{
    [TestMethod]
    [DataRow("write", 1)]
    [DataRow("write", 2)]
    [DataRow("fonts", 3)]
    public void SaveAsPdf_CancelledAtAStep_ThrowsAndLeavesTheStreamOpen(string phase, int done)
    {
        using Presentation deck = TestDeck.Create(3);
        using var cancel = new CancellationTokenSource();
        var reports = new List<string>();
        ExportRuntimeOptions runtime = Cancel(cancel, report => report.Phase == phase && report.PagesDone == done, reports);
        using var output = new MemoryStream();

        Assert.ThrowsExactly<OperationCanceledException>(() => deck.SaveAsPdf(output, PipelineFixtures.Options(runtime), cancel.Token), phase);

        Assert.IsTrue(output.CanWrite);
        Assert.IsFalse(reports.Contains("finish"));
        Assert.AreEqual(phase == "fonts" ? 3 : done, reports.Count(static report => report == "write"));
    }

    [TestMethod]
    [DataRow("write")]
    [DataRow("fonts")]
    public void SaveAsPdfToPath_Cancelled_LeavesNoFile(string phase)
    {
        using Presentation deck = TestDeck.Create(3);
        using var cancel = new CancellationTokenSource();
        string directory = Directory.CreateTempSubdirectory("pdfcancel").FullName;
        try
        {
            ExportRuntimeOptions runtime = Cancel(cancel, report => report.Phase == phase, []);
            Assert.Throws<OperationCanceledException>(() => deck.SaveAsPdf(Path.Combine(directory, "deck.pdf"), PipelineFixtures.Options(runtime), cancel.Token));
            Assert.AreEqual(0, Directory.GetFiles(directory).Length);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    public void SaveAsPdfToPath_CancelledWhileAnIslandIsDrawn_LeavesNoFile()
    {
        using Presentation deck = PipelineFixtures.IslandDeck(2);
        using var cancel = new CancellationTokenSource();
        var sink = new CancelOnIsland(cancel);
        string directory = Directory.CreateTempSubdirectory("pdfcancel").FullName;
        try
        {
            Assert.Throws<OperationCanceledException>(
                () => deck.SaveAsPdf(Path.Combine(directory, "deck.pdf"), PipelineFixtures.Options(new ExportRuntimeOptions { Diagnostics = sink }), cancel.Token));
            Assert.IsTrue(sink.Seen, "No diagnostic of a raster island was reported.");
            Assert.AreEqual(0, Directory.GetFiles(directory).Length);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static ExportRuntimeOptions Cancel(CancellationTokenSource cancel, Func<ExportProgress, bool> at, List<string> reports)
    {
        return new ExportRuntimeOptions
        {
            Progress = new PipelineFixtures.OnProgress(report =>
            {
                reports.Add(report.Phase);
                if (at(report))
                {
                    cancel.Cancel();
                }
            }),
        };
    }

    // The planner reports what it draws as pixels right before the writer draws it.
    private sealed class CancelOnIsland(CancellationTokenSource cancel) : IDiagnosticsSink
    {
        public bool Seen { get; private set; }

        public DiagnosticAction Report(Diagnostic diagnostic)
        {
            if (diagnostic.Message.Contains("raster", StringComparison.OrdinalIgnoreCase))
            {
                Seen = true;
                cancel.Cancel();
            }

            return DiagnosticAction.Continue;
        }
    }
}
