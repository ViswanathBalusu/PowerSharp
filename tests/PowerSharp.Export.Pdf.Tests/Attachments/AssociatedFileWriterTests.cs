// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.Export.Pdf.Attachments;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Tests.Metadata;
using PowerSharp.Graphics.Backends;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Attachments;

/// <summary>T27.15.05: embedded files, their names and where they are listed.</summary>
[TestClass]
public sealed class AssociatedFileWriterTests
{
    private static readonly DateTimeOffset s_date = new(2026, 2, 3, 4, 5, 6, TimeSpan.Zero);

    [TestMethod]
    [Requirement("FR-PDF-442")]
    [DataRow("Excel.Sheet.12", null, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", ".xlsx")]
    [DataRow("excel.sheet.12", null, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", ".xlsx")]
    [DataRow("Word.Document.12", null, "application/vnd.openxmlformats-officedocument.wordprocessingml.document", ".docx")]
    [DataRow("PowerPoint.Show.12", null, "application/vnd.openxmlformats-officedocument.presentationml.presentation", ".pptx")]
    [DataRow("Package", "Notes.TXT", "text/plain", ".txt")]
    [DataRow("Package", "data.unknown", "application/octet-stream", ".unknown")]
    [DataRow("Package", null, "application/octet-stream", ".bin")]
    [DataRow("Package", "name.", "application/octet-stream", ".bin")]
    [DataRow("Equation.3", null, "application/octet-stream", ".bin")]
    [DataRow(null, null, "application/octet-stream", ".bin")]
    public void OleMediaTypes_FollowTheTableOfSection614(string? progId, string? file, string mediaType, string extension)
    {
        Assert.AreEqual((mediaType, extension), OleMediaTypes.Get(progId, file));
    }

    [TestMethod]
    [Requirement("FR-PDF-296")]
    [DataRow(0, null, true)]
    [DataRow(1, "B", false)]
    [DataRow(2, "A", false)]
    [DataRow(3, "B", true)]
    [DataRow(4, null, false)]
    [DataRow(4, "E", false)]
    [DataRow(4, "F", true)]
    public void IsAllowed_OnlyWithoutPdfAAndInParts3And4f(int part, string? conformance, bool allowed)
    {
        Assert.AreEqual(allowed, AssociatedFileWriter.IsAllowed(part, conformance));
    }

    [TestMethod]
    [Requirement("FR-PDF-286")]
    public void AFileOfAPage_IsListedByThePageTheCatalogAndTheNameTree()
    {
        byte[] data = Encoding.ASCII.GetBytes("abc");
        byte[] file = Export(files => files.Add(new AssociatedFilePayload("table.csv", "text/csv", data, PdfAfRelationship.Data, "The numbers"), 1));
        string text = ExportedPdf.Latin1(file);

        // The MD5 of "abc" from RFC 1321 appendix A.5; ISO 32000-1 Table 46.
        const string Checksum = "900150983cd24fb0d6963f7d28e17f72";
        (int stream, string dictionary, byte[] content) = ExportedPdf.TopLevelStreams(file).Single(static s => s.Dictionary.Contains("/EmbeddedFile", StringComparison.Ordinal));
        CollectionAssert.AreEqual(data, content);
        Assert.Contains("/Subtype/text#2Fcsv/Params<</Size 3/CheckSum<" + Checksum + ">/ModDate(D:20260203040506Z)>>", dictionary, StringComparison.OrdinalIgnoreCase);

        string specification = "<</Type/Filespec/F(table.csv)/UF(table.csv)/Desc(The numbers)/AFRelationship/Data/EF<</F " + stream + " 0 R/UF " + stream + " 0 R>>>>";
        Assert.Contains(specification, text);
        int number = NumberOf(text, specification);
        Assert.Contains("/AF[" + number + " 0 R]", ExportedPdf.ObjectBody(file, 1));
        string[] pages = [.. text.Split("endobj").Where(static body => body.Contains("/Type/Page/", StringComparison.Ordinal))];
        Assert.DoesNotContain("/AF", pages[0]);
        Assert.Contains("/AF[" + number + " 0 R]", pages[1]);
        Assert.Contains("/Names[(table.csv)" + number + " 0 R]", text.Replace(") ", ")", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-PDF-442")]
    public void FilesOfTheSameName_GetASuffix_AndEqualFilesAreOne()
    {
        byte[] first = [1];
        byte[] second = [2];
        int[] numbers = new int[6];
        byte[] file = Export(files =>
        {
            numbers[0] = files.Add(Payload("a.xlsx", first));
            numbers[1] = files.Add(Payload("a.xlsx", second));
            numbers[2] = files.Add(Payload("a.xlsx", [3]));
            numbers[3] = files.Add(Payload("a.xlsx", first));
            numbers[4] = files.Add(Payload("other", first));
            numbers[5] = files.Add(Payload(null, second) with { Extension = ".docx" });
        });
        string text = ExportedPdf.Latin1(file);

        Assert.AreEqual(numbers[0], numbers[3]);
        Assert.AreEqual(5, numbers.Distinct().Count());
        foreach (string name in (string[])["a.xlsx", "a-2.xlsx", "a-3.xlsx", "other", "object-5.docx"])
        {
            Assert.Contains("/UF(" + name + ")", text);
        }

        // Three contents, five specifications.
        Assert.AreEqual(3, text.Split("/Type/EmbeddedFile").Length - 1);
        Assert.AreEqual(5, text.Split("/Type/Filespec").Length - 1);
    }

    [TestMethod]
    [Requirement("FR-PDF-286")]
    public void ExtensionFiles_AreWrittenAndCounted()
    {
        using Presentation deck = TestDeck.Create(1);
        (byte[] file, PdfExportResult result) = TestDeck.Export(deck, TestDeck.Plain with { Extension = new Manifest(), Compliance = PdfCompliance.Parse("pdfa-3b") });

        Assert.AreEqual(1, result.Statistics.EmbeddedFiles);
        Assert.Contains("/AFRelationship/Supplement", TestDeck.ExportedPdfText(file));
        ProfileFileOf(file);

        PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(
            () => TestDeck.Export(deck, TestDeck.Plain with { Extension = new Manifest(), Compliance = PdfCompliance.Parse("pdfa-2b") }));
        Assert.AreEqual("PS2726", exception.Code.ToString());
    }

    private static void ProfileFileOf(byte[] file)
    {
        Profiles.ProfileFile.AssertPdfA(file, 3, "B");
    }

    private static AssociatedFilePayload Payload(string? name, byte[] data)
    {
        return new AssociatedFilePayload(name, OleMediaTypes.Default, data, PdfAfRelationship.Source);
    }

    private static int NumberOf(string text, string body)
    {
        string before = text[..text.IndexOf(body, StringComparison.Ordinal)];
        string[] words = before[(before.LastIndexOf("endobj", StringComparison.Ordinal) + 6)..].Split((char[])[' ', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries);
        return int.Parse(words[0], System.Globalization.CultureInfo.InvariantCulture);
    }

    private static byte[] Export(Action<AssociatedFileWriter> add)
    {
        using var output = new MemoryStream();
        using (var writer = new PdfDocumentWriter(output, ExportedPdf.PlainClassic with { FileDate = s_date }))
        {
            writer.BeginDocument(DocumentInfo.Default);
            add(writer.Files);
            writer.RenderPage(MetadataFiles.Scene(), default);
            writer.RenderPage(MetadataFiles.Scene(1), default);
            writer.EndDocument();
        }

        return output.ToArray();
    }

    private sealed class Manifest : IPdfExportExtension
    {
        public void OnFinishDocument(PdfExtensionContext context)
        {
            context.AddAssociatedFile("manifest.json", "application/json", "{}"u8.ToArray(), PdfAfRelationship.Supplement, "The manifest");
        }
    }
}
