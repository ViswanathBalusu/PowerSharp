// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ExportFormatsTests
{
    [TestMethod]
    [Requirement("FR-LOW-001")]
    [Requirement("FR-LOW-003")]
    [Requirement("FR-LOW-007")]
    public void EveryFormat_HasItsKindExtensionAndPackage()
    {
        const string Expected = """
            Pptx Document .pptx PowerSharp
            Pptm Document .pptm PowerSharp
            Ppsx Document .ppsx PowerSharp
            Ppsm Document .ppsm PowerSharp
            Potx Document .potx PowerSharp
            Potm Document .potm PowerSharp
            PptxFlatXml Document .xml PowerSharp
            Ppt Document .ppt PowerSharp
            Pps Document .pps PowerSharp
            Pot Document .pot PowerSharp
            Odp Document .odp PowerSharp
            Otp Document .otp PowerSharp
            Fodp Document .fodp PowerSharp
            Pdf FixedLayout .pdf PowerSharp.Export.Pdf
            Xps FixedLayout .xps PowerSharp.Export.Xps
            Tiff FixedLayout .tiff PowerSharp.Rendering
            Gif FixedLayout .gif PowerSharp.Export.Web
            Html FixedLayout .html PowerSharp.Export.Web
            Html5 FixedLayout .html PowerSharp.Export.Web
            Markdown FixedLayout .md PowerSharp.Export.Web
            Xaml FixedLayout .xaml PowerSharp.Export.Web
            Png PerSlide .png PowerSharp.Rendering
            Jpeg PerSlide .jpg PowerSharp.Rendering
            Bmp PerSlide .bmp PowerSharp.Rendering
            Svg PerSlide .svg PowerSharp.Export.Svg
            Emf PerSlide .emf PowerSharp.Export.Svg
            TiffPerSlide PerSlide .tiff PowerSharp.Rendering
            GifPerSlide PerSlide .gif PowerSharp.Rendering
            Text Text .txt PowerSharp.Conversion
            """;

        string actual = string.Join('\n', Enum.GetValues<ExportFormat>().Select(static format =>
            $"{format} {ExportFormats.GetKind(format)} {ExportFormats.GetDefaultExtension(format)} {ExportFormats.GetPackageName(format)}"));

        Assert.AreEqual(Expected.ReplaceLineEndings("\n"), actual);
    }

    [TestMethod]
    [Requirement("FR-LOW-001")]
    public void AValueThatIsNotDefined_IsRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => ExportFormats.GetKind((ExportFormat)29));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => ExportFormats.GetDefaultExtension((ExportFormat)(-1)));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => ExportFormats.GetPackageName((ExportFormat)99));
    }

    [TestMethod]
    [Requirement("FR-LOW-001")]
    public void EveryFormat_HasAMediaType()
    {
        foreach (ExportFormat format in Enum.GetValues<ExportFormat>())
        {
            Assert.Contains('/', FormatDispatch.MediaTypeOf(format));
        }
    }
}
