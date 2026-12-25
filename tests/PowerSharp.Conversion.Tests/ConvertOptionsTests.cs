// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf;
using PowerSharp.Export.Xps;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ConvertOptionsTests
{
    [TestMethod]
    [Requirement("FR-LOW-026")]
    public void OptionsOfAnotherFormat_AreReportedOnce_AndNotUsed()
    {
        using Presentation presentation = FormatDispatchTests.Deck(slides: 1);
        var sink = new CollectingDiagnosticsSink();
        var options = new ConvertOptions { Raster = new RasterOptions(), Xps = new XpsExportOptions(), Diagnostics = sink };

        ConversionResult ignored = Converter.Convert(presentation, new MemoryStream(), ExportFormat.Text, options);
        ConversionResult used = Converter.Convert(presentation, new MemoryStream(), ExportFormat.Png, options with { Xps = null });

        Assert.AreEqual("PS3401 Info 1", string.Join(' ', ignored.Diagnostics.Entries.Select(static entry => $"{entry.Code} {entry.Severity} {entry.Count}")));
        Assert.DoesNotContain("PS3401", string.Join(' ', used.Diagnostics.Entries.Select(static entry => entry.Code)));
        Assert.AreEqual(1, sink.Diagnostics.Count(static diagnostic => diagnostic.Code.ToString() == "PS3401"));
    }

    [TestMethod]
    [Requirement("FR-LOW-026")]
    public void EveryFormat_UsesTheMemberOfItsName()
    {
        var all = new ConvertOptions
        {
            Save = new SaveOptions(),
            Pdf = new PdfExportOptions(),
            Xps = new XpsExportOptions(),
            Tiff = new TiffOptions(),
            Gif = new(),
            Html = new(),
            Html5 = new(),
            Markdown = new(),
            Xaml = new(),
            Svg = new(),
            Emf = new(),
            Raster = new RasterOptions(),
            Rendering = new RenderOptions(),
            Text = new TextExtractionOptions(),
        };
        const int Members = 14;

        foreach (ExportFormat format in Enum.GetValues<ExportFormat>())
        {
            bool image = format is ExportFormat.Png or ExportFormat.Jpeg or ExportFormat.Bmp or ExportFormat.TiffPerSlide or ExportFormat.GifPerSlide;
            Assert.AreEqual(image ? Members - 2 : Members - 1, all.IgnoredFor(format).Count(), format.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-LOW-026")]
    public void Validate_RefusesWhatNoConversionCanDo()
    {
        new ConvertOptions().Validate();
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new ConvertOptions { Format = (ExportFormat)99 }.Validate());
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new ConvertOptions { MaxDegreeOfParallelism = 0 }.Validate());
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new ConvertOptions { NamePattern = "{slide}" }.Validate());
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new ConvertOptions { Raster = new RasterOptions { JpegQuality = 0 } }.Validate());
    }
}
