// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Fonts;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Tests.Fonts;

/// <summary>
/// Tests of the TrueType embedder (T27.09.02, FR-PDF-181, FR-PDF-183, FR-PDF-184, FR-PDF-208, FR-PDF-211): the objects of a CIDFontType2 font,
/// the validity of the embedded program by reading it back, composite glyph closure, the extraction of a face from a collection, the static
/// instance of a variable face, and the failure paths PS2718 and PS2719.
/// </summary>
/// <remarks>
/// The fonts are written byte by byte by <see cref="SyntheticTrueTypeFont"/>, so every glyph, advance and name is known. The expected values
/// (the points of a varied glyph, the widths, the tag) are worked out by hand from those numbers and the rules of the specification, never
/// from the embedder.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class TrueTypeEmbedderTests
{
    private const int TypeZeroObject = 3;
    private const int CidFontObject = 4;
    private const int DescriptorObject = 5;
    private const int FontFileObject = 6;
    private const int ToUnicodeObject = 7;

    private static readonly VariationCoordinates s_halfWeight = VariationCoordinates.FromNormalized([8192]);

    // Stands for a face whose program is the given bytes; the registry only needs the identity and the glyph count.
    private sealed class StubFace : IFontFaceRef
    {
        public StubFace(byte[] program, int glyphCount = 10, int faceIndex = 0)
        {
            Program = FontProgram.Create(FontProgramFormat.TrueType, program);
            Identity = FontFaceIdentity.ForProgram("Stub", 400, FontFaceStretch.Normal, FontFaceStyle.Normal, faceIndex, Program);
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

    // A document that holds only fonts: the object layer over a memory stream, the registry and the embedder under test.
    private sealed class FontDocument : IDisposable
    {
        private readonly MemoryStream _stream = new();

        public FontDocument(Func<FontFace, SubsetRequest, FontSubset>? subsetter = null, bool compress = false, Func<FontFace, VariationCoordinates, FontFace>? instancer = null)
        {
            Objects = new PdfObjectWriter(new CountingOutput(_stream));
            Registry = new PdfFontRegistry(Objects, instancer);
            Embedder = new TrueTypeEmbedder(new DiagnosticsReporter(Sink), compress ? PdfStreamFilter.Flate : PdfStreamFilter.None, subsetter: subsetter);
            Registry.BodyWriter = Embedder;
        }

        public RecordingDiagnosticsSink Sink { get; } = new();

        public PdfObjectWriter Objects { get; }

        public PdfFontRegistry Registry { get; }

        public TrueTypeEmbedder Embedder { get; }

        public PdfFont Use(IFontFaceRef face, PdfFontEmbedding embedding, VariationCoordinates variation, params int[] glyphs)
        {
            return Registry.Use(face, embedding, [.. glyphs.Select(static g => (uint)g)], variation);
        }

        public PdfFont Use(IFontFaceRef face, PdfFontEmbedding embedding, params int[] glyphs)
        {
            return Use(face, embedding, default, glyphs);
        }

        public void Dispose()
        {
            _stream.Dispose();
        }

        public byte[] Finish()
        {
            Registry.WriteBodies();
            Objects.Output.Flush();
            return _stream.ToArray();
        }
    }

    private static FontFace LoadFace(byte[] font, int faceIndex = 0)
    {
        IReadOnlyList<FontFace> faces = FontFace.Load(font);
        return faces[faceIndex];
    }

    // The decoded data of a stream object.
    private static byte[] StreamData(byte[] file, int objectNumber)
    {
        return ExportedPdf.TopLevelStreams(file).Single(s => s.Number == objectNumber).Data;
    }

    // Reads an embedded program back and forces every table to be read, so that a wrong checksum or table fault is reported.
    private static FontFace ReadBack(byte[] program, RecordingDiagnosticsSink sink)
    {
        FontFace face = FontFace.Load(program, new FontLoadOptions { Diagnostics = sink }).Single();
        for (int glyph = 0; glyph < face.GlyphCount; glyph++)
        {
            _ = face.GetOutline((ushort)glyph);
            _ = face.GetGlyphMetrics((ushort)glyph);
        }

        return face;
    }

    private static HashSet<(float X, float Y)> PointsOf(FontFace face, int glyph, VariationCoordinates variation = default)
    {
        HashSet<(float X, float Y)> points = [];
        foreach (System.Numerics.Vector2 p in face.GetOutline((ushort)glyph, variation).Path.Points)
        {
            _ = points.Add((p.X, p.Y));
        }

        return points;
    }

    // The tokens of PDF text with the delimiters split off, so that the assertions do not depend on the spacing of the writer.
    private static string[] Tokens(string text)
    {
        string spaced = DelimiterPattern().Replace(text, " $0 ");
        return spaced.Split([' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries);
    }

    private static string Flat(string text)
    {
        return string.Join(' ', Tokens(text));
    }

    [GeneratedRegex("<<|>>|\\[|\\]|/|\\(|\\)", RegexOptions.CultureInvariant)]
    private static partial Regex DelimiterPattern();

    private static string BaseFont(string body)
    {
        return Regex.Match(body, "/BaseFont\\s*/([^\\s/<>\\[\\]()]+)", RegexOptions.CultureInvariant).Groups[1].Value;
    }

    // ------------------------------------------------------------------ the objects of a CIDFontType2 font

    [TestMethod]
    [Requirement("FR-PDF-181")]
    [Requirement("FR-PDF-183")]
    [Requirement("FR-PDF-184")]
    public void Subset_WritesType0FontCidFontDescriptorAndFontFile2()
    {
        FontFace face = LoadFace(SyntheticTrueTypeFont.Build());
        using FontDocument document = new(compress: true);
        PdfFont font = document.Use(face, PdfFontEmbedding.Subset, 1, 4);

        byte[] file = document.Finish();

        Assert.AreEqual(TypeZeroObject, font.ObjectNumber);
        string type0 = Flat(ExportedPdf.ObjectBody(file, TypeZeroObject));
        string cidFont = Flat(ExportedPdf.ObjectBody(file, CidFontObject));
        string descriptor = Flat(ExportedPdf.ObjectBody(file, DescriptorObject));
        string name = BaseFont(ExportedPdf.ObjectBody(file, TypeZeroObject));

        Assert.IsTrue(Regex.IsMatch(name, "^[A-Z]{6}\\+Synth-Regular$", RegexOptions.CultureInvariant), name);
        Assert.AreEqual("<< / Type / Font / Subtype / Type0 / BaseFont / " + name + " / Encoding / Identity-H / DescendantFonts [ 4 0 R ] >>", type0);
        StringAssert.StartsWith(cidFont, "<< / Type / Font / Subtype / CIDFontType2 / BaseFont / " + name + " / CIDSystemInfo << / Registry ( Adobe ) / Ordering ( Identity ) / Supplement 0 >> / FontDescriptor 5 0 R / CIDToGIDMap / Identity / DW ");
        StringAssert.StartsWith(descriptor, "<< / Type / FontDescriptor / FontName / " + name + " / Flags 4 ");
        StringAssert.EndsWith(descriptor, "/ FontFile2 6 0 R >>");

        (int Number, string Dictionary, byte[] Data) program = ExportedPdf.TopLevelStreams(file).Single();
        Assert.AreEqual(FontFileObject, program.Number);
        StringAssert.Contains(program.Dictionary, "/FlateDecode");
        Assert.AreEqual(program.Data.Length, int.Parse(Regex.Match(program.Dictionary, "/Length1 (\\d+)", RegexOptions.CultureInvariant).Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
        CollectionAssert.AreEqual(new byte[] { 0, 1, 0, 0 }, program.Data[..4]);
        Assert.AreEqual(1, ExportedPdf.TopLevelStreams(file).Count);
    }

    [TestMethod]
    [Requirement("FR-PDF-181")]
    [Requirement("FR-PDF-184")]
    public void Subset_ReadsBackAsAFaceThatKeepsGlyphIds_AndEmptiesTheOthers()
    {
        FontFace original = LoadFace(SyntheticTrueTypeFont.Build());
        using FontDocument document = new();
        document.Use(original, PdfFontEmbedding.Subset, 6);

        byte[] file = document.Finish();

        RecordingDiagnosticsSink sink = new();
        FontFace subset = ReadBack(StreamData(file, FontFileObject), sink);
        sink.AssertNone();
        Assert.AreEqual(7, subset.GlyphCount, "The subset ends at the highest kept glyph, 6.");
        CollectionAssert.AreEquivalent(PointsOf(original, 6).ToArray(), PointsOf(subset, 6).ToArray());
        Assert.IsNotEmpty(PointsOf(subset, 6));
        Assert.IsNotEmpty(PointsOf(subset, 0), "Glyph 0 is always kept.");
        foreach (int glyph in new[] { 1, 2, 3, 4, 5 })
        {
            Assert.IsTrue(subset.GetOutline((ushort)glyph).IsEmpty, "glyph " + glyph);
        }

        Assert.AreEqual(600, subset.GetGlyphMetrics(6).Advance);
    }

    [TestMethod]
    [Requirement("FR-PDF-184")]
    public void Subset_KeepsTheComponentsOfACompositeGlyph()
    {
        FontFace original = LoadFace(SyntheticTrueTypeFont.Build());
        using FontDocument document = new();

        // Glyph 3 is a composite of glyph 1 at (0, 0) and glyph 2 at (100, 50); only glyph 3 is shown.
        document.Use(original, PdfFontEmbedding.Subset, 3);
        byte[] file = document.Finish();

        FontFace subset = ReadBack(StreamData(file, FontFileObject), new RecordingDiagnosticsSink());
        Assert.AreEqual(4, subset.GlyphCount);
        HashSet<(float X, float Y)> expectedComposite =
        [
            (0, 0), (250, 700), (500, 0),
            (150, 50), (150, 750), (550, 750), (550, 50),
        ];
        Assert.IsTrue(expectedComposite.SetEquals(PointsOf(subset, 3)));
        Assert.IsTrue(new HashSet<(float X, float Y)> { (0, 0), (250, 700), (500, 0) }.SetEquals(PointsOf(subset, 1)), "The component A is kept.");
        Assert.IsTrue(new HashSet<(float X, float Y)> { (50, 0), (50, 700), (450, 700), (450, 0) }.SetEquals(PointsOf(subset, 2)), "The component B is kept.");
    }

    [TestMethod]
    [Requirement("FR-PDF-184")]
    public void Subset_KeepsTheTablesThatAGlyphProgramNeeds()
    {
        FontFace original = LoadFace(SyntheticTrueTypeFont.Build());
        using FontDocument document = new();
        document.Use(original, PdfFontEmbedding.Subset, 1);

        FontFace subset = LoadFace(StreamData(document.Finish(), FontFileObject));

        foreach (string tag in new[] { "head", "hhea", "maxp", "hmtx", "loca", "glyf" })
        {
            Assert.IsFalse(subset.GetTable(OpenTypeTag.Create(tag)).IsEmpty, tag);
        }
    }

    // ------------------------------------------------------------------ full embedding and collections

    [TestMethod]
    [Requirement("FR-PDF-185")]
    [Requirement("FR-PDF-181")]
    public void FullEmbedding_WritesTheWholeProgramWithoutATag()
    {
        byte[] bytes = SyntheticTrueTypeFont.Build();
        using FontDocument document = new();
        document.Use(LoadFace(bytes), PdfFontEmbedding.Full, 1);

        byte[] file = document.Finish();

        Assert.AreEqual("Synth-Regular", BaseFont(ExportedPdf.ObjectBody(file, TypeZeroObject)));
        Assert.AreEqual("Synth-Regular", BaseFont(ExportedPdf.ObjectBody(file, CidFontObject)));
        CollectionAssert.AreEqual(bytes, StreamData(file, FontFileObject));
    }

    [TestMethod]
    [Requirement("FR-PDF-185")]
    [Requirement("FR-PDF-211")]
    public void CollectionFace_IsEmbeddedAsAStandaloneFontOfThatFace()
    {
        byte[] collection = SyntheticTrueTypeFont.Collection(
            SyntheticTrueTypeFont.Build("Face0-Regular", "Face0"),
            SyntheticTrueTypeFont.Build("Face1-Bold", "Face1", weight: 700));
        IReadOnlyList<FontFace> faces = FontFace.Load(collection);
        Assert.AreEqual(2, faces.Count);
        using FontDocument subsetDocument = new();
        subsetDocument.Use(faces[1], PdfFontEmbedding.Subset, 1);
        using FontDocument fullDocument = new();
        fullDocument.Use(faces[1], PdfFontEmbedding.Full, 1);

        byte[] subsetFile = subsetDocument.Finish();
        byte[] fullFile = fullDocument.Finish();

        byte[] subsetProgram = StreamData(subsetFile, FontFileObject);
        byte[] fullProgram = StreamData(fullFile, FontFileObject);
        CollectionAssert.AreEqual(new byte[] { 0, 1, 0, 0 }, subsetProgram[..4], "A subset is a standalone sfnt, not a collection.");
        CollectionAssert.AreEqual(new byte[] { 0, 1, 0, 0 }, fullProgram[..4], "A full embedding of a collection face is standalone too.");
        Assert.AreEqual("Face1", LoadFace(subsetProgram).FamilyName);
        Assert.AreEqual("Face1", LoadFace(fullProgram).FamilyName);
        Assert.AreEqual(10, LoadFace(fullProgram).GlyphCount);
        StringAssert.EndsWith(BaseFont(ExportedPdf.ObjectBody(subsetFile, TypeZeroObject)), "+Face1-Bold");
        Assert.AreEqual("Face1-Bold", BaseFont(ExportedPdf.ObjectBody(fullFile, TypeZeroObject)));
    }

    // ------------------------------------------------------------------ variable instances

    [TestMethod]
    [Requirement("FR-PDF-211")]
    public void VariableInstance_IsEmbeddedAsAStaticFontAtTheRunsAxisValues()
    {
        FontFace face = LoadFace(SyntheticTrueTypeFont.Build(variable: true));
        Assert.HasCount(1, face.Axes);
        using FontDocument document = new(compress: true);
        document.Use(face, PdfFontEmbedding.Subset, s_halfWeight, 1, 2, 3);

        byte[] file = document.Finish();

        RecordingDiagnosticsSink sink = new();
        FontFace instance = ReadBack(StreamData(file, FontFileObject), sink);
        sink.AssertNone();
        Assert.IsEmpty(instance.Axes, "The instance is a static font.");
        foreach (string tag in new[] { "fvar", "gvar", "avar", "HVAR", "MVAR" })
        {
            Assert.IsTrue(instance.GetTable(OpenTypeTag.Create(tag)).IsEmpty, tag);
        }

        // Glyph A has the deltas (0, 0), (40, 20), (100, 0) and the advance delta 100 at the peak; half way they are (0, 0), (20, 10), (50, 0) and 50.
        Assert.IsTrue(new HashSet<(float X, float Y)> { (0, 0), (270, 710), (550, 0) }.SetEquals(PointsOf(instance, 1)));
        Assert.AreEqual(650, instance.GetGlyphMetrics(1).Advance);
        Assert.AreEqual(600, instance.GetGlyphMetrics(2).Advance, "Glyph B does not vary.");

        // The composite is flattened from the varied A and B at (100, 50).
        HashSet<(float X, float Y)> expectedComposite =
        [
            (0, 0), (270, 710), (550, 0),
            (150, 50), (150, 750), (550, 750), (550, 50),
        ];
        Assert.IsTrue(expectedComposite.SetEquals(PointsOf(instance, 3)));
        Assert.AreEqual(4, instance.GlyphCount);

        // The widths of the font dictionary are those of the instance: DW is the most frequent width, the smallest on a tie.
        string cidFont = Flat(ExportedPdf.ObjectBody(file, CidFontObject));
        StringAssert.EndsWith(cidFont, "/ DW 600 / W [ 1 [ 650 ] 3 [ 700 ] ] >>");
    }

    [TestMethod]
    [Requirement("FR-PDF-211")]
    public void VariableFaceAtTheDefaultInstance_IsEmbeddedAsTheDefaultOutlinesWithoutVariationTables()
    {
        FontFace face = LoadFace(SyntheticTrueTypeFont.Build(variable: true));
        using FontDocument document = new();
        document.Use(face, PdfFontEmbedding.Subset, 1);

        FontFace subset = ReadBack(StreamData(document.Finish(), FontFileObject), new RecordingDiagnosticsSink());

        Assert.IsEmpty(subset.Axes);
        Assert.IsTrue(subset.GetTable(OpenTypeTag.Create("gvar")).IsEmpty);
        Assert.IsTrue(new HashSet<(float X, float Y)> { (0, 0), (250, 700), (500, 0) }.SetEquals(PointsOf(subset, 1)));
        Assert.AreEqual(600, subset.GetGlyphMetrics(1).Advance);
    }

    [TestMethod]
    [Requirement("FR-PDF-211")]
    [Requirement("FR-PDF-185")]
    public void VariableInstance_InFullMode_HasEveryGlyphAndNoTag()
    {
        FontFace face = LoadFace(SyntheticTrueTypeFont.Build(variable: true));
        using FontDocument document = new();
        document.Use(face, PdfFontEmbedding.Full, s_halfWeight, 2);

        byte[] file = document.Finish();

        FontFace instance = ReadBack(StreamData(file, FontFileObject), new RecordingDiagnosticsSink());
        Assert.AreEqual(10, instance.GlyphCount);
        Assert.IsEmpty(instance.Axes);
        Assert.IsTrue(new HashSet<(float X, float Y)> { (0, 0), (270, 710), (550, 0) }.SetEquals(PointsOf(instance, 1)), "Glyphs that no page shows are in a full font.");
        Assert.AreEqual(650, instance.GetGlyphMetrics(1).Advance);
        Assert.AreEqual("Synth-Regular", BaseFont(ExportedPdf.ObjectBody(file, TypeZeroObject)));
        Assert.IsTrue(new HashSet<(float X, float Y)> { (0, 0), (250, 500), (500, 0) }.SetEquals(PointsOf(instance, 4)), "A curve keeps its off-curve point.");
        Assert.IsTrue(instance.GetOutline(5).IsEmpty, "A space has no outline.");
        Assert.AreEqual(300, instance.GetGlyphMetrics(5).Advance);
    }

    [TestMethod]
    [Requirement("FR-PDF-211")]
    public void LargeVariableInstance_UsesLongGlyphOffsets_AndKeepsEveryOutline()
    {
        // 600 glyphs of 120 points each are about 400 KB of outlines, which a short loca (offsets up to 128 KB) cannot address.
        var glyphs = new SyntheticGlyph[600];
        SyntheticTrueTypeFont.StandardGlyphs.CopyTo(glyphs, 0);
        for (int g = SyntheticTrueTypeFont.StandardGlyphs.Length; g < glyphs.Length; g++)
        {
            int radius = 300 + (g % 100);
            SyntheticPoint[] ring = [.. Enumerable.Range(0, 120).Select(i => new SyntheticPoint(
                500 + (int)Math.Round(radius * Math.Cos(i * Math.PI / 60), MidpointRounding.AwayFromZero),
                500 + (int)Math.Round(radius * Math.Sin(i * Math.PI / 60), MidpointRounding.AwayFromZero)))];
            glyphs[g] = new SyntheticGlyph(400 + (g % 7), [ring]);
        }

        FontFace face = LoadFace(SyntheticTrueTypeFont.Build(variable: true, glyphs: glyphs));
        using FontDocument document = new();
        document.Use(face, PdfFontEmbedding.Full, s_halfWeight, 1);

        byte[] program = StreamData(document.Finish(), FontFileObject);

        FontFace instance = ReadBack(program, new RecordingDiagnosticsSink());
        Assert.AreEqual(600, instance.GlyphCount);
        Assert.AreEqual(1, System.Buffers.Binary.BinaryPrimitives.ReadInt16BigEndian(instance.GetTable(OpenTypeTag.Create("head")).Span[50..]), "indexToLocFormat is long.");
        foreach (int g in new[] { 10, 11, 345, 599 })
        {
            Assert.IsTrue(PointsOf(face, g).SetEquals(PointsOf(instance, g)), "glyph " + g);
            Assert.AreEqual(glyphs[g].Advance, instance.GetGlyphMetrics((ushort)g).Advance);
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-211")]
    public void TwoInstancesOfOneVariableFace_AreTwoFontsWithTheirOwnPrograms()
    {
        FontFace face = LoadFace(SyntheticTrueTypeFont.Build(variable: true));
        using FontDocument document = new();
        PdfFont regular = document.Use(face, PdfFontEmbedding.Subset, 1);
        PdfFont heavy = document.Use(face, PdfFontEmbedding.Subset, VariationCoordinates.FromNormalized([VariationCoordinates.One]), 1);

        byte[] file = document.Finish();

        Assert.AreNotSame(regular, heavy);
        int heavyType0 = heavy.ObjectNumber;
        string regularName = BaseFont(ExportedPdf.ObjectBody(file, regular.ObjectNumber));
        string heavyName = BaseFont(ExportedPdf.ObjectBody(file, heavyType0));
        Assert.AreNotEqual(regularName, heavyName, "The coordinates are part of the identity, so the tags differ.");
        List<(int Number, string Dictionary, byte[] Data)> programs = ExportedPdf.TopLevelStreams(file);
        Assert.HasCount(2, programs);
        FontFace first = ReadBack(programs[0].Data, new RecordingDiagnosticsSink());
        FontFace second = ReadBack(programs[1].Data, new RecordingDiagnosticsSink());
        Assert.IsTrue(new HashSet<(float X, float Y)> { (0, 0), (250, 700), (500, 0) }.SetEquals(PointsOf(first, 1)));
        Assert.IsTrue(new HashSet<(float X, float Y)> { (0, 0), (290, 720), (600, 0) }.SetEquals(PointsOf(second, 1)));
        Assert.AreEqual(700, second.GetGlyphMetrics(1).Advance);
    }

    // ------------------------------------------------------------------ failure paths

    [TestMethod]
    [Requirement("FR-PDF-208")]
    public void SubsettingFailure_EmbedsTheFontInFull_AndReportsPS2718()
    {
        byte[] bytes = SyntheticTrueTypeFont.Build();
        using FontDocument document = new(static (_, _) => throw new InvalidOperationException("The subset font could not be read back."));
        document.Use(LoadFace(bytes), PdfFontEmbedding.Subset, 1, 2);

        byte[] file = document.Finish();

        document.Sink.AssertCodes("PS2718");
        document.Sink.AssertSeverity("PS2718", DiagnosticSeverity.Warning);
        CollectionAssert.AreEqual(bytes, StreamData(file, FontFileObject));
        Assert.AreEqual("Synth-Regular", BaseFont(ExportedPdf.ObjectBody(file, TypeZeroObject)), "The full font has no subset tag.");
    }

    [TestMethod]
    [Requirement("FR-PDF-208")]
    public void SubsettingFailureOfSeveralFonts_IsReportedForEachFont()
    {
        using FontDocument document = new(static (_, _) => throw new NotSupportedException("Faces with CFF2 outlines cannot be subset yet."));
        document.Use(LoadFace(SyntheticTrueTypeFont.Build("One-Regular", "One")), PdfFontEmbedding.Subset, 1);
        document.Use(LoadFace(SyntheticTrueTypeFont.Build("Two-Regular", "Two")), PdfFontEmbedding.Subset, 1);

        _ = document.Finish();

        document.Sink.AssertCodes("PS2718", "PS2718");
    }

    [TestMethod]
    [Requirement("FR-PDF-208")]
    [Requirement("FR-PDF-211")]
    public void InstanceThatCannotBeBuilt_EmbedsTheProgramInFull_AndReportsPS2718()
    {
        // The static instancer of chapter 12 cannot make the instance (the seam of the registry throws), so the registry keeps the variable face and
        // the embedder tries its own instance builder. At the peak the x delta of the second point is 32,767, which puts the coordinate beyond 16
        // bits, so that builder fails as well.
        SyntheticGlyph[] glyphs = [.. SyntheticTrueTypeFont.StandardGlyphs];
        glyphs[1] = glyphs[1] with { Variation = new SyntheticVariation([0, 32767, 0, 0, 0, 0, 0], [0, 0, 0, 0, 0, 0, 0]) };
        byte[] bytes = SyntheticTrueTypeFont.Build(variable: true, glyphs: glyphs);
        using FontDocument document = new(instancer: static (_, _) => throw new InvalidOperationException("The instance could not be read back."));
        document.Use(LoadFace(bytes), PdfFontEmbedding.Subset, VariationCoordinates.FromNormalized([VariationCoordinates.One]), 1);

        byte[] file = document.Finish();

        document.Sink.AssertCodes("PS2718");
        CollectionAssert.AreEqual(bytes, StreamData(file, FontFileObject));
    }

    [TestMethod]
    [Requirement("FR-PDF-208")]
    public void UnreadableProgram_IsRefused_AndReportedOncePerFace_WithPS2719()
    {
        using FontDocument document = new();
        StubFace garbage = new(Encoding.ASCII.GetBytes("this is not a font program"));
        StubFace sameBytes = new(Encoding.ASCII.GetBytes("this is not a font program"));
        StubFace truncated = new(SyntheticTrueTypeFont.Build()[..200]);

        Assert.IsFalse(document.Embedder.TryOpen(garbage, out FontFace? first));
        Assert.IsFalse(document.Embedder.TryOpen(sameBytes, out FontFace? second));
        Assert.IsFalse(document.Embedder.TryOpen(truncated, out FontFace? third));

        Assert.IsNull(first);
        Assert.IsNull(second);
        Assert.IsNull(third);
        document.Sink.AssertCodes("PS2719", "PS2719");
        document.Sink.AssertSeverity("PS2719", DiagnosticSeverity.Warning);
    }

    [TestMethod]
    [Requirement("FR-PDF-208")]
    public void ProgramWithFewerGlyphsThanTheFaceClaims_IsUnreadable()
    {
        using FontDocument document = new();
        StubFace claimsMore = new(SyntheticTrueTypeFont.Build(), glyphCount: 500);

        Assert.IsFalse(document.Embedder.TryOpen(claimsMore, out _));

        document.Sink.AssertCodes("PS2719");
    }

    [TestMethod]
    [Requirement("FR-PDF-208")]
    public void ReadableProgram_IsOpenedWithoutADiagnostic()
    {
        using FontDocument document = new();
        StubFace stub = new(SyntheticTrueTypeFont.Build());

        Assert.IsTrue(document.Embedder.TryOpen(stub, out FontFace? opened));

        Assert.AreEqual("Synth", opened.FamilyName);
        Assert.AreEqual(FontOutlineFormat.TrueType, opened.OutlineFormat);
        document.Sink.AssertNone();
    }

    [TestMethod]
    [Requirement("FR-PDF-208")]
    public void WritingAFontWhoseProgramIsUnreadable_Fails()
    {
        using FontDocument document = new();
        _ = document.Use(new StubFace(Encoding.ASCII.GetBytes("not a font")), PdfFontEmbedding.Subset, 1);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => document.Finish());
    }

    // ------------------------------------------------------------------ the subset tag

    [TestMethod]
    [Requirement("FR-PDF-184")]
    public void SubsetTag_IsTheFirstSixBytesOfTheHashOfIdentityAndSortedGlyphIds_EachModulo26()
    {
        byte[] bytes = SyntheticTrueTypeFont.Build();
        FontFace face = LoadFace(bytes);
        using FontDocument document = new();
        document.Use(face, PdfFontEmbedding.Subset, 4, 1, 3);
        byte[] file = document.Finish();

        // content hash, face index (4 bytes), number of variation coordinates (2 bytes), glyph IDs 1, 3, 4 (2 bytes each), all big-endian.
        byte[] input = [.. SHA256.HashData(bytes), 0, 0, 0, 0, 0, 0, 0, 1, 0, 3, 0, 4];
        byte[] digest = SHA256.HashData(input);
        string expected = new([.. digest.Take(6).Select(static b => (char)('A' + (b % 26)))]);

        Assert.AreEqual(expected + "+Synth-Regular", BaseFont(ExportedPdf.ObjectBody(file, TypeZeroObject)));
        Assert.AreEqual(expected + "+Synth-Regular", BaseFont(ExportedPdf.ObjectBody(file, CidFontObject)));
        StringAssert.Contains(Flat(ExportedPdf.ObjectBody(file, DescriptorObject)), "/ FontName / " + expected + "+Synth-Regular");
    }

    [TestMethod]
    [Requirement("FR-PDF-184")]
    public void SubsetTag_OfAnInstance_DiffersFromTheTagOfTheDefaultInstance()
    {
        // The tag function itself is tested in SubsetTagTests; here the embedded names of two instances of one face.
        byte[] bytes = SyntheticTrueTypeFont.Build(variable: true);
        using FontDocument document = new();
        document.Use(LoadFace(bytes), PdfFontEmbedding.Subset, 1, 2);
        document.Use(LoadFace(bytes), PdfFontEmbedding.Subset, s_halfWeight, 1, 2);
        byte[] file = document.Finish();

        string first = BaseFont(ExportedPdf.ObjectBody(file, TypeZeroObject));
        string second = BaseFont(ExportedPdf.ObjectBody(file, TypeZeroObject + 1));
        Assert.AreNotEqual(first, second);
        Assert.AreEqual(first[7..], second[7..]);
    }

    [TestMethod]
    [Requirement("FR-PDF-184")]
    public void Output_IsDeterministic()
    {
        byte[] bytes = SyntheticTrueTypeFont.Build(variable: true);

        byte[] Run()
        {
            using FontDocument document = new(compress: true);
            document.Use(LoadFace(bytes), PdfFontEmbedding.Subset, 3, 1);
            document.Use(LoadFace(bytes), PdfFontEmbedding.Subset, s_halfWeight, 2);
            document.Use(LoadFace(bytes), PdfFontEmbedding.Full, 1);
            return document.Finish();
        }

        CollectionAssert.AreEqual(Run(), Run());
    }

    // ------------------------------------------------------------------ widths and the descriptor

    [TestMethod]
    [Requirement("FR-PDF-181")]
    public void Widths_UseTheMostFrequentWidthAsDwAndBothRangeForms()
    {
        // Advances 500, then 200 x 3, 400 x 4, 1,000 x 2 and 250: the glyphs 1 to 10 are used, so DW is 400 (four glyphs).
        int[] advances = [500, 200, 200, 200, 400, 400, 400, 400, 1000, 1000, 250];
        SyntheticGlyph[] glyphs = [.. advances.Select(static a => new SyntheticGlyph(a, [SyntheticTrueTypeFont.Square(0, 0, 100, 100)]))];
        using FontDocument document = new();
        document.Use(LoadFace(SyntheticTrueTypeFont.Build(glyphs: glyphs)), PdfFontEmbedding.Subset, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10);

        string cidFont = Flat(ExportedPdf.ObjectBody(document.Finish(), CidFontObject));

        // CIDs 1 to 3 are three equal widths: "1 3 200". CIDs 4 to 7 are the default and left out. CIDs 8 to 10 have two equal widths and one other: an array.
        StringAssert.EndsWith(cidFont, "/ DW 400 / W [ 1 3 200 8 [ 1000 1000 250 ] ] >>");
    }

    [TestMethod]
    [Requirement("FR-PDF-181")]
    public void Widths_AreOmittedWhenEveryUsedGlyphHasTheDefaultWidth()
    {
        using FontDocument document = new();
        document.Use(LoadFace(SyntheticTrueTypeFont.Build()), PdfFontEmbedding.Subset, 1, 2);

        string cidFont = Flat(ExportedPdf.ObjectBody(document.Finish(), CidFontObject));

        StringAssert.EndsWith(cidFont, "/ DW 600 >>");
    }

    [TestMethod]
    [Requirement("FR-PDF-181")]
    public void Widths_AreRoundedToThousandthsOfAnEm_AndATieOfFrequenciesTakesTheSmallestWidth()
    {
        // 2,048 units per em: 1,024 is 500, 683 is 333.496 and 1,366 is 666.992, so the widths are 500, 333 and 667, each once.
        SyntheticGlyph[] glyphs =
        [
            new(1024, [SyntheticTrueTypeFont.Square(0, 0, 100, 100)]),
            new(1024, [SyntheticTrueTypeFont.Square(0, 0, 100, 100)]),
            new(683, [SyntheticTrueTypeFont.Square(0, 0, 100, 100)]),
            new(1366, [SyntheticTrueTypeFont.Square(0, 0, 100, 100)]),
        ];
        using FontDocument document = new();
        document.Use(LoadFace(SyntheticTrueTypeFont.Build(glyphs: glyphs, unitsPerEm: 2048)), PdfFontEmbedding.Subset, 1, 2, 3);

        string cidFont = Flat(ExportedPdf.ObjectBody(document.Finish(), CidFontObject));

        StringAssert.EndsWith(cidFont, "/ DW 333 / W [ 1 [ 500 ] 3 [ 667 ] ] >>");
    }

    [TestMethod]
    [Requirement("FR-PDF-181")]
    public void Descriptor_HasTheValuesOfTheFontInThousandthsOfAnEm()
    {
        using FontDocument document = new();
        document.Use(LoadFace(SyntheticTrueTypeFont.Build()), PdfFontEmbedding.Subset, 1);

        string descriptor = Flat(ExportedPdf.ObjectBody(document.Finish(), DescriptorObject));

        // hhea ascender 800, descender -200; OS/2 cap height 700; head box (0, 0, 900, 750); symbolic only (sans class, upright, not fixed pitch);
        // weight 400 gives StemV 80.
        StringAssert.EndsWith(descriptor, "/ Flags 4 / FontBBox [ 0 0 900 750 ] / ItalicAngle 0 / Ascent 800 / Descent -200 / CapHeight 700 / StemV 80 / FontFile2 6 0 R >>");
    }

    [TestMethod]
    [Requirement("FR-PDF-181")]
    public void Descriptor_HasItalicAndSerifFlags_AngleAndStemVOfTheWeight_AndTheDefaultCapHeight()
    {
        // An italic serif bold font without a cap height: the flags are 4 + 2 + 64, the angle -12, StemV 140 for 700, cap height 70% of 800.
        using FontDocument document = new();
        byte[] font = SyntheticTrueTypeFont.Build(weight: 700, italicAngle: -12, capHeight: 0, serifClass: 2);
        document.Use(LoadFace(font), PdfFontEmbedding.Subset, 1);

        string descriptor = Flat(ExportedPdf.ObjectBody(document.Finish(), DescriptorObject));

        StringAssert.Contains(descriptor, "/ Flags 70 ");
        StringAssert.Contains(descriptor, "/ ItalicAngle -12 ");
        StringAssert.Contains(descriptor, "/ CapHeight 560 ");
        StringAssert.Contains(descriptor, "/ StemV 140 ");
    }

    // ------------------------------------------------------------------ the registry and ToUnicode

    [TestMethod]
    [Requirement("FR-PDF-186")]
    public void Fonts_AreWrittenAtEndDocument_WithDenseObjectNumbers()
    {
        using FontDocument document = new();
        PdfFont first = document.Use(LoadFace(SyntheticTrueTypeFont.Build("One-Regular", "One")), PdfFontEmbedding.Subset, 1);
        PdfFont second = document.Use(LoadFace(SyntheticTrueTypeFont.Build("Two-Regular", "Two")), PdfFontEmbedding.Full, 2);
        Assert.AreEqual(0, document.Objects.Output.Position, "Nothing is written while pages use the fonts.");

        byte[] file = document.Finish();

        Assert.AreEqual(TypeZeroObject, first.ObjectNumber);
        Assert.AreEqual(TypeZeroObject + 1, second.ObjectNumber);
        for (int number = TypeZeroObject; number < document.Objects.ObjectCount; number++)
        {
            Assert.IsTrue(document.Objects.IsWritten(number), "object " + number);
        }

        Assert.AreEqual(TypeZeroObject + 8, document.Objects.ObjectCount, "Two fonts of four objects each (the Type 0 font, the CIDFont, the descriptor and the program).");
        StringAssert.EndsWith(BaseFont(ExportedPdf.ObjectBody(file, first.ObjectNumber)), "+One-Regular");
        Assert.AreEqual("Two-Regular", BaseFont(ExportedPdf.ObjectBody(file, second.ObjectNumber)));
        Assert.HasCount(2, ExportedPdf.TopLevelStreams(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-181")]
    public void ToUnicodeSource_AddsTheCMapStreamAndTheEntry()
    {
        using FontDocument document = new();
        byte[] cMap = Encoding.ASCII.GetBytes("/CIDInit /ProcSet findresource begin\nend\n");
        document.Embedder.ToUnicodeSource = _ => cMap;
        document.Use(LoadFace(SyntheticTrueTypeFont.Build()), PdfFontEmbedding.Subset, 1);

        byte[] file = document.Finish();

        StringAssert.Contains(Flat(ExportedPdf.ObjectBody(file, TypeZeroObject)), "/ ToUnicode 7 0 R");
        CollectionAssert.AreEqual(cMap, StreamData(file, ToUnicodeObject));
    }

    [TestMethod]
    [Requirement("FR-PDF-181")]
    public void ToUnicodeSource_ReturningNothing_WritesNoEntry()
    {
        using FontDocument document = new();
        document.Embedder.ToUnicodeSource = static _ => default;
        document.Use(LoadFace(SyntheticTrueTypeFont.Build()), PdfFontEmbedding.Subset, 1);

        byte[] file = document.Finish();

        Assert.DoesNotContain("ToUnicode", ExportedPdf.ObjectBody(file, TypeZeroObject), StringComparison.Ordinal);
        Assert.HasCount(1, ExportedPdf.TopLevelStreams(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-181")]
    public void Constructor_RejectsUndefinedOptions()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TrueTypeEmbedder(programFilter: (PdfStreamFilter)99));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TrueTypeEmbedder(compressionLevel: (System.IO.Compression.CompressionLevel)99));
    }

    [TestMethod]
    [Requirement("FR-PDF-181")]
    public void WriteFont_RejectsNulls()
    {
        TrueTypeEmbedder embedder = new();
        using FontDocument document = new();
        PdfFont font = document.Use(LoadFace(SyntheticTrueTypeFont.Build()), PdfFontEmbedding.Subset, 1);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => embedder.WriteFont(null!, document.Objects));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => embedder.WriteFont(font, null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => embedder.TryOpen(null!, out _));
    }
}
