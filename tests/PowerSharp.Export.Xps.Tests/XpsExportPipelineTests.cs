// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Xps.Tests;

/// <summary>The page pipeline (T28.02.03, FR-XPS-004 to FR-XPS-008).</summary>
[TestClass]
public sealed class XpsExportPipelineTests
{
    private static readonly XpsExportOptions s_plain = new() { DocumentOutline = false, Thumbnail = null };

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Export_AnyDegreeOfParallelism_WritesTheSameBytes(bool reuse)
    {
        using Presentation presentation = XpsTestPackage.Deck(8);
        XpsExportOptions options = s_plain with { ReuseSharedContent = reuse };

        byte[] one = Export(presentation, options);
        byte[] four = Export(presentation, options with { Runtime = new ExportRuntimeOptions { MaxDegreeOfParallelism = 4 } });

        Assert.AreEqual(8, XpsTestPackage.Check(one));
        CollectionAssert.AreEqual(one, four);
    }

    [TestMethod]
    public void Export_HiddenSlides_AreLeftOutUnlessSelected()
    {
        using Presentation presentation = XpsTestPackage.Deck(3);
        presentation.Slides[1].Hidden = true;

        Assert.AreEqual(2, XpsTestPackage.Check(Export(presentation, s_plain)));
        Assert.AreEqual(3, XpsTestPackage.Check(Export(presentation, s_plain with { Pages = ExportPageSelection.All with { IncludeHidden = true } })));
        Assert.AreEqual(1, XpsTestPackage.Check(Export(presentation, s_plain with { Pages = ExportPageSelection.FromPositions(3, 2) })));
    }

    [TestMethod]
    public void Export_SlideFrame_IsDrawn()
    {
        using Presentation presentation = XpsTestPackage.Deck(1);
        XpsExportOptions framed = s_plain with { SlideFrame = new SlideFrameStyle(new ColorF(1, 0, 0, 1), 4) };

        string page = Encoding.UTF8.GetString(XpsTestPackage.Read(Export(presentation, framed))["Documents/1/Pages/1.fpage"]);

        Assert.IsTrue(page.Contains("#ff0000", StringComparison.OrdinalIgnoreCase), page);
    }

    [TestMethod]
    public void Export_NoPage_FailsWithPs2801()
    {
        using var presentation = Presentation.Create();
        using var output = new MemoryStream();

        XpsExportException error = Assert.ThrowsExactly<XpsExportException>(() => presentation.SaveAsXps(output));

        Assert.AreEqual("PS2801", error.Code.ToString());
        Assert.AreEqual(0L, output.Length);
    }

    [TestMethod]
    public void Export_Cancelled_LeavesNoFile()
    {
        using Presentation presentation = XpsTestPackage.Deck(4);
        using var cancellation = new CancellationTokenSource();
        using var folder = new TempFolder();
        XpsExportOptions options = s_plain with { Runtime = new ExportRuntimeOptions { MaxDegreeOfParallelism = 2, Progress = new Cancel(cancellation) } };

        _ = Assert.Throws<OperationCanceledException>(() => presentation.SaveAsXps(Path.Combine(folder.Path, "deck.xps"), options, cancellation.Token));

        Assert.AreEqual(0, Directory.GetFileSystemEntries(folder.Path).Length);
    }

    [TestMethod]
    public void Export_NotesAndHandoutLayouts_WriteTheirPages()
    {
        using Presentation presentation = XpsTestPackage.Deck(3);

        Assert.AreEqual(3, XpsTestPackage.Check(Export(presentation, s_plain with { Layout = new PowerSharp.Rendering.NotesPageLayout() })));
        Assert.AreEqual(1, XpsTestPackage.Check(Export(presentation, s_plain with { Layout = new PowerSharp.Rendering.HandoutPageLayout() })));
    }

    private static byte[] Export(Presentation presentation, XpsExportOptions options)
    {
        using var output = new MemoryStream();
        _ = presentation.SaveAsXps(output, options);
        return output.ToArray();
    }

    private sealed class Cancel(CancellationTokenSource source) : IProgress<ExportProgress>
    {
        public void Report(ExportProgress value)
        {
            source.Cancel();
        }
    }
}
