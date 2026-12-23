// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Svg.Tests.Emf;

/// <summary>The entry points of the EMF export (spec 29 section 3.4).</summary>
[TestClass]
public sealed class EmfExportTests
{
    [TestMethod]
    public void Slide_GivesAFileWithItsTitleAndASummary()
    {
        using Presentation presentation = ExportDecks.Shapes(1);
        using var output = new MemoryStream();
        EmfExportResult result = presentation.Slides[0].SaveAsEmf(output, EmfExportOptions.Default with { Description = "Sales" });
        var file = new EmfFile(output.ToArray());
        Assert.AreEqual(1, result.Summary.PageCount);
        Assert.AreEqual(output.Length, result.Summary.BytesWritten);
        Assert.AreEqual(file.Plus.Count, result.EmfPlusRecords);
        Assert.AreEqual("PowerSharp\0Sales\0\0", System.Text.Encoding.Unicode.GetString(file.Bytes, 108, 2 * (int)file.Records[0].U32(52)));
        using var again = new MemoryStream();
        _ = presentation.Slides[0].SaveAsEmf(again, EmfExportOptions.Default with { Description = "Sales" });
        CollectionAssert.AreEqual(output.ToArray(), again.ToArray());
    }

    [TestMethod]
    public void Shape_HasItsOwnSizeAndNoBackground()
    {
        using Presentation presentation = ExportDecks.Shapes(1);
        using var output = new MemoryStream();
        _ = presentation.Slides[0].Shapes.Shapes[^1].SaveAsEmf(output);
        var file = new EmfFile(output.ToArray());

        // 25 x 40 points and the margin of the outline: much less than the slide, more than the shape. 1 point is 35.3 units.
        Assert.IsInRange(25 * 35, 35 * 36, file.Records[0].I32(24));
        Assert.IsInRange(40 * 35, 50 * 36, file.Records[0].I32(28));
        Assert.AreEqual(0, file.OfType(0x4014).Count(r => (r.Flags & 0x8000) != 0 && r.U32(0) == 0xFFFFFFFF));
    }

    [TestMethod]
    public void Deck_GivesAFilePerVisibleSlide()
    {
        using Presentation presentation = ExportDecks.Shapes(3);
        presentation.Slides[1].Hidden = true;
        var output = new MemoryExportOutput();
        EmfDeckExportResult result = presentation.SaveAsEmf(output);
        Assert.AreEqual("slide-1.emf,slide-3.emf", string.Join(",", result.Files));
        long bytes = 0;
        foreach (string name in result.Files)
        {
            bytes += new EmfFile(output.Files[name].ToArray()).Bytes.Length;
        }

        Assert.AreEqual(bytes, result.Summary.BytesWritten);
    }

    [TestMethod]
    public void EmptyDeck_IsRefused()
    {
        using Presentation presentation = ExportDecks.Shapes(1);
        presentation.Slides[0].Hidden = true;
        SvgExportException exception = Assert.ThrowsExactly<SvgExportException>(() => presentation.SaveAsEmf(new MemoryExportOutput()));
        Assert.AreEqual("PS2913", exception.Code.ToString());
    }

    [TestMethod]
    public async Task PageExporter_WritesTheSlide()
    {
        using Presentation presentation = ExportDecks.Shapes(2);
        var exporter = new EmfPageExporter(slidePosition: 2);
        Assert.AreEqual("emf", exporter.Format);
        using var expected = new MemoryStream();
        _ = presentation.Slides[1].SaveAsEmf(expected);
        using var one = new MemoryStream();
        exporter.Export(presentation, one);
        using var two = new MemoryStream();
        await exporter.ExportAsync(presentation, two, CancellationToken.None);
        CollectionAssert.AreEqual(expected.ToArray(), one.ToArray());
        CollectionAssert.AreEqual(expected.ToArray(), two.ToArray());
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new EmfPageExporter(slidePosition: 0));
    }

    [TestMethod]
    [DataRow(71f, 220f, 95, "ReferenceDpi")]
    [DataRow(601f, 220f, 95, "ReferenceDpi")]
    [DataRow(600f, 71f, 95, "RasterIslandDpi")]
    [DataRow(600f, 1201f, 95, "RasterIslandDpi")]
    [DataRow(600f, 220f, 0, "JpegQuality")]
    [DataRow(600f, 220f, 101, "JpegQuality")]
    public void Options_AreChecked(float reference, float island, int quality, string name)
    {
        using Presentation presentation = ExportDecks.Shapes(1);
        var options = new EmfExportOptions { ReferenceDpi = reference, RasterIslandDpi = island, JpegQuality = quality };
        using var output = new MemoryStream();
        ArgumentException exception = Assert.Throws<ArgumentException>(() => presentation.Slides[0].SaveAsEmf(output, options));
        Assert.AreEqual(name, exception.ParamName);
        Assert.AreEqual(0L, output.Length);
    }

    [TestMethod]
    public void ClosedStream_IsRefused()
    {
        using Presentation presentation = ExportDecks.Shapes(1);
        var output = new MemoryStream();
        output.Dispose();
        _ = Assert.ThrowsExactly<ArgumentException>(() => presentation.Slides[0].SaveAsEmf(output));
    }
}
