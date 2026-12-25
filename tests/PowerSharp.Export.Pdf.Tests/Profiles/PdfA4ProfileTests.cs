// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Profiles;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Tests.Metadata;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Profiles;

/// <summary>T27.17.03: PDF/A-4, 4f and 4e as files (ISO 19005-4).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PdfA4ProfileTests
{
    private static readonly XNamespace s_id = "http://www.aiim.org/pdfa/ns/id/";

    [TestMethod]
    [DataRow("pdfa-4", null)]
    [DataRow("pdfa-4e", "E")]
    [Requirement("FR-PDF-290")]
    [Requirement("FR-PDF-292")]
    [Requirement("FR-PDF-298")]
    public void File_IsPdf20WithItsIdentification(string compliance, string? conformance)
    {
        using Presentation deck = TestDeck.Create(2);
        (byte[] file, PdfExportResult result) = TestDeck.Export(deck, TestDeck.Plain with { Compliance = PdfCompliance.Parse(compliance) });

        AssertPdfA4(file, conformance);
        Assert.AreEqual(compliance, result.Compliance.ToString());
        Assert.DoesNotContain("/EmbeddedFile", ExportedPdf.Latin1(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-296")]
    [Requirement("FR-PDF-297")]
    public void Pdf4f_WithAFile_HasItInTheCatalog()
    {
        using Presentation deck = TestDeck.Create(1);
        (byte[] file, PdfExportResult result) = TestDeck.Export(deck, With4f(static context =>
            context.AddAssociatedFile("data.csv", "text/csv", "a,b"u8.ToArray(), PdfAfRelationship.Data)));

        AssertPdfA4(file, "F");
        Assert.AreEqual(PdfAPart.A4f, result.Compliance.PdfA);
        string catalog = ExportedPdf.ObjectBody(file, 1);
        Assert.Contains("/AF[", catalog);
        Assert.Contains("/EmbeddedFiles ", catalog);

        // ISO 14289-2 section 8.14.1 wants a description, and the name is the one that there is.
        Assert.Contains("/UF(data.csv)/Desc(data.csv)/AFRelationship/Data", ExportedPdf.Latin1(file));
        Assert.IsEmpty(Adjusted(result, "PdfA"));
    }

    // The options allow a file, so only the end of the export knows that there is none.
    [TestMethod]
    [Requirement("FR-PDF-297")]
    public void Pdf4f_WithoutAFile_IsWrittenAsPdfA4()
    {
        using Presentation deck = TestDeck.Create(1);
        foreach (PdfExportOptions options in (PdfExportOptions[])[With4f(static _ => { }), TestDeck.Plain with { Compliance = PdfCompliance.PdfA4f }])
        {
            (byte[] file, PdfExportResult result) = TestDeck.Export(deck, options);

            AssertPdfA4(file, conformance: null);
            Assert.AreEqual("pdfa-4", result.Compliance.ToString());
            Assert.HasCount(1, Adjusted(result, "PdfA"));
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-296")]
    public void Pdf4_WithOleData_LeavesItOut()
    {
        using Presentation deck = TestDeck.Create(1);
        (byte[] file, PdfExportResult result) = TestDeck.Export(
            deck, TestDeck.Plain with { Compliance = PdfCompliance.Parse("pdfa-4"), Attachments = new PdfAttachmentOptions { EmbedOleData = true } });

        AssertPdfA4(file, conformance: null);
        Assert.HasCount(1, Adjusted(result, "EmbedOleData"));
    }

    [TestMethod]
    [Requirement("FR-PDF-297")]
    public void Settle_ChangesOnlyPdf4fWithoutFiles()
    {
        var level = new XmpIdentification { PdfAPart = 4, PdfAConformance = "F", PdfARevision = 2020, PdfUaPart = 2 };
        Assert.AreSame(level, PdfA4Profile.Settle(level, 1, null));
        Assert.AreEqual(level with { PdfAConformance = null }, PdfA4Profile.Settle(level, 0, null));
        XmpIdentification other = level with { PdfAConformance = "E" };
        Assert.AreSame(other, PdfA4Profile.Settle(other, 0, null));
        Assert.IsNull(PdfA4Profile.Settle(null, 0, null));
    }

    private static PdfExportOptions With4f(Action<PdfExtensionContext> extension)
    {
        return TestDeck.Plain with { Compliance = PdfCompliance.PdfA4f, Extension = new CallbackExtension(extension) };
    }

    private static List<Diagnostic> Adjusted(PdfExportResult result, string setting)
    {
        return [.. result.Summary.Diagnostics.Where(item => item.Code.ToString() == "PS2702" && item.Arguments.Any(argument => argument.Value == setting))];
    }

    private static void AssertPdfA4(byte[] file, string? conformance)
    {
        ReachabilityCheck.AssertAllReachable(file);
        string text = ExportedPdf.Latin1(file);
        Assert.StartsWith("%PDF-2.0", text);
        Assert.Contains("/S/GTS_PDFA1", text);
        XElement xmp = MetadataFiles.Description(file);
        Assert.AreEqual("4", (string?)xmp.Element(s_id + "part"));
        Assert.AreEqual("2020", (string?)xmp.Element(s_id + "rev"));
        Assert.AreEqual(conformance, (string?)xmp.Element(s_id + "conformance"));

        // ISO 19005-4 section 6.1.3 and 6.1.2.
        Assert.IsNull(MetadataFiles.InfoBody(file));
        Assert.DoesNotContain("/Encrypt", text[text.LastIndexOf("trailer", StringComparison.Ordinal)..]);
    }
}
