// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Text;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Imaging.Tests.Metafiles;

/// <summary>
/// Tests of the text records (T14.05.05, spec 14 section 6.7.6). The positions follow from the advances and the ascent and descent of the fonts,
/// which the tests read from the face itself.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-401")]
[Requirement("RR-IMG-004")]
public sealed class MetafileTextTests
{
    private const int Red = 0x0000FF;
    private const int Size = 20;

    private static MetafileSampler Draw(EmfBuilder builder)
    {
        return new MetafileSampler(builder.ToArray(), withFonts: true);
    }

    private static EmfBuilder Start(int escapement = 0, byte charset = 0, byte underline = 0)
    {
        return new EmfBuilder(400, 400).Record(18, 1).Font(1, -Size, "Arial", escapement, charset: charset, underline: underline);
    }

    private static FontFace FaceOf(GlyphRun run)
    {
        return (FontFace)run.Face;
    }

    private static float WidthOf(GlyphRun run)
    {
        float width = 0;
        foreach (uint glyph in run.GlyphIds)
        {
            width += FaceOf(run).GetGlyphMetrics((ushort)glyph).Advance;
        }

        return width * Size / FaceOf(run).UnitsPerEm;
    }

    private static Vector2 OriginOf(MetafileSampler image, int run = 0)
    {
        (GlyphRun glyphs, Matrix3x2 matrix) = image.Runs[run];
        return Vector2.Transform(new Vector2(glyphs.Origin.X, glyphs.Origin.Y), matrix);
    }

    private static string GlyphsOf(FontFace face, string text)
    {
        return string.Join(' ', text.EnumerateRunes().Select(r => face.TryGetGlyph(r.Value, out ushort glyph) ? glyph : (ushort)0));
    }

    [TestMethod]
    public void Text_BecomesAGlyphRunWithClusters()
    {
        using MetafileSampler image = Draw(Start().Text(50, 60, "Hx"));
        GlyphRun run = image.Runs.Single().Run;
        Assert.AreEqual(GlyphsOf(FaceOf(run), "Hx"), string.Join(' ', run.GlyphIds.ToArray()));
        Assert.AreEqual("Hx", run.SourceText);
        Assert.AreEqual(new GlyphCluster(0, 1), run.Clusters[0]);
        Assert.AreEqual(new GlyphCluster(1, 1), run.Clusters[1]);
        Assert.AreEqual(Size, run.EmSize * MathF.Sqrt(MathF.Abs(image.Runs[0].Matrix.GetDeterminant())), 0.01f);
    }

    // TA_LEFT 0, TA_RIGHT 2, TA_CENTER 6; TA_TOP 0, TA_BOTTOM 8, TA_BASELINE 24.
    [TestMethod]
    [DataRow(0, 0f)]
    [DataRow(2, 1f)]
    [DataRow(6, 0.5f)]
    public void HorizontalAlignment(int align, float part)
    {
        using MetafileSampler image = Draw(Start().Record(22, align | 24).Text(200, 60, "Hello"));
        Vector2 origin = OriginOf(image);
        Assert.AreEqual(200 - (part * WidthOf(image.Runs[0].Run)), origin.X, 0.6f);
        Assert.AreEqual(60, origin.Y, 0.05f);
    }

    [TestMethod]
    public void VerticalAlignment_CoversTheCell()
    {
        using MetafileSampler top = Draw(Start().Text(50, 100, "H"));
        using MetafileSampler bottom = Draw(Start().Record(22, 8).Text(50, 100, "H"));
        float ascent = OriginOf(top).Y - 100;
        float descent = 100 - OriginOf(bottom).Y;
        Assert.IsTrue(ascent is > 0.7f * Size and < 1.3f * Size, $"{ascent}");
        Assert.IsTrue(descent is > 0.1f * Size and < 0.5f * Size, $"{descent}");
    }

    [TestMethod]
    public void PositiveHeight_IsThatOfTheCell()
    {
        using MetafileSampler characters = Draw(Start().Text(50, 100, "H").Record(22, 8).Text(50, 100, "H"));
        float cell = OriginOf(characters, 0).Y - OriginOf(characters, 1).Y;
        using MetafileSampler image = Draw(new EmfBuilder(400, 400).Record(18, 1).Font(1, 40, "Arial").Text(50, 100, "H"));
        GlyphRun run = image.Runs[0].Run;
        Assert.AreEqual(40 * Size / cell, run.EmSize * MathF.Sqrt(MathF.Abs(image.Runs[0].Matrix.GetDeterminant())), 0.6f);
    }

