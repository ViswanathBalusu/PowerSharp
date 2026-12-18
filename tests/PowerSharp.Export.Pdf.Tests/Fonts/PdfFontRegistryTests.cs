// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Export.Pdf.Fonts;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Tests.Fonts;

/// <summary>
/// Tests of the font registry (T27.09.01, FR-PDF-186, FR-PDF-212): fonts are interned by the font program hash, the face index, the variation
/// coordinates and the embedding mode, glyph IDs accumulate across pages, Type 0 object numbers are allocated at first use and the bodies are
/// written at <c>EndDocument</c>. The expected object numbers follow the rule of the object layer (the first allocation returns 3); the expected
/// glyph lists are worked out by hand from the calls of each test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PdfFontRegistryTests
{
    private const int FirstObjectNumber = 3;

    private static readonly SizeF s_pageSize = new(200, 100);

    private static readonly string[] s_expectedPhases = ["pagetree:0", "structure:2"];

    // A face whose program is the given bytes: the identity hash comes from them, and the family and index are as asked.
    private sealed class StubFace : IFontFaceRef
    {
        public StubFace(string program, string family = "Stub Sans", int faceIndex = 0, int glyphCount = 1000)
        {
            Program = FontProgram.Create(FontProgramFormat.TrueType, Encoding.ASCII.GetBytes(program));
            Identity = FontFaceIdentity.ForProgram(family, 400, FontFaceStretch.Normal, FontFaceStyle.Normal, faceIndex, Program);
            GlyphCount = glyphCount;
        }

        public FontFaceIdentity Identity { get; }

        public int UnitsPerEm => 1000;

        public int GlyphCount { get; }

        public FontFaceMetrics Metrics { get; } = new(0.8f, -0.2f, 0.1f);

        public FontProgram Program { get; }

        public Path GetOutline(uint glyphId)
        {
            return Path.Empty;
        }

        public float GetHorizontalAdvance(uint glyphId)
        {
            return 0.5f;
        }

        public float GetVerticalAdvance(uint glyphId)
        {
            return 1f;
        }
    }

    // Writes "<< /Type /Font /Subtype /Type0 /BaseFont /F<index>G<glyph count> >>" as the object of each font, as a stand-in for the embedders of T27.09.02.
    private sealed class RecordingBodyWriter : IPdfFontBodyWriter
    {
        public List<(int Index, int ObjectNumber, ushort[] Glyphs, long Offset)> Calls { get; } = [];

        public void WriteFont(PdfFont font, PdfObjectWriter objects)
        {
            Calls.Add((font.Index, font.ObjectNumber, font.GetUsedGlyphs(), objects.Output.Position));
            objects.WriteObject(
                font.ObjectNumber,
                font,
                static (values, f) =>
                {
                    values.BeginDictionary();
                    values.WriteName("Type"u8);
                    values.WriteName("Font"u8);
                    values.WriteName("Subtype"u8);
                    values.WriteName("Type0"u8);
                    values.WriteName("BaseFont"u8);
                    values.WriteName(string.Create(CultureInfo.InvariantCulture, $"F{f.Index}G{f.UsedGlyphCount}"));
                    values.EndDictionary();
                });
        }
    }

    private sealed class SilentBodyWriter : IPdfFontBodyWriter
    {
        public void WriteFont(PdfFont font, PdfObjectWriter objects)
        {
        }
    }

    private static PdfObjectWriter NewObjects()
    {
        return new PdfObjectWriter(new CountingOutput(new MemoryStream()));
    }

    // Identity and interning --------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-186")]
    [Requirement("FR-PDF-212")]
    public void SameFontData_ThroughTwoFaceObjects_IsOneFont()
    {
        PdfFontRegistry registry = new(NewObjects());

        PdfFont first = registry.Use(new StubFace("program A"), PdfFontEmbedding.Subset, [1u]);
        PdfFont second = registry.Use(new StubFace("program A"), PdfFontEmbedding.Subset, [2u]);

        Assert.AreSame(first, second);
        Assert.AreEqual(1, registry.FontCount);
        Assert.AreEqual(FirstObjectNumber, first.ObjectNumber);
    }

    [TestMethod]
    [Requirement("FR-PDF-212")]
    public void SameFamilyInDifferentFiles_AreTwoFonts()
    {
        PdfFontRegistry registry = new(NewObjects());

        PdfFont regular = registry.Use(new StubFace("file one", "Calibri"), PdfFontEmbedding.Subset, [1u]);
        PdfFont other = registry.Use(new StubFace("file two", "Calibri"), PdfFontEmbedding.Subset, [1u]);

        Assert.AreNotSame(regular, other);
        Assert.AreEqual(2, registry.FontCount);
        Assert.AreEqual(FirstObjectNumber, regular.ObjectNumber);
        Assert.AreEqual(FirstObjectNumber + 1, other.ObjectNumber);
    }

    [TestMethod]
    [Requirement("FR-PDF-212")]
    public void SameFileUnderTwoFamilyNames_IsOneFont()
    {
        // The family name is derived from the program and is never part of the key.
        PdfFontRegistry registry = new(NewObjects());

        PdfFont first = registry.Use(new StubFace("same bytes", "Name One"), PdfFontEmbedding.Subset, [3u]);
        PdfFont second = registry.Use(new StubFace("same bytes", "Name Two"), PdfFontEmbedding.Subset, [4u]);

        Assert.AreSame(first, second);
        CollectionAssert.AreEqual(new ushort[] { 3, 4 }, first.GetUsedGlyphs());
    }

    [TestMethod]
    [Requirement("FR-PDF-212")]
    public void DifferentFaceIndexOfOneCollection_AreTwoFonts()
    {
        PdfFontRegistry registry = new(NewObjects());

        PdfFont face0 = registry.Use(new StubFace("collection", faceIndex: 0), PdfFontEmbedding.Subset, [1u]);
        PdfFont face1 = registry.Use(new StubFace("collection", faceIndex: 1), PdfFontEmbedding.Subset, [1u]);
        PdfFont face1Again = registry.Use(new StubFace("collection", faceIndex: 1), PdfFontEmbedding.Subset, [2u]);

        Assert.AreNotSame(face0, face1);
        Assert.AreSame(face1, face1Again);
        Assert.AreEqual(2, registry.FontCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-212")]
    [Requirement("FR-PDF-211")]
    public void DifferentVariationCoordinates_AreTwoFonts_AndEqualCoordinatesShareOne()
    {
        PdfFontRegistry registry = new(NewObjects());
        StubFace face = new("variable font");
        var bold = VariationCoordinates.FromNormalized([16384, 0]);
        var boldShorter = VariationCoordinates.FromNormalized([16384]);
        var light = VariationCoordinates.FromNormalized([-8192]);

        PdfFont defaults = registry.Use(face, PdfFontEmbedding.Subset, [1u]);
        PdfFont defaultsExplicit = registry.Use(face, PdfFontEmbedding.Subset, [2u], VariationCoordinates.FromNormalized([0, 0]));
        PdfFont boldFont = registry.Use(face, PdfFontEmbedding.Subset, [1u], bold);
        PdfFont boldAgain = registry.Use(face, PdfFontEmbedding.Subset, [5u], boldShorter);
        PdfFont lightFont = registry.Use(face, PdfFontEmbedding.Subset, [1u], light);

        Assert.AreSame(defaults, defaultsExplicit);
        Assert.AreSame(boldFont, boldAgain);
        Assert.AreEqual(3, registry.FontCount);
        Assert.AreNotSame(defaults, boldFont);
        Assert.AreNotSame(boldFont, lightFont);
        Assert.AreEqual(bold, boldFont.Variation);
        CollectionAssert.AreEqual(new ushort[] { 1, 5 }, boldFont.GetUsedGlyphs());
    }

    [TestMethod]
    [Requirement("FR-PDF-186")]
    public void SameFaceInSubsetAndFullMode_AreTwoFonts()
    {
        PdfFontRegistry registry = new(NewObjects());
        StubFace face = new("one program");

        PdfFont subset = registry.Use(face, PdfFontEmbedding.Subset, [1u]);
        PdfFont full = registry.Use(face, PdfFontEmbedding.Full, [1u]);
        PdfFont fullAgain = registry.Use(face, PdfFontEmbedding.Full, [2u]);

        Assert.AreNotSame(subset, full);
        Assert.AreSame(full, fullAgain);
        Assert.AreEqual(PdfFontEmbedding.Subset, subset.Embedding);
        Assert.AreEqual(PdfFontEmbedding.Full, full.Embedding);
        CollectionAssert.AreEqual(new ushort[] { 1 }, subset.GetUsedGlyphs());
        CollectionAssert.AreEqual(new ushort[] { 1, 2 }, full.GetUsedGlyphs());
    }

    // Glyph accumulation ------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-186")]
    public void Glyphs_AccumulateAcrossPages_SortedAndWithoutDuplicates()
    {
        PdfFontRegistry registry = new(NewObjects());
        StubFace face = new("accumulate", glyphCount: 65536);

        // Three pages that show overlapping sets; the word boundary of the bit set (63 and 64) and the last glyph are covered.
        PdfFont font = registry.Use(face, PdfFontEmbedding.Subset, [64u, 1u, 64u, 63u]);
        _ = registry.Use(face, PdfFontEmbedding.Subset, [1u, 65535u, 0u]);
        _ = registry.Use(face, PdfFontEmbedding.Subset, []);
        _ = registry.Use(face, PdfFontEmbedding.Subset, [200u, 63u]);

        Assert.AreEqual(1, registry.FontCount);
        Assert.AreEqual(6, font.UsedGlyphCount);
        CollectionAssert.AreEqual(new ushort[] { 0, 1, 63, 64, 200, 65535 }, font.GetUsedGlyphs());
        Assert.IsTrue(font.IsUsed(63));
        Assert.IsTrue(font.IsUsed(65535));
        Assert.IsFalse(font.IsUsed(2));
        Assert.IsFalse(font.IsUsed(65534));
        Assert.IsFalse(font.IsUsed(1_000_000));
    }

    [TestMethod]
    [Requirement("FR-PDF-186")]
    public void FontUsedWithoutGlyphs_HasNone()
    {
        PdfFontRegistry registry = new(NewObjects());

        PdfFont font = registry.Use(new StubFace("empty"), PdfFontEmbedding.Subset, []);

        Assert.AreEqual(0, font.UsedGlyphCount);
        Assert.IsEmpty(font.GetUsedGlyphs());
        Assert.IsFalse(font.IsUsed(0));
    }

    [TestMethod]
    [Requirement("FR-PDF-186")]
    public void GlyphRunOverload_AddsTheGlyphsOfTheRun()
    {
        PdfFontRegistry registry = new(NewObjects());
        var run = GlyphRun.Create(
            BoxGlyphFontFace.Default,
            12f,
            [43u, 76u, 43u],
            GlyphPositions.FromAdvances([7.2f, 3.6f, 3.6f]),
            new PointF(72f, 100f),
            GlyphOrientation.Horizontal,
            0,
            "en-US",
            "HiH",
            [new GlyphCluster(0, 1), new GlyphCluster(1, 1), new GlyphCluster(2, 1)]);

        PdfFont font = registry.Use(run, PdfFontEmbedding.Subset);

        CollectionAssert.AreEqual(new ushort[] { 43, 76 }, font.GetUsedGlyphs());
        Assert.AreSame(font, registry.Use(run, PdfFontEmbedding.Subset));
    }

    [TestMethod]
    [Requirement("FR-PDF-186")]
    public void GlyphBeyondTheGlyphCount_IsRefused_WithoutChangingTheRegistry()
    {
        PdfObjectWriter objects = NewObjects();
        PdfFontRegistry registry = new(objects);
        StubFace face = new("small", glyphCount: 10);

        // A new font: nothing is interned and no object number is spent.
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => registry.Use(face, PdfFontEmbedding.Subset, [1u, 10u]));
        Assert.AreEqual(0, registry.FontCount);
        Assert.AreEqual(FirstObjectNumber, objects.AllocateObjectNumber());

        // An interned font: the valid glyph of the refused call is not added either.
        PdfFont font = registry.Use(face, PdfFontEmbedding.Subset, [9u]);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => registry.Use(face, PdfFontEmbedding.Subset, [2u, uint.MaxValue]));
        CollectionAssert.AreEqual(new ushort[] { 9 }, font.GetUsedGlyphs());
    }

    [TestMethod]
    public void FaceWithMoreGlyphsThanACidHolds_IsRefused()
    {
        PdfFontRegistry registry = new(NewObjects());

        _ = Assert.ThrowsExactly<ArgumentException>(() => registry.Use(new StubFace("huge", glyphCount: 65537), PdfFontEmbedding.Subset, [0u]));
        Assert.AreEqual(0, registry.FontCount);
    }

    [TestMethod]
    public void UndefinedEmbeddingMode_IsRefused()
    {
        PdfFontRegistry registry = new(NewObjects());

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => registry.Use(new StubFace("x"), (PdfFontEmbedding)7, [0u]));
    }

    // Object numbers and resource names ------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-186")]
    public void ObjectNumbers_AreAllocatedAtFirstUse_InOrderOfUse()
    {
        PdfObjectWriter objects = NewObjects();
        PdfFontRegistry registry = new(objects);
        StubFace first = new("first");
        StubFace second = new("second");

        PdfFont a = registry.Use(first, PdfFontEmbedding.Subset, [1u]);
        int unrelated = objects.AllocateObjectNumber();
        PdfFont b = registry.Use(second, PdfFontEmbedding.Subset, [1u]);
        _ = registry.Use(first, PdfFontEmbedding.Subset, [2u]);
        PdfFont c = registry.Use(first, PdfFontEmbedding.Full, [2u]);

        Assert.AreEqual(3, a.ObjectNumber);
        Assert.AreEqual(4, unrelated);
        Assert.AreEqual(5, b.ObjectNumber);
        Assert.AreEqual(6, c.ObjectNumber);
        Assert.AreEqual(0, a.Index);
        Assert.AreEqual(1, b.Index);
        Assert.AreEqual(2, c.Index);
        Assert.AreEqual(7, objects.AllocateObjectNumber());
        CollectionAssert.AreEqual(new[] { a, b, c }, registry.Fonts.ToArray());
    }

    [TestMethod]
    public void NameIn_ListsTheFontOnceInTheResources()
    {
        PdfFontRegistry registry = new(NewObjects());
        PdfFont a = registry.Use(new StubFace("a"), PdfFontEmbedding.Subset, [1u]);
        PdfFont b = registry.Use(new StubFace("b"), PdfFontEmbedding.Subset, [1u]);
        PdfResourceScope page = new();
        PdfResourceScope other = new();

        Assert.AreEqual("F1", PdfFontRegistry.NameIn(page, b));
        Assert.AreEqual("F2", PdfFontRegistry.NameIn(page, a));
        Assert.AreEqual("F1", PdfFontRegistry.NameIn(page, b));
        Assert.AreEqual("F1", PdfFontRegistry.NameIn(other, a));
        Assert.AreEqual(2, page.GetCount(PdfResourceKind.Font));
    }

    // Deferred writing --------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-186")]
    public void Bodies_AreWrittenInTheFontsPhase_InOrderOfFirstUse_WithAllGlyphs()
    {
        PdfObjectWriter objects = NewObjects();
        PdfFontRegistry registry = new(objects);
        RecordingBodyWriter writer = new();
        registry.BodyWriter = writer;
        DeferredObjectQueue queue = new();
        registry.Schedule(queue);

        PdfFont a = registry.Use(new StubFace("a"), PdfFontEmbedding.Subset, [1u, 2u]);
        PdfFont b = registry.Use(new StubFace("b"), PdfFontEmbedding.Subset, [7u]);
        _ = registry.Use(new StubFace("a"), PdfFontEmbedding.Subset, [3u]);

        // Nothing is written while pages stream in.
        Assert.IsEmpty(writer.Calls);
        Assert.IsFalse(objects.IsWritten(a.ObjectNumber));
        Assert.IsFalse(objects.IsWritten(b.ObjectNumber));
        Assert.IsFalse(registry.IsWritten);

        List<string> phases = [];
        queue.Add(PdfDeferredPhase.PageTree, () => phases.Add("pagetree:" + writer.Calls.Count.ToString(CultureInfo.InvariantCulture)));
        queue.Add(PdfDeferredPhase.StructureTree, () => phases.Add("structure:" + writer.Calls.Count.ToString(CultureInfo.InvariantCulture)));
        queue.WriteAll();

        CollectionAssert.AreEqual(s_expectedPhases, phases);
        Assert.HasCount(2, writer.Calls);
        Assert.AreEqual((0, a.ObjectNumber), (writer.Calls[0].Index, writer.Calls[0].ObjectNumber));
        Assert.AreEqual((1, b.ObjectNumber), (writer.Calls[1].Index, writer.Calls[1].ObjectNumber));
        CollectionAssert.AreEqual(new ushort[] { 1, 2, 3 }, writer.Calls[0].Glyphs);
        CollectionAssert.AreEqual(new ushort[] { 7 }, writer.Calls[1].Glyphs);
        Assert.IsTrue(objects.IsWritten(a.ObjectNumber));
        Assert.IsTrue(objects.IsWritten(b.ObjectNumber));
        Assert.IsLessThan(objects.GetOffset(b.ObjectNumber), objects.GetOffset(a.ObjectNumber));
        Assert.IsTrue(registry.IsWritten);
    }

    [TestMethod]
    public void NoFonts_NeedNoBodyWriter()
    {
        PdfFontRegistry registry = new(NewObjects());
        DeferredObjectQueue queue = new();
        registry.Schedule(queue);

        queue.WriteAll();

        Assert.IsTrue(registry.IsWritten);
    }

    [TestMethod]
    public void FontsWithoutABodyWriter_FailAtTheWrite()
    {
        PdfFontRegistry registry = new(NewObjects());
        _ = registry.Use(new StubFace("a"), PdfFontEmbedding.Subset, [1u]);
        DeferredObjectQueue queue = new();
        registry.Schedule(queue);

        _ = Assert.ThrowsExactly<InvalidOperationException>(queue.WriteAll);
    }

    [TestMethod]
    public void BodyWriterThatLeavesTheFontObjectUnwritten_Fails()
    {
        PdfFontRegistry registry = new(NewObjects()) { BodyWriter = new SilentBodyWriter() };
        _ = registry.Use(new StubFace("a"), PdfFontEmbedding.Subset, [1u]);

        InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(registry.WriteBodies);
        StringAssert.Contains(error.Message, "object 3");
    }

    [TestMethod]
    public void AfterTheBodiesAreWritten_NoFontCanBeUsedAndNothingIsWrittenTwice()
    {
        PdfFontRegistry registry = new(NewObjects()) { BodyWriter = new RecordingBodyWriter() };
        StubFace face = new("a");
        _ = registry.Use(face, PdfFontEmbedding.Subset, [1u]);
        registry.WriteBodies();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => registry.Use(face, PdfFontEmbedding.Subset, [2u]));
        _ = Assert.ThrowsExactly<InvalidOperationException>(registry.WriteBodies);
    }

    [TestMethod]
    public void BodyWriteWhileAnotherObjectIsOpen_Fails()
    {
        PdfObjectWriter objects = NewObjects();
        PdfFontRegistry registry = new(objects) { BodyWriter = new RecordingBodyWriter() };
        _ = registry.Use(new StubFace("a"), PdfFontEmbedding.Subset, [1u]);
        _ = objects.BeginObject(objects.AllocateObjectNumber());

        _ = Assert.ThrowsExactly<InvalidOperationException>(registry.WriteBodies);
    }

    // The document writer ------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-186")]
    [Requirement("FR-PDF-040")]
    public void DocumentWriter_WritesTheFontObjectsAtEndDocument_AfterThePages()
    {
        using MemoryStream output = new();
        RecordingBodyWriter bodies = new();
        PdfFont font;
        long lengthBeforeEnd;
        using (PdfDocumentWriter writer = new(output, ExportedPdf.PlainClassic))
        {
            writer.BeginDocument(DocumentInfo.Default);
            writer.Fonts.BodyWriter = bodies;
            font = writer.Fonts.Use(BoxGlyphFontFace.Default, PdfFontEmbedding.Subset, [43u]);
            writer.RenderPage(new DisplayListBuilder(s_pageSize).Build(), CancellationToken.None);
            _ = writer.Fonts.Use(BoxGlyphFontFace.Default, PdfFontEmbedding.Subset, [76u]);
            writer.RenderPage(new DisplayListBuilder(s_pageSize).Build(), CancellationToken.None);

            Assert.IsEmpty(bodies.Calls);
            lengthBeforeEnd = writer.BytesWritten;
            writer.EndDocument();
        }

        byte[] file = output.ToArray();
        string text = ExportedPdf.Latin1(file);
        string objectHeader = "\n" + font.ObjectNumber.ToString(CultureInfo.InvariantCulture) + " 0 obj\n";
        int offset = text.IndexOf(objectHeader, StringComparison.Ordinal);
        Assert.IsGreaterThan(-1, offset, "The font object is missing.");
        Assert.IsGreaterThanOrEqualTo(lengthBeforeEnd, offset, "The font object was written before EndDocument.");
        StringAssert.Contains(text[offset..], "/Type/Font/Subtype/Type0/BaseFont/F0G2");

        // The page tree comes first (FR-PDF-040): the font object follows the last /Type/Pages object.
        int pageTree = text.LastIndexOf("/Type/Pages", StringComparison.Ordinal);
        Assert.IsGreaterThan(-1, pageTree);
        Assert.IsLessThan(offset, pageTree);
        CollectionAssert.AreEqual(new ushort[] { 43, 76 }, bodies.Calls.Single().Glyphs);
        Assert.AreEqual(font.ObjectNumber, bodies.Calls.Single().ObjectNumber);
    }

    [TestMethod]
    public void DocumentWriter_ExposesNoFontsBeforeBeginDocument_AndIsUnchangedWithoutFonts()
    {
        using MemoryStream output = new();
        using PdfDocumentWriter writer = new(output, ExportedPdf.PlainClassic);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => _ = writer.Fonts);

        writer.BeginDocument(DocumentInfo.Default);
        writer.RenderPage(new DisplayListBuilder(s_pageSize).Build(), CancellationToken.None);
        writer.EndDocument();

        Assert.AreEqual(0, writer.Fonts.FontCount);
        Assert.IsTrue(writer.Fonts.IsWritten);
    }
}
