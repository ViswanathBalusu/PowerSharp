// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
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
/// Tests of variable faces in the font registry (T27.09.08, FR-PDF-182, FR-PDF-183, FR-PDF-211, FR-LYT-364): a run at coordinates other than the
/// default embeds the static instance of the face, made by the instancer of chapter 12 and cached per face and coordinates; the embedder follows the
/// outline format of the instance (a face with <c>gvar</c> becomes <c>CIDFontType2</c>, a face with <c>CFF2</c> outlines <c>CIDFontType0</c> with a
/// <c>CIDFontType0C</c> program); the widths, the descriptor and the <c>ToUnicode</c> map are those of the instance.
/// </summary>
/// <remarks>
/// <para>
/// The faces are <see cref="SyntheticTrueTypeFont"/> (<c>wght</c> 100, 400, 900; glyph 1 and glyph 2 move with the weight, glyph 3 is a composite of
/// them) and <see cref="VariableCff2TestFont"/> (<c>wght</c> and <c>wdth</c>; <c>HVAR</c> advances). Every embedded program is read back as a font
/// and its outlines are compared with <see cref="FontFace.GetOutline(ushort, in VariationCoordinates)"/> of the variable face at the same
/// coordinates; the widths and <c>/StemV</c> are worked out by hand from the tables: the weight class of an instance is the axis value
/// (400 + 0.5 * 500 = 650 at 0.5, 900 at 1.0, 100 at -1.0 on the CFF2 face), and <c>/StemV</c> is 50, 70, 80, 100, 120, 140, 160 and 180 for the classes 100, 300, 400, 500,
/// 600, 700, 800 and 900, the nearest class of 100 with halves up (spec 27 FR-PDF-188).
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class VariableFaceEmbeddingTests
{
    private const int TypeZeroObject = 3;
    private const int CidFontObject = 4;
    private const int DescriptorObject = 5;
    private const int FontFileObject = 6;
    private const int ToUnicodeObject = 7;
    private const int One = VariationCoordinates.One;

    private static readonly VariationCoordinates s_halfWeight = VariationCoordinates.FromNormalized([One / 2]);
    private static readonly VariationCoordinates s_fullWeight = VariationCoordinates.FromNormalized([One]);

    // Glyph 1 and glyph 2 move with the weight; glyph 2 gets its deltas here (four points and the four phantom points): +20 on the right side, +10 on top
    // and 30 more advance at the peak.
    private static SyntheticGlyph[] Glyphs()
    {
        SyntheticGlyph[] glyphs = [.. SyntheticTrueTypeFont.StandardGlyphs];
        glyphs[2] = glyphs[2] with { Variation = new SyntheticVariation([0, 0, 20, 20, 0, 30, 0, 0], [0, 10, 10, 0, 0, 0, 0, 0]) };
        return glyphs;
    }

    // location, /StemV, the end of the CIDFont dictionary and the points of glyph 1. Shown glyphs 1, 3 and 4.
    // 0.5: weight 650, class 7, StemV 140; glyph 1 advance 600 + 50 = 650, glyph 3 (no deltas) 700, glyph 4 550: DW 550 (the smallest of three) and W for 1 and 3.
    // 1.0: weight 900, StemV 180; advances 700, 700 and 550: DW 700 and W for glyph 4.
    public static IEnumerable<object[]> TrueTypeInstances =>
    [
        [new[] { One / 2 }, 140, "/ DW 550 / W [ 1 [ 650 ] 3 [ 700 ] ] >>", new[] { 0, 0, 270, 710, 550, 0 }],
        [new[] { One }, 180, "/ DW 700 / W [ 4 [ 550 ] ] >>", new[] { 0, 0, 290, 720, 600, 0 }],
    ];

    // location, /StemV, the end of the CIDFont dictionary and the expected outline of glyph 1 (empty when only the variable face gives it). Shown glyphs 1 to 5 and glyph 0.
    // (wght 1, wdth 0): weight 900, StemV 180; HVAR 500, 540, 550, 505, 560, 507 (500 + 40, + 50, + 5, + 60, + 7).
    // (wght -1, wdth 1): weight 100, StemV 50; the weight region is on the heavy side, so only the width rows count: 500, 490 (-10), 500, 500, 500, 503 (+3).
    public static IEnumerable<object[]> Cff2Instances =>
    [
        [new[] { One, 0 }, 180, "/ DW 500 / W [ 1 [ 540 550 505 560 507 ] ] >>", "M 140 60 L 360 60 L 360 360 Z"],
        [new[] { -One, One }, 50, "/ DW 500 / W [ 1 [ 490 ] 5 [ 503 ] ] >>", string.Empty],
    ];

    // A document that holds only fonts: the object layer over a memory stream, the registry with the router of the embedders.
    private sealed class FontDocument : IDisposable
    {
        private readonly MemoryStream _stream = new();

        public FontDocument(Func<FontFace, VariationCoordinates, FontFace>? instancer = null)
        {
            Objects = new PdfObjectWriter(new CountingOutput(_stream));
            Registry = new PdfFontRegistry(Objects, instancer);
            TrueType = new TrueTypeEmbedder(new DiagnosticsReporter(Sink), PdfStreamFilter.None);
            Router = new PdfFontBodyRouter(TrueType, new CffEmbedder(new CffEmbedderSettings { Compress = false }, new DiagnosticsReporter(Sink)));
            Registry.BodyWriter = Router;
        }

        public RecordingDiagnosticsSink Sink { get; } = new();

        public PdfObjectWriter Objects { get; }

        public PdfFontRegistry Registry { get; }

        public TrueTypeEmbedder TrueType { get; }

        public PdfFontBodyRouter Router { get; }

        public PdfFont Use(FontFace face, PdfFontEmbedding embedding, VariationCoordinates variation, params uint[] glyphs)
        {
            return Registry.Use(face, embedding, glyphs, variation);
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

    private static FontFace TrueTypeFace()
    {
        return FontFace.Load(SyntheticTrueTypeFont.Build(variable: true, glyphs: Glyphs())).Single();
    }

    private static FontFace Cff2Face()
    {
        FontFace face = FontFace.Load(VariableCff2TestFont.Build()).Single();
        Assert.AreEqual(FontOutlineFormat.Cff2, face.OutlineFormat);
        return face;
    }

    private static byte[] StreamData(byte[] file, int objectNumber)
    {
        return ExportedPdf.TopLevelStreams(file).Single(s => s.Number == objectNumber).Data;
    }

    // Reads an embedded sfnt program back and forces every table to be read, so that a wrong checksum or table fault is reported.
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

    private static string Flat(string text)
    {
        string spaced = DelimiterPattern().Replace(text, " $0 ");
        return string.Join(' ', spaced.Split([' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries));
    }

    [GeneratedRegex("<<|>>|\\[|\\]|/|\\(|\\)", RegexOptions.CultureInvariant)]
    private static partial Regex DelimiterPattern();

    private static int StemV(string descriptor)
    {
        return int.Parse(Regex.Match(descriptor, "/StemV\\s+(\\d+)", RegexOptions.CultureInvariant).Groups[1].Value, CultureInfo.InvariantCulture);
    }

    private static void AssertSameOutline(FontFace variable, VariationCoordinates coordinates, FontFace embedded, ushort glyph, double tolerance)
    {
        Path expected = variable.GetOutline(glyph, coordinates).Path;
        Path actual = embedded.GetOutline(glyph).Path;
        string label = "glyph " + glyph.ToString(CultureInfo.InvariantCulture);
        CollectionAssert.AreEqual(expected.Verbs.ToArray(), actual.Verbs.ToArray(), label);
        System.Numerics.Vector2[] expectedPoints = expected.Points.ToArray();
        System.Numerics.Vector2[] actualPoints = actual.Points.ToArray();
        Assert.HasCount(expectedPoints.Length, actualPoints, label);
        for (int i = 0; i < expectedPoints.Length; i++)
        {
            Assert.AreEqual(expectedPoints[i].X, actualPoints[i].X, tolerance, label + " point " + i.ToString(CultureInfo.InvariantCulture) + " x");
            Assert.AreEqual(expectedPoints[i].Y, actualPoints[i].Y, tolerance, label + " point " + i.ToString(CultureInfo.InvariantCulture) + " y");
        }
    }

    private static void AssertStatic(FontFace program)
    {
        Assert.IsEmpty(program.Axes);
        foreach (string tag in new[] { "fvar", "gvar", "avar", "HVAR", "MVAR", "CFF2" })
        {
            Assert.IsTrue(program.GetTable(OpenTypeTag.Create(tag)).IsEmpty, tag);
        }
    }

    // ------------------------------------------------------------------ gvar faces: CIDFontType2

    [TestMethod]
    [Requirement("FR-PDF-211")]
    [Requirement("FR-LYT-364")]
    [DynamicData(nameof(TrueTypeInstances))]
    public void Gvar_InstanceIsEmbeddedAsCidFontType2_WithTheOutlinesWidthsAndStemVOfTheInstance(int[] location, int stemV, string widthsEnd, int[] glyphOnePoints)
    {
        FontFace variable = TrueTypeFace();
        var coordinates = VariationCoordinates.FromNormalized(location);
        using FontDocument document = new();
        PdfFont font = document.Use(variable, PdfFontEmbedding.Subset, coordinates, 1, 3, 4);

        byte[] file = document.Finish();

        Assert.AreEqual(TypeZeroObject, font.ObjectNumber);
        Assert.AreNotSame(variable, font.Face, "The font is the instance.");
        Assert.AreEqual(coordinates, font.Variation);
        string cidFont = Flat(ExportedPdf.ObjectBody(file, CidFontObject));
        StringAssert.Contains(cidFont, "/ Subtype / CIDFontType2 /");
        StringAssert.EndsWith(cidFont, widthsEnd);
        string descriptor = ExportedPdf.ObjectBody(file, DescriptorObject);
        Assert.AreEqual(stemV, StemV(descriptor), "The weight class of the instance, not the 400 of the default.");
        StringAssert.Contains(Flat(descriptor), "/ FontFile2 6 0 R");

        // The program is the static instance, subset: glyph 2 is there as a component of glyph 3.
        var sink = new RecordingDiagnosticsSink();
        FontFace embedded = ReadBack(StreamData(file, FontFileObject), sink);
        AssertStatic(embedded);
        foreach (ushort glyph in new ushort[] { 1, 2, 3, 4 })
        {
            AssertSameOutline(variable, coordinates, embedded, glyph, 0.5);
        }

        HashSet<(float X, float Y)> points = [];
        foreach (System.Numerics.Vector2 p in embedded.GetOutline(1).Path.Points)
        {
            _ = points.Add((p.X, p.Y));
        }

        Assert.IsTrue(new HashSet<(float X, float Y)>(Enumerable.Range(0, 3).Select(i => ((float)glyphOnePoints[2 * i], (float)glyphOnePoints[(2 * i) + 1]))).SetEquals(points));
        sink.AssertNone();
        document.Sink.AssertNone();
    }

    [TestMethod]
    [Requirement("FR-PDF-185")]
    [Requirement("FR-PDF-211")]
    public void Gvar_InstanceInFullMode_HasEveryGlyphAndNoTag()
    {
        FontFace variable = TrueTypeFace();
        using FontDocument document = new();
        _ = document.Use(variable, PdfFontEmbedding.Full, s_halfWeight, 2);

        byte[] file = document.Finish();

        FontFace embedded = ReadBack(StreamData(file, FontFileObject), new RecordingDiagnosticsSink());
        AssertStatic(embedded);
        Assert.AreEqual(variable.GlyphCount, embedded.GlyphCount);
        for (ushort glyph = 0; glyph < variable.GlyphCount; glyph++)
        {
            AssertSameOutline(variable, s_halfWeight, embedded, glyph, 0.5);
        }

        string type0 = Flat(ExportedPdf.ObjectBody(file, TypeZeroObject));
        StringAssert.Contains(type0, "/ BaseFont / Synth-Regular /");
        Assert.AreEqual(140, StemV(ExportedPdf.ObjectBody(file, DescriptorObject)));
    }

    [TestMethod]
    [Requirement("FR-PDF-189")]
    [Requirement("FR-PDF-211")]
    public void Gvar_ToUnicodeSource_IsGivenTheInstance_WhoseCmapIsKept()
    {
        FontFace variable = TrueTypeFace();
        using FontDocument document = new();
        PdfFont? seen = null;
        document.TrueType.ToUnicodeSource = font =>
        {
            seen = font;
            var face = (FontFace)font.Face;
            StringBuilder cmap = new();
            foreach (KeyValuePair<int, int> character in SyntheticTrueTypeFont.StandardCharacters.OrderBy(static c => c.Key))
            {
                if (font.IsUsed((uint)character.Value) && face.TryGetGlyph(character.Key, out ushort glyph) && glyph == character.Value)
                {
                    _ = cmap.Append(CultureInfo.InvariantCulture, $"<{glyph:X4}> <{character.Key:X4}>\n");
                }
            }

            return Encoding.ASCII.GetBytes(cmap.ToString());
        };
        PdfFont used = document.Use(variable, PdfFontEmbedding.Subset, s_fullWeight, 1, 3, 4);

        byte[] file = document.Finish();

        Assert.AreSame(used, seen);
        var instance = (FontFace)used.Face;
        Assert.IsEmpty(instance.Axes);
        Assert.AreNotEqual(Convert.ToHexString(((IFontFaceRef)variable).Identity.ContentHash), Convert.ToHexString(((IFontFaceRef)instance).Identity.ContentHash), "The instance is a program of its own.");
        string toUnicode = Encoding.ASCII.GetString(StreamData(file, ToUnicodeObject));
        Assert.AreEqual("<0001> <0041>\n<0003> <0043>\n<0004> <0044>\n", toUnicode);
        StringAssert.Contains(Flat(ExportedPdf.ObjectBody(file, TypeZeroObject)), "/ ToUnicode 7 0 R");
    }

    // ------------------------------------------------------------------ CFF2 faces: CIDFontType0C

    [TestMethod]
    [Requirement("FR-PDF-182")]
    [Requirement("FR-PDF-183")]
    [Requirement("FR-LYT-364")]
    [DynamicData(nameof(Cff2Instances))]
    public void Cff2_InstanceIsEmbeddedAsCidFontType0C_WithTheOutlinesWidthsAndStemVOfTheInstance(int[] location, int stemV, string widthsEnd, string glyphOne)
    {
        FontFace variable = Cff2Face();
        var coordinates = VariationCoordinates.FromNormalized(location);
        using FontDocument document = new();
        PdfFont font = document.Use(variable, PdfFontEmbedding.Subset, coordinates, 1, 2, 3, 4, 5);

        byte[] file = document.Finish();

        Assert.AreEqual(FontOutlineFormat.Cff, ((FontFace)font.Face).OutlineFormat, "The instance of a CFF2 face is a CFF face.");
        string type0 = Flat(ExportedPdf.ObjectBody(file, TypeZeroObject));
        StringAssert.Contains(type0, "/ Encoding / Identity-H");
        string cidFont = Flat(ExportedPdf.ObjectBody(file, CidFontObject));
        StringAssert.Contains(cidFont, "/ Subtype / CIDFontType0 /");
        StringAssert.Contains(cidFont, "/ CIDSystemInfo << / Registry ( Adobe ) / Ordering ( Identity ) / Supplement 0 >>");
        Assert.IsFalse(cidFont.Contains("CIDToGIDMap", StringComparison.Ordinal), "Only CIDFontType2 has a CIDToGIDMap.");
        StringAssert.EndsWith(cidFont, widthsEnd);
        string descriptor = ExportedPdf.ObjectBody(file, DescriptorObject);
        Assert.AreEqual(stemV, StemV(descriptor), "The weight class of the instance, not the 700 of the default.");
        StringAssert.Contains(Flat(descriptor), "/ FontFile3 6 0 R");
        (int _, string dictionary, byte[] data) = ExportedPdf.TopLevelStreams(file).Single(s => s.Number == FontFileObject);
        StringAssert.Contains(Flat(dictionary), "/ Subtype / CIDFontType0C");

        // The program is a bare CID-keyed CFF font with CID equal to glyph ID, read back by the CFF reader.
        var embedded = FontFace.LoadCff(data);
        Assert.AreEqual(FontOutlineFormat.Cff, embedded.OutlineFormat);
        for (ushort glyph = 0; glyph < variable.GlyphCount; glyph++)
        {
            Assert.IsTrue(embedded.TryGetGlyphByCid(glyph, out ushort found) && found == glyph, "CID " + glyph.ToString(CultureInfo.InvariantCulture));
        }

        for (ushort glyph = 1; glyph < variable.GlyphCount; glyph++)
        {
            AssertSameOutline(variable, coordinates, embedded, glyph, 0.01);
        }

        if (glyphOne.Length > 0)
        {
            Assert.AreEqual(glyphOne, embedded.GetOutline(1).Path.ToString());
        }

        document.Sink.AssertNone();
    }

    [TestMethod]
    [Requirement("FR-PDF-182")]
    [Requirement("FR-PDF-185")]
    public void Cff2_InstanceInFullMode_HasEveryGlyphAndNoTag()
    {
        FontFace variable = Cff2Face();
        var coordinates = VariationCoordinates.FromNormalized([One, 0]);
        using FontDocument document = new();
        _ = document.Use(variable, PdfFontEmbedding.Full, coordinates, 1);

        byte[] file = document.Finish();

        var embedded = FontFace.LoadCff(StreamData(file, FontFileObject));
        Assert.AreEqual(variable.GlyphCount, embedded.GlyphCount);
        for (ushort glyph = 0; glyph < variable.GlyphCount; glyph++)
        {
            AssertSameOutline(variable, coordinates, embedded, glyph, 0.01);
        }

        Assert.IsTrue(embedded.GetOutline(5).Path.Points.Length > 0);
        string type0 = Flat(ExportedPdf.ObjectBody(file, TypeZeroObject));
        Assert.IsFalse(Regex.IsMatch(type0, "/ BaseFont / [A-Z]{6}\\+", RegexOptions.CultureInvariant), "A full font has no subset tag.");
        StringAssert.Contains(Flat(ExportedPdf.ObjectBody(file, CidFontObject)), "/ DW 500 / W [ 1 [ 540 550 505 560 507 ] ] >>");
    }

    // ------------------------------------------------------------------ the choice of the embedder

    [TestMethod]
    [Requirement("FR-PDF-182")]
    [Requirement("FR-PDF-211")]
    public void EmbedderIsChosenFromTheOutlineFormatOfTheInstance()
    {
        FontFace gvar = TrueTypeFace();
        FontFace cff2 = Cff2Face();
        using FontDocument document = new();

        // The CFF2 face as it is has no embedder: only its instance, a CID-keyed CFF font, does.
        Assert.IsTrue(document.Router.CanEmbed(gvar));
        Assert.IsTrue(document.Router.CanEmbed(document.Registry.Resolve(gvar, s_halfWeight)));
        Assert.IsFalse(document.Router.CanEmbed(cff2));
        Assert.IsTrue(document.Router.CanEmbed(document.Registry.Resolve(cff2, VariationCoordinates.FromNormalized([One, One]))));

        // The default coordinates keep the face: a CFF2 face has nothing to embed there.
        Assert.AreSame(cff2, document.Registry.Resolve(cff2));
        Assert.AreSame(cff2, document.Registry.Resolve(cff2, VariationCoordinates.FromNormalized([0, 0])));
    }

    [TestMethod]
    [Requirement("FR-PDF-211")]
    public void FaceThatCannotBeInstanced_StaysTheVariableFace_AndTheCff2FaceIsRefusedByTheRouter()
    {
        FontFace cff2 = Cff2Face();
        using FontDocument document = new(static (_, _) => throw new InvalidOperationException("The instance could not be read back."));

        PdfFont font = document.Use(cff2, PdfFontEmbedding.Subset, s_fullWeight, 1);

        Assert.AreSame(cff2, font.Face);
        Assert.AreEqual(s_fullWeight, font.Variation);
        Assert.AreSame(cff2, document.Registry.Resolve(cff2, s_fullWeight));
        Assert.IsFalse(document.Router.CanEmbed(font.Face));
        _ = Assert.ThrowsExactly<InvalidOperationException>(document.Finish);
    }

    // ------------------------------------------------------------------ the cache

    [TestMethod]
    [Requirement("FR-PDF-212")]
    [Requirement("FR-PDF-211")]
    public void Instances_AreCachedPerFaceAndCoordinates()
    {
        byte[] bytes = SyntheticTrueTypeFont.Build(variable: true, glyphs: Glyphs());
        FontFace face = FontFace.Load(bytes).Single();
        FontFace sameContent = FontFace.Load(bytes).Single();
        int calls = 0;
        using FontDocument document = new((source, coordinates) =>
        {
            calls++;
            return StaticInstancer.Instantiate(source, coordinates).Face;
        });

        PdfFont heavy = document.Use(face, PdfFontEmbedding.Subset, s_fullWeight, 1);
        PdfFont heavyAgain = document.Use(sameContent, PdfFontEmbedding.Subset, VariationCoordinates.FromNormalized([One, 0]), 3);
        PdfFont light = document.Use(face, PdfFontEmbedding.Subset, s_halfWeight, 1);
        PdfFont heavyFull = document.Use(face, PdfFontEmbedding.Full, s_fullWeight, 1);

        Assert.AreSame(heavy, heavyAgain, "Equal content and equal coordinates are one font.");
        Assert.AreNotSame(heavy, light);
        Assert.AreNotSame(heavy, heavyFull, "The modes differ.");
        Assert.AreSame(heavy.Face, heavyFull.Face, "The instance is made once for both modes.");
        Assert.AreSame(heavy.Face, document.Registry.Resolve(sameContent, s_fullWeight));
        Assert.AreEqual(2, calls, "One instance for each location.");
        CollectionAssert.AreEqual(new ushort[] { 1, 3 }, heavy.GetUsedGlyphs());
        Assert.AreEqual(3, document.Registry.FontCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-211")]
    public void DefaultCoordinates_AndCoordinatesBeyondTheAxes_EmbedTheFaceAsBefore()
    {
        FontFace face = TrueTypeFace();
        int calls = 0;
        using FontDocument document = new((source, coordinates) =>
        {
            calls++;
            return StaticInstancer.Instantiate(source, coordinates).Face;
        });

        PdfFont defaults = document.Use(face, PdfFontEmbedding.Subset, default, 1);

        // The face has one axis: a coordinate for a second axis does not vary it.
        PdfFont beyond = document.Use(face, PdfFontEmbedding.Subset, VariationCoordinates.FromNormalized([0, One]), 3);
        PdfFont explicitDefault = document.Use(face, PdfFontEmbedding.Subset, VariationCoordinates.FromNormalized([0]), 4);

        Assert.AreSame(defaults, beyond);
        Assert.AreSame(defaults, explicitDefault);
        Assert.AreSame(face, defaults.Face);
        Assert.IsTrue(defaults.Variation.IsDefault);
        Assert.AreEqual(0, calls);
        byte[] file = document.Finish();
        FontFace embedded = ReadBack(StreamData(file, FontFileObject), new RecordingDiagnosticsSink());
        Assert.IsEmpty(embedded.Axes);
        Assert.AreEqual(80, StemV(ExportedPdf.ObjectBody(file, DescriptorObject)), "Weight class 400 of the default instance.");
    }

    [TestMethod]
    [Requirement("FR-PDF-208")]
    [Requirement("FR-PDF-211")]
    public void FaceWithoutAxes_AtAnyCoordinates_IsTheFaceItself()
    {
        FontFace face = FontFace.Load(SyntheticTrueTypeFont.Build()).Single();
        int calls = 0;
        using FontDocument document = new((source, coordinates) =>
        {
            calls++;
            return StaticInstancer.Instantiate(source, coordinates).Face;
        });

        PdfFont plain = document.Use(face, PdfFontEmbedding.Subset, default, 1);
        PdfFont asked = document.Use(face, PdfFontEmbedding.Subset, s_fullWeight, 1);

        Assert.AreSame(plain, asked);
        Assert.AreEqual(0, calls);
    }
}