    [TestMethod]
    public void Dx_GivesTheAdvances()
    {
        using MetafileSampler image = Draw(Start().Record(22, 24).Text(50, 60, "abc", dx: [30, 10, 25]));
        Assert.AreEqual("30 10 25", string.Join(' ', image.Runs[0].Run.Positions.Advances.ToArray().Select(a => MathF.Round(a * Scale(image)))));
    }

    private static float Scale(MetafileSampler image)
    {
        return MathF.Sqrt(MathF.Abs(image.Runs[0].Matrix.GetDeterminant()));
    }

    [TestMethod]
    public void Pdy_MovesGlyphsUpAndDown()
    {
        // ETO_PDY 0x2000: pairs of the way along the line and across it, upwards.
        using MetafileSampler image = Draw(Start().Record(22, 24).Text(50, 60, "ab", 0x2000, dx: [30, 5, 10, 0]));
        GlyphRun run = image.Runs[0].Run;
        Assert.AreEqual(30, run.Positions.Advances[0] * Scale(image), 0.01f);
        Assert.AreEqual(-5, (run.Positions.Offsets[1].Y - run.Positions.Offsets[0].Y) * Scale(image), 0.01f);
    }

    [TestMethod]
    public void Escapement_TurnsAgainstTheClock()
    {
        using MetafileSampler image = Draw(Start(900).Record(22, 24).Text(50, 200, "ab"));
        Matrix3x2 matrix = image.Runs[0].Matrix;
        var along = Vector2.Normalize(Vector2.TransformNormal(Vector2.UnitX, matrix));
        Assert.AreEqual(0, along.X, 1e-4f);
        Assert.AreEqual(-1, along.Y, 1e-4f);
        Assert.AreEqual(50, OriginOf(image).X, 0.05f);
        Assert.AreEqual(200, OriginOf(image).Y, 0.05f);
    }

    [TestMethod]
    public void UpdateCurrentPosition_ContinuesTheLine()
    {
        using MetafileSampler image = Draw(Start().Record(27, 40, 60).Record(22, 1 | 24).Text(0, 0, "ab", dx: [30, 20]).Text(0, 0, "c"));
        Assert.AreEqual(40, OriginOf(image).X, 0.05f);
        Assert.AreEqual(90, OriginOf(image, 1).X, 0.05f);
    }

    [TestMethod]
    public void OpaqueRectangle_AndUnderline()
    {
        // ETO_OPAQUE 2 fills the box although the background mode is transparent.
        using MetafileSampler image = Draw(Start(underline: 1).Record(22, 24).Record(25, 0x00FF00).Record(24, Red).Text(50, 60, "HHHH", 2, [20, 30, 200, 90]));
        Assert.AreEqual("00FF00", image.At(25, 35));
        Assert.AreEqual("FFFFFF", image.At(205, 35));
        bool found = false;
        for (float y = 60; y < 66; y += 0.25f)
        {
            found |= image.At(60, y) == "FF0000";
        }

        Assert.IsTrue(found, "No underline.");
    }

    [TestMethod]
    public void OpaqueBackground_CoversTheCellOfTheText()
    {
        using MetafileSampler image = Draw(Start().Record(18, 2).Record(25, 0x00FF00).Text(50, 60, "HHHH"));
        Assert.AreEqual("00FF00", image.At(52, 62));
        Assert.AreEqual("FFFFFF", image.At(48, 62));
        Assert.AreEqual("FFFFFF", image.At(52, 58));
    }

    [TestMethod]
    public void SymbolCharset_UsesThePrivateArea()
    {
        // The two families of the machine-independent test fonts have no symbol font, so the letters come from the one that takes its place.
        using MetafileSampler image = Draw(new EmfBuilder(400, 400).Font(1, -Size, "Wingdings", charset: 2).Text(50, 60, "J"));
        GlyphRun run = image.Runs.Single().Run;
        FontFace face = FaceOf(run);
        bool isPrivate = face.TryGetGlyph(0xF04A, out ushort expected);
        Assert.IsTrue(isPrivate || face.TryGetGlyph('J', out expected) || run.GlyphIds[0] == 0);
        Assert.AreEqual(expected, run.GlyphIds[0]);
    }

