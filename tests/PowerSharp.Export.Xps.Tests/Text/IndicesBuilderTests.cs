// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Export.Pdf.Tests.Fonts;
using PowerSharp.Export.Xps.Text;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Xps.Tests.Text;

/// <summary>The Glyphs indices of spec 28 section 6.3 (T28.06.01, T28.06.02).</summary>
[TestClass]
public sealed class IndicesBuilderTests
{
    [TestMethod]
    public void Build_OmitsTheFontsOwnAdvance()
    {
        // Em 10 pt and a font advance of 6 pt: A keeps it, B and C are 6.5 and 7 pt wide.
        GlyphsText text = Build(Run("ABC", 0, [6f, 6.5f, 7f], default, [new(0, 1), new(1, 1), new(2, 1)]));

        Assert.AreEqual(("1;2,65;3,70", "ABC", 0d), (text.Indices, text.UnicodeString, text.OriginX));
    }

    [TestMethod]
    public void Build_WritesOffsetsWithTheVerticalOneUp()
    {
        GlyphsText text = Build(Run("A", 0, [6f], new PointF(1f, -2f), [new(0, 1)]));

        Assert.AreEqual("1,,10,20", text.Indices);
    }

    [TestMethod]
    public void Build_StartsARightToLeftRunAtItsRightEdge()
    {
        GlyphsText text = Build(Run("AB", 1, [6f, 6f], default, [new(1, 1), new(0, 1)]));

        Assert.AreEqual((12d, "1;2", "AB"), (text.OriginX, text.Indices, text.UnicodeString));
    }

    [TestMethod]
    public void Build_PrefixesALigatureWithItsCluster()
    {
        GlyphsText text = Build(Run("AB", 0, [6f], default, [new(0, 2)]));

        Assert.AreEqual("(2:1)1", text.Indices);
    }

    [TestMethod]
    public void Build_NeverAccumulatesTheRoundingOfTheAdvances()
    {
        // 300 glyphs of 6.0004 pt at 10 pt em: each rounds by 0.0004 pt, which summed naively would be 0.12 pt.
        const int Count = 300;
        const float Advance = 6.0004f;
        float[] advances = new float[Count];
        var clusters = new GlyphCluster[Count];
        for (int i = 0; i < Count; i++)
        {
            advances[i] = Advance;
            clusters[i] = new GlyphCluster(i, 1);
        }

        FontFace face = FontFace.Load(SyntheticTrueTypeFont.Build(), new FontLoadOptions())[0];
        uint[] ids = [.. Enumerable.Repeat(1u, Count)];
        var run = GlyphRun.Create(face, 10f, ids, GlyphPositions.Create(advances, new PointF[Count]), default, GlyphOrientation.Horizontal, 0, "en-US", new string('A', Count), clusters);

        double pen = 0d;
        int index = 0;
        foreach (string glyph in Build(run).Indices.Split(';'))
        {
            Assert.AreEqual(index++ * (double)Advance, pen, 0.0006, "The error stays below half a hundredth of the em.");
            string[] fields = glyph.Split(',');
            pen += (fields.Length > 1 && fields[1].Length != 0 ? double.Parse(fields[1], System.Globalization.CultureInfo.InvariantCulture) : 60d) / 10d;
        }
    }

    [TestMethod]
    public void Escape_ProtectsABraceAndRemovesControlCharacters()
    {
        Assert.AreEqual("{}{a b", IndicesBuilder.Escape("{a\vb"));
    }

    // Visual order: glyph 1 is the first on the left of a left-to-right run; a right-to-left run of "AB" shows B (glyph 2) on the left.
    private static GlyphRun Run(string text, int level, float[] advances, PointF offset, GlyphCluster[] clusters)
    {
        FontFace face = FontFace.Load(SyntheticTrueTypeFont.Build(), new FontLoadOptions())[0];
        uint[] ids = level == 0 ? [.. Enumerable.Range(1, advances.Length).Select(i => (uint)i)] : [2u, 1u];
        var offsets = new PointF[advances.Length];
        offsets[0] = offset;
        return GlyphRun.Create(face, 10f, ids, GlyphPositions.Create(advances, offsets), default, GlyphOrientation.Horizontal, level, "en-US", text, clusters);
    }

    private static GlyphsText Build(GlyphRun run)
    {
        IndexedGlyph[] glyphs = IndicesBuilder.Glyphs(run, _ => 6d);
        return IndicesBuilder.Build(run, glyphs, IndicesBuilder.Clusters(run, glyphs));
    }
}
