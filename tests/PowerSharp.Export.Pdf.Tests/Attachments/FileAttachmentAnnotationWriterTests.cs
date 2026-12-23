// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Attachments;

/// <summary>T27.19.04: paperclips at the frames of embedded objects.</summary>
[TestClass]
public sealed class FileAttachmentAnnotationWriterTests
{
    [TestMethod]
    [Requirement("FR-PDF-404")]
    [DataRow("1.7")]
    [DataRow("pdfa-3b")]
    public void FileAttachmentAnnotations_PutOnePaperclipOnEachFrame(string compliance)
    {
        using Presentation deck = EmbeddedFilesWriterTests.OleDeck();
        using var output = new MemoryStream();
        PdfExportOptions options = TestDeck.Plain with
        {
            Compliance = compliance == "1.7" ? TestDeck.Plain.Compliance : PdfCompliance.Parse(compliance),
            Attachments = new PdfAttachmentOptions { FileAttachmentAnnotations = true },
        };

        PdfExportResult result = deck.SaveAsPdf(output, options);
        string text = TestDeck.ExportedPdfText(output.ToArray());

        Assert.AreEqual(1, result.Statistics.EmbeddedFiles);
        Assert.AreEqual(2, Regex.Count(text, "/Subtype\\s*/FileAttachment"));
        Assert.AreEqual(2, Regex.Count(text, "/Name\\s*/Paperclip"));
        Assert.Contains("/FS ", text);
        Assert.Contains("/AP<<", text);
    }

    [TestMethod]
    public void FileAttachmentAnnotations_PdfA2_AreLeftOut()
    {
        using Presentation deck = EmbeddedFilesWriterTests.OleDeck();
        using var output = new MemoryStream();

        PdfExportResult result = deck.SaveAsPdf(output, TestDeck.Plain with
        {
            Compliance = PdfCompliance.Parse("pdfa-2b"),
            Attachments = new PdfAttachmentOptions { FileAttachmentAnnotations = true },
        });

        Assert.AreEqual(0, result.Statistics.EmbeddedFiles);
        Assert.DoesNotContain("FileAttachment", TestDeck.ExportedPdfText(output.ToArray()));
    }
}