    [TestMethod]
    public void ShiftJis_IsDecodedWithTheCharsetOfTheFont()
    {
        // 82 A0 is U+3042, 41 is A. The advances of the two bytes of a character are added.
        byte[] ansi = [0x82, 0xA0, 0x41];
        using MetafileSampler image = Draw(Start(charset: 128).Record(22, 24).Text(50, 60, "", dx: [12, 8, 15], type: 83, ansi: ansi));
        Assert.AreEqual("\u3042A", string.Concat(image.Runs.Select(r => r.Run.SourceText)));
        float second = image.Runs.Count > 1
            ? OriginOf(image, 1).X
            : 50 + (image.Runs[0].Run.Positions.Advances[0] * Scale(image));
        Assert.AreEqual(70, second, 0.1f);
    }

    [TestMethod]
    public void AnsiText_UsesTheCodePageOfTheCharset()
    {
        // 0xC0 is U+0410 in code page 1251 (RUSSIAN_CHARSET 204) and U+00C0 in 1252.
        using MetafileSampler russian = Draw(Start(charset: 204).Text(50, 60, "", type: 83, ansi: [0xC0]));
        Assert.AreEqual("\u0410", russian.Runs[0].Run.SourceText);
        using MetafileSampler western = Draw(Start().Text(50, 60, "", type: 83, ansi: [0xC0]));
        Assert.AreEqual("\u00C0", western.Runs[0].Run.SourceText);
    }

    [TestMethod]
    public void Arabic_IsShapedFromRightToLeft()
    {
        const string Text = "\u0633\u0644\u0627\u0645";
        using MetafileSampler image = Draw(Start(charset: 178).Record(22, 24 | 0x100).Text(50, 60, Text, 0x80));
        GlyphRun run = image.Runs[0].Run;
        Assert.IsTrue(run.IsRightToLeft);
        Assert.AreEqual(Text, run.SourceText);

        // Visual order: the last letter comes first.
        Assert.AreEqual(3, run.Clusters[0].Start);
        Assert.AreEqual(0, run.Clusters[^1].Start);
    }

    [TestMethod]
    public void GlyphIndexes_AreTakenAsTheyAre()
    {
        using MetafileSampler image = Draw(Start().Text(50, 60, "\u0005\u0006", 0x10));
        if (image.Runs.Count == 0)
        {
            // The font of the test takes the place of Arial, and indexes of another font say nothing.
            StringAssert.Contains(string.Join(" ", image.Codes), "PS1409");
            return;
        }

        Assert.AreEqual("5 6", string.Join(' ', image.Runs[0].Run.GlyphIds.ToArray()));
    }

    [TestMethod]
    public void SmallText_And_PolyText()
    {
        // SMALLTEXTOUT 108: point, count, options, mode, scales, characters of one byte with ETO_SMALL_CHARS and no box with ETO_NO_RECT.
        EmfBuilder small = Start().Record(22, 24).Record(108, 50, 60, 2, 0x300, 2, 1f, 1f, Encoding.ASCII.GetBytes("ab"));
        using MetafileSampler first = Draw(small);
        Assert.AreEqual("ab", first.Runs.Single().Run.SourceText);
        Assert.AreEqual(50, OriginOf(first).X, 0.05f);

        // POLYTEXTOUTW 97: bounds, mode, scales, count, then the objects, whose offsets count from the record.
        EmfBuilder poly = Start().Record(22, 24).Bounded(
            97, 2, 1f, 1f, 2, 50, 60, 1, 120, 0, 0, 0, 0, 0, 0, 50, 90, 1, 124, 0, 0, 0, 0, 0, 0, "a\0b\0");
        using MetafileSampler second = Draw(poly);
        Assert.AreEqual("a|b", string.Join('|', second.Runs.Select(r => r.Run.SourceText)));
        Assert.AreEqual(90, OriginOf(second, 1).Y, 0.05f);
    }

    [TestMethod]
    public void WithoutFonts_TextIsReported()
    {
        using var image = new MetafileSampler(Start().Text(50, 60, "ab").Text(50, 60, "cd").ToArray());
        Assert.IsEmpty(image.Runs);
        Assert.AreEqual("PS1409", string.Join(" ", image.Codes));
    }
}
