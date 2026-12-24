// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ExtensionMappingTests
{
    [TestMethod]
    [Requirement("FR-LOW-002")]
    [DataRow("pptx", ExportFormat.Pptx)]
    [DataRow("pptm", ExportFormat.Pptm)]
    [DataRow("ppsx", ExportFormat.Ppsx)]
    [DataRow("ppsm", ExportFormat.Ppsm)]
    [DataRow("potx", ExportFormat.Potx)]
    [DataRow("potm", ExportFormat.Potm)]
    [DataRow("xml", ExportFormat.PptxFlatXml)]
    [DataRow("ppt", ExportFormat.Ppt)]
    [DataRow("pps", ExportFormat.Pps)]
    [DataRow("pot", ExportFormat.Pot)]
    [DataRow("odp", ExportFormat.Odp)]
    [DataRow("otp", ExportFormat.Otp)]
    [DataRow("fodp", ExportFormat.Fodp)]
    [DataRow("pdf", ExportFormat.Pdf)]
    [DataRow("xps", ExportFormat.Xps)]
    [DataRow("oxps", ExportFormat.Xps)]
    [DataRow("tif", ExportFormat.Tiff)]
    [DataRow("tiff", ExportFormat.Tiff)]
    [DataRow("gif", ExportFormat.Gif)]
    [DataRow("html", ExportFormat.Html)]
    [DataRow("htm", ExportFormat.Html)]
    [DataRow("md", ExportFormat.Markdown)]
    [DataRow("markdown", ExportFormat.Markdown)]
    [DataRow("xaml", ExportFormat.Xaml)]
    [DataRow("png", ExportFormat.Png)]
    [DataRow("jpg", ExportFormat.Jpeg)]
    [DataRow("jpeg", ExportFormat.Jpeg)]
    [DataRow("bmp", ExportFormat.Bmp)]
    [DataRow("svg", ExportFormat.Svg)]
    [DataRow("emf", ExportFormat.Emf)]
    [DataRow("txt", ExportFormat.Text)]
    public void AnExtension_InAnyCase_WithOrWithoutItsDot(string extension, ExportFormat format)
    {
        string mixed = string.Concat(extension.Select(static (c, i) => i % 2 == 0 ? char.ToUpperInvariant(c) : c));

        Assert.AreEqual(format, ExportFormats.FromExtension("." + extension));
        Assert.AreEqual(format, ExportFormats.FromExtension("." + mixed));
        Assert.IsTrue(ExportFormats.TryFromExtension(mixed, out ExportFormat found));
        Assert.AreEqual(format, found);
    }

    [TestMethod]
    [Requirement("FR-LOW-002")]
    [DataRow("")]
    [DataRow(".")]
    [DataRow(".docx")]
    [DataRow("..pdf")]
    [DataRow("deck.pdf")]
    public void AnExtensionOfNoFormat_IsRefused_WithTheListOfThose(string extension)
    {
        Assert.IsFalse(ExportFormats.TryFromExtension(extension, out _));
        string message = Assert.ThrowsExactly<UnsupportedFormatException>(() => ExportFormats.FromExtension(extension)).Message;
        foreach (string expected in new[] { ".pptx", ".fodp", ".pdf", ".oxps", ".tif", ".markdown", ".jpeg", ".txt" })
        {
            Assert.Contains(expected, message);
        }
    }

    [TestMethod]
    [Requirement("FR-LOW-006")]
    public void Swf_IsOutOfScope_AndTheMessageNamesAlternatives()
    {
        FeatureNotSupportedException exception = Assert.ThrowsExactly<FeatureNotSupportedException>(static () => ExportFormats.FromExtension(".SWF"));

        Assert.AreEqual("PSA3701", exception.Code.ToString());
        Assert.Contains("out of scope", exception.Message);
        Assert.Contains("HTML5", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    [Requirement("FR-LOW-004")]
    public void ASourceFormat_IsSavedInItsFamily()
    {
        foreach (DocumentFormat format in Enum.GetValues<DocumentFormat>().Where(static format => format is not (DocumentFormat.Unknown or DocumentFormat.Ppt95)))
        {
            Assert.AreEqual(format.ToString(), format.ToExportFormat().ToString());
            Assert.AreEqual(format, ExportFormats.ToDocumentFormat(format.ToExportFormat()));
        }

        Assert.AreEqual(ExportFormat.Ppt, DocumentFormat.Ppt95.ToExportFormat());
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => DocumentFormat.Unknown.ToExportFormat());
    }
}
