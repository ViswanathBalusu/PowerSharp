// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Tests.Writer;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Metadata;

/// <summary>
/// Tests of the keys that the information dictionary may carry (T27.14.04, FR-PDF-271): everything for PDF 1.x, only the two dates for
/// PDF 2.0, at most <c>/ModDate</c> for PDF/A-4, with XMP still carrying every value. Expected text is written by hand from ISO 32000-2
/// sections 7.9.4 and 14.3.3.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class InformationKeysTests
{
    private static readonly DateTimeOffset s_created = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
    private static readonly DateTimeOffset s_modified = new(2026, 2, 3, 4, 5, 6, new TimeSpan(5, 30, 0));

    private static PdfInformation Full()
    {
        return new PdfInformation
        {
            Title = "T",
            Author = "A",
            Subject = "S",
            Keywords = "k",
            Creator = "C",
            Producer = "P",
            CreationDate = s_created,
            ModificationDate = s_modified,
            CustomEntries = [new PdfInfoEntry("Extra", "x")],
        };
    }

    private static string Written(PdfInformation information, PdfDateForm form, PdfInformationKeys keys)
    {
        var written = WrittenObjects.Capture(objects =>
        {
            int number = objects.AllocateObjectNumber();
            InfoDictionaryWriter.Write(objects, number, information, form, null, keys);
        });
        return written[3];
    }

    [TestMethod]
    [Requirement("FR-PDF-271")]
    [DataRow(1, false, 0)]
    [DataRow(2, false, 1)]
    [DataRow(2, true, 2)]
    [DataRow(1, true, 2)]
    public void KeysFor_ChoosesTheKeysByVersionAndProfile(int major, bool pdfA4, int expected)
    {
        // 0 is All, 1 DatesOnly and 2 ModificationDateOnly.
        Assert.AreEqual((PdfInformationKeys)expected, InfoDictionaryWriter.KeysFor(major, pdfA4));
    }

    [TestMethod]
    [Requirement("FR-PDF-270")]
    public void Write_ForPdf1_WritesEveryKeyAndTheAdditionalOnes()
    {
        Assert.AreEqual(
            "<</Title(T)/Author(A)/Subject(S)/Keywords(k)/Creator(C)/Producer(P)/CreationDate(D:20260102030405Z)/ModDate(D:20260203040506+05'30')/Extra(x)>>",
            Written(Full(), PdfDateForm.Pdf1, PdfInformationKeys.All));
    }

    [TestMethod]
    [Requirement("FR-PDF-271")]
    public void Write_ForPdf2_WritesOnlyTheDatesInTheDateFormOfPdf2()
    {
        Assert.AreEqual(
            "<</CreationDate(D:20260102030405Z)/ModDate(D:20260203040506+05'30)>>",
            Written(Full(), PdfDateForm.Pdf2, PdfInformationKeys.DatesOnly));
    }

    [TestMethod]
    [Requirement("FR-PDF-271")]
    public void Write_ForPdfA4_WritesAtMostTheModificationDate()
    {
        Assert.AreEqual("<</ModDate(D:20260203040506+05'30)>>", Written(Full(), PdfDateForm.Pdf2, PdfInformationKeys.ModificationDateOnly));
        Assert.AreEqual("<<>>", Written(Full() with { ModificationDate = null }, PdfDateForm.Pdf2, PdfInformationKeys.ModificationDateOnly));
    }

    [TestMethod]
    [Requirement("FR-PDF-271")]
    public void Restrict_KeepsOrDropsKeysAndLeavesTheInputUnchanged()
    {
        PdfInformation full = Full();

        Assert.AreSame(full, InfoDictionaryWriter.Restrict(full, PdfInformationKeys.All));
        PdfInformation dates = InfoDictionaryWriter.Restrict(full, PdfInformationKeys.DatesOnly);
        Assert.AreEqual(new PdfInformation { CreationDate = s_created, ModificationDate = s_modified }, dates);
        PdfInformation modified = InfoDictionaryWriter.Restrict(full, PdfInformationKeys.ModificationDateOnly);
        Assert.AreEqual(new PdfInformation { ModificationDate = s_modified }, modified);
        Assert.AreEqual("T", full.Title);
        Assert.IsTrue(InfoDictionaryWriter.Restrict(new PdfInformation { Title = "T" }, PdfInformationKeys.DatesOnly).IsEmpty);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => InfoDictionaryWriter.Restrict(full, (PdfInformationKeys)9));
    }

    [TestMethod]
    [Requirement("FR-PDF-270")]
    public void IsStandardKey_NamesTheKeysOfTable349()
    {
        foreach (string key in new[] { "Title", "Author", "Subject", "Keywords", "Creator", "Producer", "CreationDate", "ModDate", "Trapped" })
        {
            Assert.IsTrue(InfoDictionaryWriter.IsStandardKey(key), key);
        }

        Assert.IsFalse(InfoDictionaryWriter.IsStandardKey("title"));
        Assert.IsFalse(InfoDictionaryWriter.IsStandardKey("Custom"));
    }

    // In a file -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-271")]
    public void Pdf2File_WritesOnlyDatesInTheInformationDictionaryAndEverythingInXmp()
    {
        PdfDocumentWriterSettings settings = ExportedPdf.PlainClassic with
        {
            MajorVersion = 2,
            MinorVersion = 0,
            Information = Full(),
            Xmp = new XmpMetadata(),
        };

        byte[] file = ExportedPdf.Export([MetadataFiles.Scene()], settings);

        Assert.AreEqual("<</CreationDate(D:20260102030405Z)/ModDate(D:20260203040506+05'30)>>", MetadataFiles.InfoBody(file));
        string packet = System.Text.Encoding.UTF8.GetString(MetadataFiles.XmpBytes(file)!);
        Assert.IsTrue(packet.Contains("<pdf:Keywords>k</pdf:Keywords>", StringComparison.Ordinal));
        Assert.IsTrue(packet.Contains("<xmp:CreatorTool>C</xmp:CreatorTool>", StringComparison.Ordinal));
        Assert.IsTrue(packet.Contains("<xmp:ModifyDate>2026-02-03T04:05:06+05:30</xmp:ModifyDate>", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-PDF-271")]
    public void Pdf2File_WithoutDates_WritesNoInformationDictionary()
    {
        PdfDocumentWriterSettings settings = ExportedPdf.PlainClassic with
        {
            MajorVersion = 2,
            MinorVersion = 0,
            Information = Full() with { CreationDate = null, ModificationDate = null },
            Xmp = new XmpMetadata(),
        };

        byte[] file = ExportedPdf.Export([MetadataFiles.Scene()], settings);

        Assert.IsNull(MetadataFiles.InfoBody(file));
        Assert.IsNotNull(MetadataFiles.XmpBytes(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-271")]
    public void PdfA4File_HasNoInformationDictionary()
    {
        PdfDocumentWriterSettings settings = ExportedPdf.PlainClassic with
        {
            MajorVersion = 2,
            MinorVersion = 0,
            Information = Full(),
            Xmp = new XmpMetadata { Identification = new XmpIdentification { PdfAPart = 4, PdfARevision = 2020 } },
        };

        byte[] file = ExportedPdf.Export([MetadataFiles.Scene()], settings);

        // ISO 19005-4 section 6.1.3: the trailer may name one only when the catalog has a /PieceInfo.
        Assert.IsNull(MetadataFiles.InfoBody(file));
        Assert.AreEqual("2026-02-03T04:05:06+05:30", (string?)MetadataFiles.Description(file).Element(System.Xml.Linq.XName.Get("ModifyDate", "http://ns.adobe.com/xap/1.0/")));
    }

    [TestMethod]
    [Requirement("FR-PDF-271")]
    public void Pdf17File_StillWritesEveryKey()
    {
        PdfDocumentWriterSettings settings = ExportedPdf.PlainClassic with { Information = Full(), Xmp = new XmpMetadata() };

        byte[] file = ExportedPdf.Export([MetadataFiles.Scene()], settings);

        Assert.IsTrue(MetadataFiles.InfoBody(file)!.StartsWith("<</Title(T)/Author(A)/Subject(S)/Keywords(k)/Creator(C)/Producer(P)", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-PDF-271")]
    public void ExplicitKeys_OverrideTheChoiceByVersion()
    {
        PdfDocumentWriterSettings settings = ExportedPdf.PlainClassic with
        {
            MajorVersion = 2,
            MinorVersion = 0,
            Information = Full(),
            InformationKeys = PdfInformationKeys.All,
        };

        byte[] file = ExportedPdf.Export([MetadataFiles.Scene()], settings);

        Assert.IsTrue(MetadataFiles.InfoBody(file)!.StartsWith("<</Title(T)", StringComparison.Ordinal));
    }
}
