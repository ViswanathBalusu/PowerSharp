// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Xml.Linq;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Svg.Tests;

/// <summary>The deck export (T29.02.04, FR-SVG-003, FR-SVG-004, FR-SVG-006).</summary>
[TestClass]
public sealed class SvgDeckExporterTests
{
    [TestMethod]
    public void SaveAsSvg_WritesOneFilePerVisibleSlideInOrder()
    {
        using Presentation presentation = ExportDecks.Shapes(3);
        presentation.Slides[1].Hidden = true;
        var output = new MemoryExportOutput();

        SvgDeckExportResult result = presentation.SaveAsSvg(output);

        Assert.AreEqual("slide-1.svg,slide-3.svg", string.Join(",", result.Files));
        Assert.AreEqual(2, result.Summary.PageCount);
        Assert.AreEqual(result.Files.Sum(f => (long)Read(output, f).Length), result.Summary.BytesWritten);
        foreach (string file in result.Files)
        {
            _ = XDocument.Load(new MemoryStream(Read(output, file)));
        }
    }

    [TestMethod]
    public void SaveAsSvg_SelectionWithHiddenSlides_KeepsItsOrder()
    {
        using Presentation presentation = ExportDecks.Shapes(3);
        presentation.Slides[1].Hidden = true;
        var output = new MemoryExportOutput();
        var options = new SvgDeckOptions { Pages = ExportPageSelection.FromPositions(3, 2) with { IncludeHidden = true }, FileNamePattern = "pages/{0:D2}.svg" };

        SvgDeckExportResult result = presentation.SaveAsSvg(output, options);

        Assert.AreEqual("pages/03.svg,pages/02.svg", string.Join(",", result.Files));
    }

    [TestMethod]
    public void SaveAsSvg_AnyDegreeOfParallelism_WritesTheSameBytes()
    {
        using Presentation presentation = ExportDecks.Shapes(8);
        var one = new MemoryExportOutput();
        var four = new MemoryExportOutput();
        var progress = new List<ExportProgress>();
        var parallel = new SvgDeckOptions
        {
            Svg = new SvgExportOptions { Runtime = new ExportRuntimeOptions { MaxDegreeOfParallelism = 4, Progress = new Collect(progress) } },
        };

        SvgDeckExportResult first = presentation.SaveAsSvg(one);
        SvgDeckExportResult second = presentation.SaveAsSvg(four, parallel);

        CollectionAssert.AreEqual(first.Files.ToArray(), second.Files.ToArray());
        foreach (string file in first.Files)
        {
            CollectionAssert.AreEqual(Read(one, file), Read(four, file));
        }

        CollectionAssert.AreEqual(Enumerable.Range(1, 8).Select(i => new ExportProgress(i, 8, ExportProgress.WritePhase)).ToArray(), progress);
    }

    [TestMethod]
    public void SaveAsSvg_CancelledBetweenPages_LeavesOnlyWholeFiles()
    {
        using Presentation presentation = ExportDecks.Shapes(4);
        using var cancellation = new CancellationTokenSource();
        var output = new MemoryExportOutput();
        var options = new SvgDeckOptions
        {
            Svg = new SvgExportOptions { Runtime = new ExportRuntimeOptions { MaxDegreeOfParallelism = 2, Progress = new Collect([], cancellation.Cancel) } },
        };

        _ = Assert.Throws<OperationCanceledException>(() => presentation.SaveAsSvg(output, options, cancellation.Token));

        Assert.IsTrue(output.Exists("slide-1.svg"));
        Assert.IsFalse(output.Exists("slide-2.svg"));
        _ = XDocument.Load(new MemoryStream(Read(output, "slide-1.svg")));
    }

    [TestMethod]
    public void SaveAsSvg_NoPage_FailsWithPs2913()
    {
        using var presentation = Presentation.Create();

        SvgExportException error = Assert.ThrowsExactly<SvgExportException>(() => presentation.SaveAsSvg(new MemoryExportOutput()));

        Assert.AreEqual("PS2913", error.Code.ToString());
    }

    [TestMethod]
    public void SaveAsSvg_HandoutLayout_NumbersThePages()
    {
        using Presentation presentation = ExportDecks.Shapes(3);
        var output = new MemoryExportOutput();

        SvgDeckExportResult result = presentation.SaveAsSvg(output, new SvgDeckOptions { Layout = new HandoutPageLayout { Kind = HandoutKind.Two } });

        Assert.AreEqual("slide-1.svg,slide-2.svg", string.Join(",", result.Files));
        Assert.AreEqual("0 0 540 720", (string?)XDocument.Load(new MemoryStream(Read(output, "slide-2.svg"))).Root!.Attribute("viewBox"));
    }

    [TestMethod]
    public void SaveAsSvg_NotesLayout_WritesOneFileForEachSlide()
    {
        using Presentation presentation = ExportDecks.Shapes(2);
        var output = new MemoryExportOutput();

        SvgDeckExportResult result = presentation.SaveAsSvg(output, new SvgDeckOptions { Layout = new NotesPageLayout() });

        Assert.AreEqual("slide-1.svg,slide-2.svg", string.Join(",", result.Files));
        Assert.AreEqual("0 0 540 720", (string?)XDocument.Load(new MemoryStream(Read(output, "slide-1.svg"))).Root!.Attribute("viewBox"));
    }

    private static byte[] Read(MemoryExportOutput output, string path)
    {
        return output.Files[path].ToArray();
    }

    private sealed class Collect(List<ExportProgress> values, Action? then = null) : IProgress<ExportProgress>
    {
        public void Report(ExportProgress value)
        {
            values.Add(value);
            then?.Invoke();
        }
    }
}
