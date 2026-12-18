// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Fonts;
using PowerSharp.Export.Pdf.Tests.Writer;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Text;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Tests.Fonts;

/// <summary>
/// Tests of the CIDFontType0 embedder (T27.09.03, FR-PDF-182, FR-PDF-183): name-keyed CFF converted to CID-keyed with the ROS
/// Adobe-Identity-0, an FDArray, an FDSelect and CID equal to glyph ID; CID-keyed CFF re-keyed; outlines identical before and after;
/// the <c>/OpenType</c> form only where requested and allowed; the PDF/A-1 path.
/// </summary>
/// <remarks>
/// The source fonts are written byte by byte by <see cref="TestCff"/> and the output is read back twice, independently of the code under
/// test: by <see cref="CffReader"/>, a small reader of the structures of Adobe Technical Note #5176 written for these tests, and by the CFF
/// reader of PowerSharp.Text (<see cref="FontFace.LoadCff"/>), whose outlines are compared glyph by glyph with those of the source.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class CffEmbedderTests
{
    // The glyphs of the name-keyed font: SIDs 34 (A), 125 (acute), 391 (Aacute, custom), 35 (B) and 36 (C).
    private const int A = 1;
    private const int Acute = 2;
    private const int Aacute = 3;
    private const int B = 4;
    private const int C = 5;
    private const int NameKeyedGlyphCount = 6;
    private const int RosOperator = 0x0C1E;
    private const int CidCountOperator = 0x0C22;
    private const int FdArrayOperator = 0x0C24;
    private const int FdSelectOperator = 0x0C25;
    private const int FontMatrixOperator = 0x0C07;
    private const int CharsetOperator = 15;
    private const int EncodingOperator = 16;
    private const int CharStringsOperator = 17;
    private const int PrivateOperator = 18;

    private static readonly double[] s_defaultMatrix = [0.001, 0, 0, 0.001, 0, 0];
    private static readonly string[] s_identityRos = ["Adobe", "Identity"];
    private static readonly int[] s_oneFontDict = [0, 0, 0, 0, 0];
    private static readonly int[] s_fourCids = [0, 1, 2, 3];
    private static readonly int[] s_rekeyedFontDicts = [0, 0, 0, 1];

    // ------------------------------------------------------------------ conversion of name-keyed fonts

    [TestMethod]
    [Requirement("FR-PDF-182")]
    [Requirement("FR-PDF-183")]
    public void NameKeyedSubset_BecomesCidKeyed_WithIdentityRos_FdArray_FdSelect_AndCidEqualToGlyphId()
    {
        var source = FontFace.LoadCff(TestCff.NameKeyed());
        PdfFont font = Use(source, PdfFontEmbedding.Subset, Aacute, B);

        CffFontProgram program = new CffEmbedder().Build(font);

        Assert.AreEqual(CffFontFileForm.CidFontType0C, program.Form);
        Assert.IsTrue(program.IsSubset);
        Assert.IsFalse(program.SubsetFailed);
        var cff = CffReader.Read(program.Data.ToArray());
        Assert.AreEqual(RosOperator, cff.TopOperators[0], "ROS leads the Top DICT.");
        CollectionAssert.AreEqual(s_identityRos, new[] { cff.String(cff.Top[RosOperator][0]), cff.String(cff.Top[RosOperator][1]) });
        Assert.AreEqual(0, cff.Top[RosOperator][2]);

        // Glyph IDs are kept up to B: .notdef, A and acute (the parts of Aacute), Aacute and B; C is not in the program.
        Assert.AreEqual(5, cff.GlyphCount);
        Assert.AreEqual(5, cff.Top[CidCountOperator][0]);
        CollectionAssert.AreEqual(Enumerable.Range(0, 5).ToArray(), cff.Cids);
        CollectionAssert.AreEqual(s_oneFontDict, cff.FontDictIndices);
        Assert.AreEqual(1, cff.FontDicts.Count);
        CollectionAssert.AreEqual(s_defaultMatrix, cff.FontDicts[0][FontMatrixOperator]);
        Assert.IsTrue(cff.FontDicts[0].ContainsKey(PrivateOperator));
        Assert.IsFalse(cff.Top.ContainsKey(EncodingOperator), "A CID-keyed font has no encoding.");
        Assert.IsFalse(cff.Top.ContainsKey(PrivateOperator), "The Private DICT moves to the Font DICT.");
        Assert.IsFalse(cff.Top.ContainsKey(FontMatrixOperator), "The FontMatrix moves to the Font DICT.");
        Assert.AreEqual("TestFont", cff.Name);

        var reparsed = FontFace.LoadCff(program.Data);
        AssertOutlinesIdentical(source, reparsed, [0, A, Acute, Aacute, B]);
        AssertCidsAreGlyphIds(reparsed);
        Assert.IsFalse(reparsed.GetOutline(Aacute).IsEmpty, "The accented character draws without seac.");
    }

    [TestMethod]
    [Requirement("FR-PDF-182")]
    public void UnusedGlyphsBelowTheLastUsedOne_AreEmptyPlaceholders()
    {
        var source = FontFace.LoadCff(TestCff.NameKeyed());
        PdfFont font = Use(source, PdfFontEmbedding.Subset, C);

        CffFontProgram program = new CffEmbedder().Build(font);

        var reparsed = FontFace.LoadCff(program.Data);
        Assert.AreEqual(NameKeyedGlyphCount, reparsed.GlyphCount);
        AssertOutlinesIdentical(source, reparsed, [0, C]);
        foreach (ushort glyph in new ushort[] { A, Acute, Aacute, B })
        {
            Assert.IsTrue(reparsed.GetOutline(glyph).IsEmpty, "glyph " + glyph.ToString(CultureInfo.InvariantCulture));
        }

        Assert.IsTrue(CffReader.Read(program.Data.ToArray()).CharStrings.Skip(1).Take(4).All(static c => c.SequenceEqual(new byte[] { 14 })), "endchar placeholders");
    }

    [TestMethod]
    [Requirement("FR-PDF-182")]
    [Requirement("FR-PDF-185")]
    public void FullEmbedding_KeepsEveryGlyph_WithIdenticalOutlines()
    {
        var source = FontFace.LoadCff(TestCff.NameKeyed());
        PdfFont font = Use(source, PdfFontEmbedding.Full, A);

        CffFontProgram program = new CffEmbedder().Build(font);

        Assert.IsFalse(program.IsSubset);
        var cff = CffReader.Read(program.Data.ToArray());
        Assert.AreEqual(NameKeyedGlyphCount, cff.GlyphCount);
        CollectionAssert.AreEqual(Enumerable.Range(0, NameKeyedGlyphCount).ToArray(), cff.Cids);
        var reparsed = FontFace.LoadCff(program.Data);
        AssertOutlinesIdentical(source, reparsed, [.. Enumerable.Range(0, NameKeyedGlyphCount).Select(static g => (ushort)g)]);
        AssertCidsAreGlyphIds(reparsed);
    }

    // ------------------------------------------------------------------ CID-keyed sources

    [TestMethod]
    [Requirement("FR-PDF-182")]
    [Requirement("FR-PDF-183")]
    public void CidKeyedSubset_IsRekeyedToIdentity_AndKeepsTheFontDictsOfItsGlyphs()
    {
        var source = FontFace.LoadCff(TestCff.CidKeyed());
        PdfFont font = Use(source, PdfFontEmbedding.Subset, 3);

        CffFontProgram program = new CffEmbedder().Build(font);

        var cff = CffReader.Read(program.Data.ToArray());
        CollectionAssert.AreEqual(s_identityRos, new[] { cff.String(cff.Top[RosOperator][0]), cff.String(cff.Top[RosOperator][1]) });
        Assert.AreEqual(0, cff.Top[RosOperator][2]);

        // The source has CIDs 0, 100, 200, 300 and Font DICTs 0, 1, 0, 2. Kept: .notdef (FD 0) and glyph 3 (FD 2), renumbered 0 and 1;
        // the placeholders 1 and 2 select Font DICT 0.
        CollectionAssert.AreEqual(s_fourCids, cff.Cids);
        CollectionAssert.AreEqual(s_rekeyedFontDicts, cff.FontDictIndices);
        Assert.AreEqual(2, cff.FontDicts.Count);
        Assert.AreEqual(4, cff.Top[CidCountOperator][0]);
        var reparsed = FontFace.LoadCff(program.Data);
        AssertOutlinesIdentical(source, reparsed, [0, 3]);
        Assert.AreEqual(source.GetGlyphMetrics(3).Advance, reparsed.GetGlyphMetrics(3).Advance, "the width of Font DICT 2");
        AssertCidsAreGlyphIds(reparsed);
    }

    // ------------------------------------------------------------------ the form of the program

    [TestMethod]
    [Requirement("FR-PDF-182")]
    [DataRow(1, 7, 0, true, (int)CffFontFileForm.OpenType, DisplayName = "PDF 1.7, requested")]
    [DataRow(1, 6, 0, true, (int)CffFontFileForm.OpenType, DisplayName = "PDF 1.6, requested")]
    [DataRow(2, 0, 0, true, (int)CffFontFileForm.OpenType, DisplayName = "PDF 2.0, requested")]
    [DataRow(1, 7, 2, true, (int)CffFontFileForm.OpenType, DisplayName = "PDF/A-2, requested")]
    [DataRow(2, 0, 4, true, (int)CffFontFileForm.OpenType, DisplayName = "PDF/A-4, requested")]
    [DataRow(1, 5, 0, true, (int)CffFontFileForm.CidFontType0C, DisplayName = "PDF 1.5 has no OpenType font files")]
    [DataRow(1, 4, 1, true, (int)CffFontFileForm.CidFontType0C, DisplayName = "PDF/A-1 forbids it")]
    [DataRow(1, 7, 0, false, (int)CffFontFileForm.CidFontType0C, DisplayName = "PDF 1.7, not requested")]
    [DataRow(2, 0, 0, false, (int)CffFontFileForm.CidFontType0C, DisplayName = "PDF 2.0, not requested")]
    public void OpenTypeForm_IsUsedOnlyWhereRequestedAndAllowed(int major, int minor, int pdfAPart, bool requested, int expectedForm)
    {
        var expected = (CffFontFileForm)expectedForm;
        Assert.AreEqual(expected, CffEmbedder.ChooseForm(major, minor, pdfAPart, requested));
        Assert.AreEqual(expected, new CffEmbedder(new CffEmbedderSettings { MajorVersion = major, MinorVersion = minor, PdfAPart = pdfAPart, PreferOpenType = requested }).Form);
    }

    [TestMethod]
    [Requirement("FR-PDF-182")]
    public void OpenTypeForm_EmbedsTheOpenTypeFontAroundTheCidKeyedCff()
    {
        var source = FontFace.LoadCff(TestCff.NameKeyed());
        PdfFont font = Use(source, PdfFontEmbedding.Subset, Aacute);
        var embedder = new CffEmbedder(new CffEmbedderSettings { PreferOpenType = true });

        CffFontProgram program = embedder.Build(font);

        Assert.AreEqual(CffFontFileForm.OpenType, program.Form);
        Assert.AreEqual(0x4F54544Fu, BinaryPrimitives.ReadUInt32BigEndian(program.Data.Span), "OTTO");
        IReadOnlyList<FontFace> faces = FontFace.Load(program.Data);
        Assert.HasCount(1, faces);
        Assert.AreEqual(FontOutlineFormat.Cff, faces[0].OutlineFormat);
        var cff = CffReader.Read(faces[0].GetTable(OpenTypeTag.Create("CFF ")).ToArray());
        Assert.AreEqual("Identity", cff.String(cff.Top[RosOperator][1]));
        CollectionAssert.AreEqual(s_fourCids, cff.Cids);
        AssertOutlinesIdentical(source, faces[0], [0, A, Acute, Aacute]);
    }

    // ------------------------------------------------------------------ the objects

    [TestMethod]
    [Requirement("FR-PDF-182")]
    [Requirement("FR-PDF-183")]
    [Requirement("FR-PDF-180")]
    public void PdfA1_WritesTheCidFontType0CProgram_EvenWhenOpenTypeIsRequested()
    {
        var source = FontFace.LoadCff(TestCff.NameKeyed());
        var settings = new CffEmbedderSettings { MajorVersion = 1, MinorVersion = 4, PdfAPart = 1, PreferOpenType = true };
        int type0 = 0;

        var objects = WrittenObjects.Capture(writer =>
        {
            PdfFont font = new PdfFontRegistry(writer).Use(source, PdfFontEmbedding.Subset, [(uint)A, (uint)Aacute]);
            type0 = font.ObjectNumber;
            new CffEmbedder(settings).WriteFont(font, writer);
        });

        string type0Body = objects[type0];
        StringAssert.Matches(type0Body, SubtypeIs("Type0"));
        StringAssert.Matches(type0Body, Entry("Encoding", "/Identity-H"));
        Match baseFont = BaseFont().Match(type0Body);
        Assert.IsTrue(baseFont.Success, type0Body);
        StringAssert.Matches(baseFont.Groups[1].Value, SubsetTagged());

        int cidFont = WrittenObjects.ReferencesAfter(type0Body, "DescendantFonts").Single();
        string cidBody = objects[cidFont];
        StringAssert.Matches(cidBody, SubtypeIs("CIDFontType0"));
        StringAssert.Matches(cidBody, CidSystemInfo());
        Assert.IsFalse(cidBody.Contains("/CIDToGIDMap", StringComparison.Ordinal), "Only CIDFontType2 fonts have a CIDToGIDMap.");
        StringAssert.Contains(cidBody, "/BaseFont/" + baseFont.Groups[1].Value);

        string descriptor = objects[WrittenObjects.ReferenceAfter(cidBody, "FontDescriptor")!.Value];
        StringAssert.Contains(descriptor, "/FontName/" + baseFont.Groups[1].Value);
        Assert.IsNull(WrittenObjects.ReferenceAfter(descriptor, "FontFile2"));
        string fontFile = objects[WrittenObjects.ReferenceAfter(descriptor, "FontFile3")!.Value];
        StringAssert.Matches(fontFile, SubtypeIs("CIDFontType0C"));
        StringAssert.Matches(fontFile, Entry("Filter", "/FlateDecode"));

        byte[] cffBytes = Inflate(StreamData(fontFile));
        var cff = CffReader.Read(cffBytes);
        Assert.AreEqual("Identity", cff.String(cff.Top[RosOperator][1]));
        CollectionAssert.AreEqual(s_fourCids, cff.Cids);
        AssertOutlinesIdentical(source, FontFace.LoadCff(cffBytes), [0, A, Acute, Aacute]);
        Assert.AreEqual(5, objects.Count, "Type 0 font, CIDFont, descriptor, font file and, under PDF/A-1, the CIDSet.");
        CollectionAssert.AreEqual(new byte[] { 0xF0 }, Inflate(StreamData(objects[WrittenObjects.ReferenceAfter(descriptor, "CIDSet")!.Value])), "CIDs 0 to 3.");
    }

    [TestMethod]
    [Requirement("FR-PDF-182")]
    public void OpenTypeForm_IsWrittenWithTheOpenTypeSubtype()
    {
        var source = FontFace.LoadCff(TestCff.NameKeyed());

        var objects = WrittenObjects.Capture(writer =>
        {
            PdfFont font = new PdfFontRegistry(writer).Use(source, PdfFontEmbedding.Subset, [(uint)B]);
            new CffEmbedder(new CffEmbedderSettings { PreferOpenType = true, Compress = false }).WriteFont(font, writer);
        });

        string fontFile = objects[objects.Order[^1]];
        StringAssert.Matches(fontFile, SubtypeIs("OpenType"));
        Assert.IsFalse(fontFile.Contains("/Filter", StringComparison.Ordinal));
        Assert.AreEqual(0x4F54544Fu, BinaryPrimitives.ReadUInt32BigEndian(StreamData(fontFile)));
    }

    [TestMethod]
    [Requirement("FR-PDF-182")]
    public void FullEmbedding_HasNoSubsetTag_AndWritingIsDeterministic()
    {
        var source = FontFace.LoadCff(TestCff.NameKeyed());
        byte[] Write()
        {
            var memory = new MemoryStream();
            using (var output = new CountingOutput(memory))
            {
                var writer = new PdfObjectWriter(output);
                PdfFont font = new PdfFontRegistry(writer).Use(source, PdfFontEmbedding.Full, [(uint)A]);
                new CffEmbedder().WriteFont(font, writer);
                output.Flush();
            }

            return memory.ToArray();
        }

        byte[] first = Write();

        CollectionAssert.AreEqual(first, Write());
        var objects = WrittenObjects.Parse(first);
        Match baseFont = BaseFont().Match(objects[objects.Order[0]]);
        Assert.AreEqual("TestFont", baseFont.Groups[1].Value);
    }

    [TestMethod]
    [Requirement("FR-PDF-182")]
    public void CanEmbed_AcceptsFacesWithACffTable_Only()
    {
        Assert.IsTrue(CffEmbedder.CanEmbed(FontFace.LoadCff(TestCff.NameKeyed())));
        Assert.IsTrue(CffEmbedder.CanEmbed(new StubFace(FontProgramFormat.Cff)));
        Assert.IsFalse(CffEmbedder.CanEmbed(new StubFace(FontProgramFormat.TrueType)));
        Assert.IsFalse(CffEmbedder.CanEmbed(new StubFace(FontProgramFormat.Cff2)));
    }

    // ------------------------------------------------------------------ the CIDSet of PDF/A-1 (T27.09.05, FR-PDF-209)

    [TestMethod]
    [Requirement("FR-PDF-209")]
    [DataRow(new[] { A, Acute, Aacute }, new byte[] { 0xF0 }, DisplayName = "the accented glyph with its parts")]
    [DataRow(new[] { B }, new byte[] { 0x88 }, DisplayName = "one glyph and .notdef")]
    [DataRow(new[] { Aacute, B }, new byte[] { 0xF8 }, DisplayName = "the parts of the accented glyph and the second glyph")]
    [DataRow(new[] { C }, new byte[] { 0x84 }, DisplayName = "placeholders below the last glyph are not present")]
    public void PdfA1Subset_CarriesTheCidsOfTheProgram(int[] shown, byte[] expectedBits)
    {
        WrittenObjects objects = WriteWithProfile(pdfAPart: 1, PdfFontEmbedding.Subset, shown);

        CollectionAssert.AreEqual(expectedBits, CidSetBytes(objects));
    }

    [TestMethod]
    [Requirement("FR-PDF-209")]
    [DataRow(0)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    public void OtherProfiles_WriteNoCidSet(int pdfAPart)
    {
        WrittenObjects objects = WriteWithProfile(pdfAPart, PdfFontEmbedding.Subset, [Aacute]);

        Assert.IsNull(CidSetObject(objects));
        Assert.AreEqual(4, objects.Count, "Type 0 font, CIDFont, descriptor and font file only.");
    }

    [TestMethod]
    [Requirement("FR-PDF-209")]
    [Requirement("FR-PDF-185")]
    public void PdfA1FullFont_WritesNoCidSet_AndHasNoSubsetTag()
    {
        WrittenObjects objects = WriteWithProfile(pdfAPart: 1, PdfFontEmbedding.Full, [A]);

        Assert.IsNull(CidSetObject(objects));
        StringAssert.Contains(objects[objects.Order[0]], "/BaseFont/TestFont");
    }

    // ------------------------------------------------------------------ helpers

    private static WrittenObjects WriteWithProfile(int pdfAPart, PdfFontEmbedding embedding, int[] shown)
    {
        var source = FontFace.LoadCff(TestCff.NameKeyed());
        var settings = new CffEmbedderSettings { MajorVersion = 1, MinorVersion = 4, PdfAPart = pdfAPart, Compress = false };
        return WrittenObjects.Capture(writer =>
        {
            PdfFont font = new PdfFontRegistry(writer).Use(source, embedding, [.. shown.Select(static g => (uint)g)]);
            new CffEmbedder(settings).WriteFont(font, writer);
        });
    }

    // The object number of the CIDSet in the descriptor of the first font, or null.
    private static int? CidSetObject(WrittenObjects objects)
    {
        string type0 = objects[objects.Order[0]];
        int cidFont = WrittenObjects.ReferencesAfter(type0, "DescendantFonts").Single();
        int descriptor = WrittenObjects.ReferenceAfter(objects[cidFont], "FontDescriptor")!.Value;
        return WrittenObjects.ReferenceAfter(objects[descriptor], "CIDSet");
    }

    private static byte[] CidSetBytes(WrittenObjects objects)
    {
        return StreamData(objects[CidSetObject(objects)!.Value]);
    }

    private static PdfFont Use(FontFace face, PdfFontEmbedding embedding, params int[] glyphs)
    {
        var registry = new PdfFontRegistry(new PdfObjectWriter(new CountingOutput(new MemoryStream())));
        return registry.Use(face, embedding, [.. glyphs.Select(static g => (uint)g)]);
    }

    private static void AssertOutlinesIdentical(FontFace source, FontFace converted, ushort[] glyphs)
    {
        Assert.AreEqual(source.UnitsPerEm, converted.UnitsPerEm);
        foreach (ushort glyph in glyphs)
        {
            string expected = source.GetOutline(glyph).Path.ToString();
            Assert.AreEqual(expected, converted.GetOutline(glyph).Path.ToString(), "outline of glyph " + glyph.ToString(CultureInfo.InvariantCulture));
            Assert.AreEqual(source.GetGlyphMetrics(glyph).Advance, converted.GetGlyphMetrics(glyph).Advance, "width of glyph " + glyph.ToString(CultureInfo.InvariantCulture));
        }
    }

    private static void AssertCidsAreGlyphIds(FontFace face)
    {
        for (int cid = 0; cid < face.GlyphCount; cid++)
        {
            Assert.IsTrue(face.TryGetGlyphByCid(cid, out ushort glyph), "CID " + cid.ToString(CultureInfo.InvariantCulture));
            Assert.AreEqual(cid, glyph);
        }
    }

    private static byte[] StreamData(string body)
    {
        int start = body.IndexOf("stream\n", StringComparison.Ordinal) + "stream\n".Length;
        int end = body.LastIndexOf("\nendstream", StringComparison.Ordinal);
        return Encoding.Latin1.GetBytes(body[start..end]);
    }

    private static byte[] Inflate(byte[] data)
    {
        using var input = new ZLibStream(new MemoryStream(data), CompressionMode.Decompress);
        var output = new MemoryStream();
        input.CopyTo(output);
        return output.ToArray();
    }

    private static Regex SubtypeIs(string subtype)
    {
        return Entry("Subtype", "/" + subtype);
    }

    private static Regex Entry(string key, string value)
    {
        return new Regex("/" + key + @"\s*" + Regex.Escape(value) + @"(?![A-Za-z0-9])", RegexOptions.CultureInvariant);
    }

    [GeneratedRegex(@"/BaseFont\s*/([^\s/<>\[\]()]+)")]
    private static partial Regex BaseFont();

    [GeneratedRegex(@"^[A-Z]{6}\+TestFont$")]
    private static partial Regex SubsetTagged();

    [GeneratedRegex(@"/CIDSystemInfo\s*<<\s*/Registry\s*\(Adobe\)\s*/Ordering\s*\(Identity\)\s*/Supplement\s*0\s*>>")]
    private static partial Regex CidSystemInfo();

    private sealed class StubFace(FontProgramFormat format) : IFontFaceRef
    {
        public FontProgram Program { get; } = FontProgram.Create(format, new byte[] { 1, 2, 3 });

        public FontFaceIdentity Identity => FontFaceIdentity.ForProgram("Stub", 400, FontFaceStretch.Normal, FontFaceStyle.Normal, 0, Program);

        public int UnitsPerEm => 1000;

        public int GlyphCount => 1;

        public FontFaceMetrics Metrics { get; } = new(0.8f, -0.2f, 0f);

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

    /// <summary>
    /// Writes small CFF fonts (Adobe Technical Note #5176) with Type 2 charstrings (#5177). DICT numbers use the five-byte form, so the
    /// Top DICT has the same length before and after its offsets are known.
    /// </summary>
    private static class TestCff
    {
        /// <summary>
        /// A name-keyed font: .notdef; A, which calls local subroutine 0; acute with the width 700; Aacute, A with acute moved by (50, 100)
        /// through <c>seac</c>; B with a curve from global subroutine 0; C, which no test shows. Default width 500, nominal width 600.
        /// </summary>
        public static byte[] NameKeyed()
        {
            byte[][] glyphs =
            [
                Cs(0, 0, "rmoveto", 500, 0, "rlineto", 0, 700, "rlineto", -500, 0, "rlineto", "endchar"),
                Cs(0, 0, "rmoveto", -107, "callsubr", "endchar"),
                Cs(100, 150, 650, "rmoveto", 100, 100, "rlineto", -50, 0, "rlineto", "endchar"),
                Cs(100, 50, 100, 0x41, 0xC2, "endchar"),
                Cs(-50, 0, 0, "rmoveto", 0, 700, "rlineto", -107, "callgsubr", "endchar"),
                Cs(0, 0, "rmoveto", 50, 50, "rlineto", "endchar"),
            ];

            // Charset format 0: the SIDs of glyphs 1 to 5.
            byte[] charset = [0, 0, 34, 0, 125, 1, 135, 0, 35, 0, 36];
            byte[] localSubrs = Index([Cs(400, 0, "rlineto", -200, 600, "rlineto", "return")]);
            byte[] globalSubrs = Index([Cs(300, 0, 100, -100, 0, -200, "rrcurveto", 100, -400, "rlineto", "return")]);
            return Font(["Aacute"], globalSubrs, charset, null, glyphs, null, [(500, 600, localSubrs)]);
        }

        /// <summary>A CID-keyed font (Adobe-Japan1-6 by its strings): CIDs 0, 100, 200 and 300 in Font DICTs 0, 1, 0 and 2.</summary>
        public static byte[] CidKeyed()
        {
            byte[][] glyphs =
            [
                Cs("endchar"),
                Cs(0, 0, "rmoveto", -107, "callsubr", "endchar"),
                Cs(0, 0, "rmoveto", 10, 10, "rlineto", "endchar"),
                Cs(0, 0, "rmoveto", -107, "callsubr", 20, 0, "rlineto", "endchar"),
            ];

            byte[] charset = [2, 0, 100, 0, 0, 0, 200, 0, 0, 1, 44, 0, 0];
            byte[] fdSelect = [0, 0, 1, 0, 2];
            byte[] subrs1 = Index([Cs(30, 30, "rlineto", "return")]);
            byte[] subrs2 = Index([Cs(0, 50, "rlineto", "return")]);
            return Font(["Adobe", "Japan1"], Index([]), charset, fdSelect, glyphs, (391, 392, 6), [(500, 600, []), (700, 600, subrs1), (900, 600, subrs2)]);
        }

        private static byte[] Font(string[] strings, byte[] globalSubrs, byte[] charset, byte[]? fdSelect, byte[][] glyphs, (int Registry, int Ordering, int Supplement)? ros, (int Default, int Nominal, byte[] Subrs)[] privates)
        {
            byte[] header = [1, 0, 4, 4];
            byte[] names = Index([Encoding.ASCII.GetBytes("TestFont")]);
            byte[] stringIndex = Index([.. strings.Select(static s => Encoding.ASCII.GetBytes(s))]);
            byte[] charStrings = Index(glyphs);
            bool cid = ros is not null;

            byte[] Top(int charsetOffset, int charStringsOffset, int fdSelectOffset, int fdArrayOffset, int privateLength, int privateOffset)
            {
                var top = new List<byte>();
                if (ros is { } r)
                {
                    top.AddRange([.. Int(r.Registry), .. Int(r.Ordering), .. Int(r.Supplement), 12, 30]);
                }

                top.AddRange([.. Int(-50), .. Int(-250), .. Int(900), .. Int(950), 5]);
                top.AddRange([.. Int(charsetOffset), 15, .. Int(charStringsOffset), 17]);
                if (cid)
                {
                    top.AddRange([.. Int(fdSelectOffset), 12, 37, .. Int(fdArrayOffset), 12, 36]);
                }
                else
                {
                    top.AddRange([.. Int(privateLength), .. Int(privateOffset), 18]);
                }

                return [.. top];
            }

            byte[] Private(int defaultWidth, int nominalWidth, bool hasSubrs)
            {
                byte[] widths = [.. Int(defaultWidth), 20, .. Int(nominalWidth), 21];
                return hasSubrs ? [.. widths, .. Int(widths.Length + 6), 19] : widths;
            }

            int topIndexLength = Index([Top(0, 0, 0, 0, 0, 0)]).Length;
            int position = header.Length + names.Length + topIndexLength + stringIndex.Length + globalSubrs.Length;
            int charsetOffset = position;
            position += charset.Length;
            int fdSelectOffset = position;
            position += fdSelect?.Length ?? 0;
            int charStringsOffset = position;
            position += charStrings.Length;

            var tail = new List<byte>();
            int fdArrayOffset = 0;
            int privateOffset = 0;
            int privateLength = 0;
            if (cid)
            {
                int fdArrayLength = Index([.. privates.Select(static _ => FontDict(0, 0))]).Length;
                fdArrayOffset = position;
                int privatePosition = position + fdArrayLength;
                var fontDicts = new List<byte[]>();
                var privateBytes = new List<byte>();
                foreach ((int defaultWidth, int nominalWidth, byte[] subrs) in privates)
                {
                    byte[] dict = Private(defaultWidth, nominalWidth, subrs.Length > 0);
                    fontDicts.Add(FontDict(dict.Length, privatePosition + privateBytes.Count));
                    privateBytes.AddRange(dict);
                    privateBytes.AddRange(subrs);
                }

                tail.AddRange(Index(fontDicts));
                tail.AddRange(privateBytes);
            }
            else
            {
                byte[] dict = Private(privates[0].Default, privates[0].Nominal, privates[0].Subrs.Length > 0);
                privateOffset = position;
                privateLength = dict.Length;
                tail.AddRange(dict);
                tail.AddRange(privates[0].Subrs);
            }

            byte[] topDict = Top(charsetOffset, charStringsOffset, fdSelectOffset, fdArrayOffset, privateLength, privateOffset);
            return [.. header, .. names, .. Index([topDict]), .. stringIndex, .. globalSubrs, .. charset, .. fdSelect ?? [], .. charStrings, .. tail];
        }

        private static byte[] FontDict(int privateLength, int privateOffset)
        {
            return [.. Int(privateLength), .. Int(privateOffset), 18];
        }

        private static byte[] Int(int value)
        {
            return [29, (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];
        }

        private static byte[] Index(IReadOnlyList<byte[]> items)
        {
            if (items.Count == 0)
            {
                return [0, 0];
            }

            var bytes = new List<byte> { (byte)(items.Count >> 8), (byte)items.Count, 4 };
            int offset = 1;
            for (int i = 0; i <= items.Count; i++)
            {
                bytes.AddRange([(byte)(offset >> 24), (byte)(offset >> 16), (byte)(offset >> 8), (byte)offset]);
                offset += i < items.Count ? items[i].Length : 0;
            }

            foreach (byte[] item in items)
            {
                bytes.AddRange(item);
            }

            return [.. bytes];
        }

        // Charstring tokens: integers in the shortest form, operators by name.
        private static byte[] Cs(params object[] tokens)
        {
            var bytes = new List<byte>();
            foreach (object token in tokens)
            {
                if (token is int value)
                {
                    if (value is >= -107 and <= 107)
                    {
                        bytes.Add((byte)(value + 139));
                    }
                    else if (value is >= 108 and <= 1131)
                    {
                        bytes.AddRange([(byte)(((value - 108) >> 8) + 247), (byte)(value - 108)]);
                    }
                    else if (value is >= -1131 and <= -108)
                    {
                        bytes.AddRange([(byte)(((-value - 108) >> 8) + 251), (byte)(-value - 108)]);
                    }
                    else
                    {
                        bytes.AddRange([28, (byte)(value >> 8), (byte)value]);
                    }

                    continue;
                }

                bytes.Add((string)token switch
                {
                    "rlineto" => 5,
                    "rrcurveto" => 8,
                    "callsubr" => 10,
                    "return" => 11,
                    "endchar" => 14,
                    "rmoveto" => 21,
                    "callgsubr" => 29,
                    _ => throw new ArgumentException("Unknown operator " + token, nameof(tokens)),
                });
            }

            return [.. bytes];
        }
    }

    /// <summary>Reads the structures of a CFF font that the tests check (TN5176 sections 5 to 19), with no code of the library.</summary>
    private sealed class CffReader
    {
        private readonly byte[] _data;
        private readonly List<byte[]> _strings;

        private CffReader(byte[] data)
        {
            _data = data;
            int position = data[2];
            List<byte[]> names = ReadIndex(ref position);
            Name = Encoding.ASCII.GetString(names[0]);
            byte[] topBytes = ReadIndex(ref position)[0];
            (Top, TopOperators) = ReadDict(topBytes);
            _strings = ReadIndex(ref position);

            int charStrings = (int)Top[CharStringsOperator][0];
            CharStrings = ReadIndex(ref charStrings);
            GlyphCount = CharStrings.Count;
            Cids = ReadCharset((int)Top[CharsetOperator][0], GlyphCount);
            if (Top.TryGetValue(FdArrayOperator, out double[]? fdArray))
            {
                int at = (int)fdArray[0];
                FontDicts = [.. ReadIndex(ref at).Select(static d => ReadDict(d).Dict)];
                FontDictIndices = ReadFdSelect((int)Top[FdSelectOperator][0], GlyphCount);
            }
            else
            {
                FontDicts = [];
                FontDictIndices = [];
            }
        }

        public string Name { get; }

        public Dictionary<int, double[]> Top { get; }

        public List<int> TopOperators { get; }

        public List<byte[]> CharStrings { get; }

        public int GlyphCount { get; }

        public int[] Cids { get; }

        public List<Dictionary<int, double[]>> FontDicts { get; }

        public int[] FontDictIndices { get; }

        public static CffReader Read(byte[] data)
        {
            Assert.AreEqual(1, data[0], "major version");
            return new CffReader(data);
        }

        public string? String(double sid)
        {
            int index = (int)sid - 391;
            return index >= 0 && index < _strings.Count ? Encoding.ASCII.GetString(_strings[index]) : null;
        }

        private static (Dictionary<int, double[]> Dict, List<int> Operators) ReadDict(byte[] bytes)
        {
            var dict = new Dictionary<int, double[]>();
            var operators = new List<int>();
            var operands = new List<double>();
            int i = 0;
            while (i < bytes.Length)
            {
                byte b0 = bytes[i++];
                if (b0 <= 21)
                {
                    int op = b0 == 12 ? 0x0C00 + bytes[i++] : b0;
                    dict[op] = [.. operands];
                    operators.Add(op);
                    operands.Clear();
                }
                else if (b0 == 28)
                {
                    operands.Add((short)((bytes[i] << 8) | bytes[i + 1]));
                    i += 2;
                }
                else if (b0 == 29)
                {
                    operands.Add(BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(i)));
                    i += 4;
                }
                else if (b0 == 30)
                {
                    var text = new StringBuilder();
                    bool done = false;
                    while (!done)
                    {
                        byte pair = bytes[i++];
                        foreach (int nibble in new[] { pair >> 4, pair & 0x0F })
                        {
                            switch (nibble)
                            {
                                case <= 9:
                                    text.Append((char)('0' + nibble));
                                    break;
                                case 0x0A:
                                    text.Append('.');
                                    break;
                                case 0x0B:
                                    text.Append('E');
                                    break;
                                case 0x0C:
                                    text.Append("E-");
                                    break;
                                case 0x0E:
                                    text.Append('-');
                                    break;
                                case 0x0F:
                                    done = true;
                                    break;
                            }

                            if (done)
                            {
                                break;
                            }
                        }
                    }

                    operands.Add(double.Parse(text.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture));
                }
                else if (b0 <= 246)
                {
                    operands.Add(b0 - 139);
                }
                else if (b0 <= 250)
                {
                    operands.Add(((b0 - 247) * 256) + bytes[i++] + 108);
                }
                else
                {
                    operands.Add((-(b0 - 251) * 256) - bytes[i++] - 108);
                }
            }

            return (dict, operators);
        }

        private List<byte[]> ReadIndex(ref int position)
        {
            int count = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(position));
            if (count == 0)
            {
                position += 2;
                return [];
            }

            int offSize = _data[position + 2];
            int offsets = position + 3;
            int dataStart = offsets + ((count + 1) * offSize) - 1;
            int Offset(int i)
            {
                int value = 0;
                for (int b = 0; b < offSize; b++)
                {
                    value = (value << 8) | _data[offsets + (i * offSize) + b];
                }

                return value;
            }

            var items = new List<byte[]>(count);
            for (int i = 0; i < count; i++)
            {
                items.Add(_data[(dataStart + Offset(i))..(dataStart + Offset(i + 1))]);
            }

            position = dataStart + Offset(count);
            return items;
        }

        private int[] ReadCharset(int offset, int glyphCount)
        {
            int[] ids = new int[glyphCount];
            int format = _data[offset];
            int position = offset + 1;
            int glyph = 1;
            while (glyph < glyphCount)
            {
                int first = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(position));
                if (format == 0)
                {
                    ids[glyph++] = first;
                    position += 2;
                    continue;
                }

                int left = format == 1 ? _data[position + 2] : BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(position + 2));
                position += format == 1 ? 3 : 4;
                for (int k = 0; k <= left && glyph < glyphCount; k++)
                {
                    ids[glyph++] = first + k;
                }
            }

            return ids;
        }

        private int[] ReadFdSelect(int offset, int glyphCount)
        {
            int[] fds = new int[glyphCount];
            if (_data[offset] == 0)
            {
                for (int glyph = 0; glyph < glyphCount; glyph++)
                {
                    fds[glyph] = _data[offset + 1 + glyph];
                }

                return fds;
            }

            Assert.AreEqual(3, _data[offset], "FDSelect format");
            int ranges = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(offset + 1));
            for (int r = 0; r < ranges; r++)
            {
                int at = offset + 3 + (3 * r);
                int first = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(at));
                int next = BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(at + 3));
                for (int glyph = first; glyph < next && glyph < glyphCount; glyph++)
                {
                    fds[glyph] = _data[at + 2];
                }
            }

            return fds;
        }
    }
}
