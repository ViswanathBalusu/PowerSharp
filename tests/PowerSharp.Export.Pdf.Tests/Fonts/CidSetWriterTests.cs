// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Export.Pdf.Fonts;
using PowerSharp.Export.Pdf.Tests.Writer;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Pdf.Tests.Fonts;

/// <summary>
/// Tests of the <c>/CIDSet</c> of PDF/A-1 subsets (T27.09.05, FR-PDF-209): the bit layout of ISO 32000-1 Table 124 (the most significant bit of
/// the first byte is CID 0), exactly the CIDs that the program holds, and no <c>CIDSet</c> for full fonts and for the other profiles.
/// </summary>
/// <remarks>
/// The synthetic font of <see cref="SyntheticTrueTypeFont"/> has ten glyphs; glyph 3 is a composite of glyphs 1 and 2. The expected bytes are
/// worked out by hand from those glyphs: a bit <c>0x80 &gt;&gt; (cid % 8)</c> in byte <c>cid / 8</c> per glyph that the subset holds.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CidSetWriterTests
{
    private static readonly VariationCoordinates s_halfWeight = VariationCoordinates.FromNormalized([8192]);

    // ------------------------------------------------------------------ the bits

    [TestMethod]
    [Requirement("FR-PDF-209")]
    public void Build_SetsTheMostSignificantBitOfTheFirstByteForCidZero()
    {
        CollectionAssert.AreEqual(new byte[] { 0x80 }, CidSetWriter.Build([0]));
    }

    [TestMethod]
    [Requirement("FR-PDF-209")]
    [DataRow(1, new byte[] { 0x40 })]
    [DataRow(7, new byte[] { 0x01 })]
    [DataRow(8, new byte[] { 0x00, 0x80 })]
    [DataRow(15, new byte[] { 0x00, 0x01 })]
    [DataRow(17, new byte[] { 0x00, 0x00, 0x40 })]
    public void Build_PutsCidInByteCidDiv8AtBitCidMod8FromTheTop(int cid, byte[] expected)
    {
        CollectionAssert.AreEqual(expected, CidSetWriter.Build([(ushort)cid]));
    }

    [TestMethod]
    [Requirement("FR-PDF-209")]
    public void Build_ListsExactlyTheGivenCids_InAnyOrder()
    {
        // CIDs 0, 1, 2, 3 are the high nibble of byte 0; 9 is the second bit of byte 1; 20 is bit 4 of byte 2 (0x80 >> 4).
        byte[] expected = [0xF0, 0x40, 0x08];

        CollectionAssert.AreEqual(expected, CidSetWriter.Build([0, 1, 2, 3, 9, 20]));
        CollectionAssert.AreEqual(expected, CidSetWriter.Build([20, 9, 3, 2, 1, 0, 3, 20]));
    }

    [TestMethod]
    [Requirement("FR-PDF-209")]
    public void Build_EndsAtTheByteOfTheHighestCid()
    {
        byte[] bits = CidSetWriter.Build([0, ushort.MaxValue]);

        Assert.HasCount(8192, bits);
        Assert.AreEqual(0x80, bits[0]);
        Assert.AreEqual(0x01, bits[^1]);
        Assert.AreEqual(2, bits.Count(static b => b != 0));
    }

    [TestMethod]
    [Requirement("FR-PDF-209")]
    public void Build_OfNoCid_IsEmpty()
    {
        Assert.IsEmpty(CidSetWriter.Build([]));
    }

    [TestMethod]
    [Requirement("FR-PDF-209")]
    [DataRow(1, true, true)]
    [DataRow(1, false, false)]
    [DataRow(0, true, false)]
    [DataRow(2, true, false)]
    [DataRow(3, true, false)]
    [DataRow(4, true, false)]
    public void IsRequired_OnlyForSubsetsUnderPdfA1(int pdfAPart, bool isSubset, bool expected)
    {
        Assert.AreEqual(expected, CidSetWriter.IsRequired(pdfAPart, isSubset));
    }

    // ------------------------------------------------------------------ TrueType fonts

    [TestMethod]
    [Requirement("FR-PDF-209")]
    public void TrueTypeSubset_UnderPdfA1_CarriesTheGlyphsOfTheProgram_IncludingGlyphZeroAndTheComponents()
    {
        // Glyph 3 is the composite of 1 and 2, so the subset holds 0, 1, 2 and 3.
        WrittenObjects objects = WriteTrueType(pdfAPart: 1, PdfFontEmbedding.Subset, default, 3);

        CollectionAssert.AreEqual(new byte[] { 0xF0 }, CidSetOf(objects));
    }

    [TestMethod]
    [Requirement("FR-PDF-209")]
    public void TrueTypeSubset_UnderPdfA1_ListsEveryShownGlyph()
    {
        // Held: 0, 1, 2, 3 and the shown 9, which is bit 1 of byte 1.
        WrittenObjects objects = WriteTrueType(pdfAPart: 1, PdfFontEmbedding.Subset, default, 3, 9);

        CollectionAssert.AreEqual(new byte[] { 0xF0, 0x40 }, CidSetOf(objects));
    }

    [TestMethod]
    [Requirement("FR-PDF-209")]
    public void TrueTypeSubset_UnderPdfA1_DoesNotListThePlaceholdersOfTheRetainedNumbering()
    {
        // Glyphs 1 to 8 are empty placeholders of the subset; only 0 and 9 are present.
        WrittenObjects objects = WriteTrueType(pdfAPart: 1, PdfFontEmbedding.Subset, default, 9);

        CollectionAssert.AreEqual(new byte[] { 0x80, 0x40 }, CidSetOf(objects));
    }

    [TestMethod]
    [Requirement("FR-PDF-209")]
    public void TrueTypeInstance_UnderPdfA1_ListsTheShownGlyphsAndGlyphZero()
    {
        // The static instance of the registry (T27.09.08) keeps the composite, so the subset of the instance holds its components like any subset: 0, 1, 2 and 3.
        WrittenObjects objects = WriteTrueType(pdfAPart: 1, PdfFontEmbedding.Subset, s_halfWeight, 3);

        CollectionAssert.AreEqual(new byte[] { 0xF0 }, CidSetOf(objects));
    }

    [TestMethod]
    [Requirement("FR-PDF-209")]
    public void TrueTypeCidSet_IsAStreamReferencedFromTheDescriptor()
    {
        WrittenObjects objects = WriteTrueType(pdfAPart: 1, PdfFontEmbedding.Subset, default, 3);

        int number = CidSetObject(objects)!.Value;
        StringAssert.Contains(objects[number], "/Length 1");
        Assert.IsFalse(objects[number].Contains("/Filter", StringComparison.Ordinal), "The embedder here writes streams without a filter.");
    }

    [TestMethod]
    [Requirement("FR-PDF-209")]
    [DataRow(0)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    public void TrueTypeSubset_UnderOtherProfiles_HasNoCidSet(int pdfAPart)
    {
        WrittenObjects objects = WriteTrueType(pdfAPart, PdfFontEmbedding.Subset, default, 3);

        Assert.IsNull(CidSetObject(objects));
        Assert.AreEqual(4, objects.Count, "Type 0 font, CIDFont, descriptor and font file only.");
    }

    [TestMethod]
    [Requirement("FR-PDF-209")]
    [Requirement("FR-PDF-185")]
    public void TrueTypeFullFont_UnderPdfA1_HasNoCidSet_AndNoTag()
    {
        WrittenObjects objects = WriteTrueType(pdfAPart: 1, PdfFontEmbedding.Full, default, 3);

        Assert.IsNull(CidSetObject(objects));
        string type0 = objects[objects.Order[0]];
        StringAssert.Contains(type0, "/BaseFont/Synth-Regular");
    }

    // ------------------------------------------------------------------ helpers

    private static WrittenObjects WriteTrueType(int pdfAPart, PdfFontEmbedding embedding, VariationCoordinates variation, params uint[] glyphs)
    {
        FontFace face = FontFace.Load(SyntheticTrueTypeFont.Build(variable: true))[0];
        return WrittenObjects.Capture(writer =>
        {
            PdfFontRegistry registry = new(writer);
            TrueTypeEmbedder embedder = new(programFilter: PdfStreamFilter.None) { PdfAPart = pdfAPart };
            registry.BodyWriter = embedder;
            _ = registry.Use(face, embedding, glyphs, variation);
            registry.WriteBodies();
        });
    }

    // The object number of the CIDSet of the descriptor of the first font, or null.
    private static int? CidSetObject(WrittenObjects objects)
    {
        string type0 = objects[objects.Order[0]];
        int cidFont = WrittenObjects.ReferencesAfter(type0, "DescendantFonts").Single();
        int descriptor = WrittenObjects.ReferenceAfter(objects[cidFont], "FontDescriptor")!.Value;
        return WrittenObjects.ReferenceAfter(objects[descriptor], "CIDSet");
    }

    private static byte[] CidSetOf(WrittenObjects objects)
    {
        string body = objects[CidSetObject(objects)!.Value];
        int start = body.IndexOf("stream\n", StringComparison.Ordinal) + "stream\n".Length;
        int end = body.LastIndexOf("\nendstream", StringComparison.Ordinal);
        return Encoding.Latin1.GetBytes(body[start..end]);
    }
}
