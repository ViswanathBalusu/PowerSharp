// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Writer;

/// <summary>
/// Tests of the catalog (T27.01.06): object 1 with <c>/Type</c> and <c>/Pages</c> always and every other key only when used, and the
/// order of the deferred objects at <c>EndDocument</c>. Expected objects are written by hand from ISO 32000-2 section 7.7.2 and spec 27
/// FR-PDF-040, FR-PDF-041 and SR-PDF-001.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CatalogWriterTests
{
    private static string CatalogOf(PdfCatalogEntries entries)
    {
        var written = WrittenObjects.Capture(objects => CatalogWriter.Write(objects, entries));
        Assert.AreEqual(1, written.Count);
        return written[PdfObjectWriter.CatalogObjectNumber];
    }

    [TestMethod]
    [Requirement("FR-PDF-041")]
    [Requirement("SR-PDF-001")]
    public void Write_WithNothingElse_WritesTypeAndPagesOnly()
    {
        Assert.AreEqual("<</Type/Catalog/Pages 2 0 R>>", CatalogOf(new PdfCatalogEntries()));
    }

    [TestMethod]
    [Requirement("FR-PDF-041")]
    [Requirement("SR-PDF-001")]
    public void Write_WithEveryPart_WritesThemInTheOrderOfTheRequirement()
    {
        PdfCatalogEntries entries = new()
        {
            Outlines = 10,
            PageMode = CatalogPageMode.UseOutlines,
            PageLabels = 11,
            NamedDestinations = 12,
            EmbeddedFiles = 13,
            Metadata = 14,
            OutputIntents = new[] { 15 },
            StructTreeRoot = 16,
            Marked = true,
            Language = "en-US",
            DisplayDocTitle = true,
            AssociatedFiles = new[] { 17, 18 },
            AcroForm = 19,
            AdobeExtensionLevel = 8,
            DocumentSecurityStore = 20,
        };

        Assert.AreEqual(
            "<</Type/Catalog/Pages 2 0 R/Outlines 10 0 R/PageMode/UseOutlines/PageLabels 11 0 R/Names<</Dests 12 0 R/EmbeddedFiles 13 0 R>>"
            + "/Metadata 14 0 R/OutputIntents[15 0 R]/StructTreeRoot 16 0 R/MarkInfo<</Marked true>>/Lang(en-US)"
            + "/ViewerPreferences<</DisplayDocTitle true>>/AF[17 0 R 18 0 R]/AcroForm 19 0 R"
            + "/Extensions<</ADBE<</BaseVersion/1.7/ExtensionLevel 8>>>>/DSS 20 0 R>>",
            CatalogOf(entries));
    }

    [TestMethod]
    [Requirement("FR-PDF-041")]
    public void Write_WithOnlyOneNameTree_WritesOnlyThatEntryInNames()
    {
        Assert.AreEqual("<</Type/Catalog/Pages 2 0 R/Names<</EmbeddedFiles 9 0 R>>>>", CatalogOf(new PdfCatalogEntries { EmbeddedFiles = 9 }));
        Assert.AreEqual("<</Type/Catalog/Pages 2 0 R/Names<</Dests 8 0 R>>>>", CatalogOf(new PdfCatalogEntries { NamedDestinations = 8 }));
    }

    [TestMethod]
    [Requirement("FR-PDF-041")]
    public void Write_ForEachPageMode_WritesTheNameOrNothing()
    {
        Assert.AreEqual("<</Type/Catalog/Pages 2 0 R>>", CatalogOf(new PdfCatalogEntries { PageMode = CatalogPageMode.Unspecified }));
        Assert.AreEqual("<</Type/Catalog/Pages 2 0 R/PageMode/UseNone>>", CatalogOf(new PdfCatalogEntries { PageMode = CatalogPageMode.UseNone }));
        Assert.AreEqual("<</Type/Catalog/Pages 2 0 R/PageMode/UseOutlines>>", CatalogOf(new PdfCatalogEntries { PageMode = CatalogPageMode.UseOutlines }));
        Assert.AreEqual("<</Type/Catalog/Pages 2 0 R/PageMode/FullScreen>>", CatalogOf(new PdfCatalogEntries { PageMode = CatalogPageMode.FullScreen }));
    }

    [TestMethod]
    [Requirement("FR-PDF-041")]
    public void Write_ForEachOptionalKey_OmitsItWhenUnused()
    {
        string text = CatalogOf(new PdfCatalogEntries { Language = string.Empty });

        foreach (string key in new[] { "Outlines", "PageMode", "PageLabels", "Names", "Metadata", "OutputIntents", "StructTreeRoot", "MarkInfo", "Lang", "ViewerPreferences", "AF", "AcroForm", "Extensions", "DSS", "Version" })
        {
            Assert.DoesNotContain("/" + key, text);
        }
    }

    [TestMethod]
    [Requirement("SR-PDF-001")]
    public void Write_WithALanguageTag_WritesItAsATextString()
    {
        Assert.Contains("/Lang(zh-Hant)", CatalogOf(new PdfCatalogEntries { Language = "zh-Hant" }));
    }

    [TestMethod]
    [Requirement("SR-PDF-001")]
    public void Write_WithInvalidInput_Throws()
    {
        using CountingOutput output = new(new MemoryStream());
        PdfObjectWriter objects = new(output);

        Action nullCatalog = () => CatalogWriter.Write(objects, null!);
        Action badMode = () => CatalogWriter.Write(objects, new PdfCatalogEntries { PageMode = (CatalogPageMode)42 });
        Action negative = () => CatalogWriter.Write(objects, new PdfCatalogEntries { Outlines = -1 });
        int[] zero = [0];
        Action zeroInArray = () => CatalogWriter.Write(objects, new PdfCatalogEntries { AssociatedFiles = zero });
        Assert.ThrowsExactly<ArgumentNullException>(nullCatalog);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(badMode);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(negative);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(zeroInArray);
        Assert.IsFalse(objects.IsWritten(PdfObjectWriter.CatalogObjectNumber));
    }
}
