// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Tests.Fonts.OpenType;
using PowerSharp.Text.Tests.Layout;

namespace PowerSharp.Text.Tests.Fonts;

/// <summary>
/// The glyphs of scripts and flat accents of a math font (OpenType features <c>ssty</c> and <c>flac</c>). In the font a, b and c are the glyphs 1 to 3;
/// the glyphs from 4 on are reached by substitutions only.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-184")]
public sealed class MathGlyphVariantTests
{
    [TestMethod]
    [DataRow(1, 1, true, 4)]
    [DataRow(1, 2, true, 5)]
    [DataRow(1, 9, true, 5)]
    [DataRow(2, 1, true, 6)]
    [DataRow(2, 2, true, 6)]
    [DataRow(3, 1, false, 3)]
    public void ScriptGlyph_IsTheFormOfTheLevelOrTheLast(int glyph, int level, bool expected, int variant)
    {
        FontFace face = Load(("ssty", [0, 1]));

        Assert.AreEqual(expected, face.TryGetMathScriptGlyph((ushort)glyph, level, out ushort found));
        Assert.AreEqual(variant, found);
    }

    [TestMethod]
    public void FlattenedAccent_ComesFromItsOwnFeature()
    {
        FontFace face = Load(("flac", [1]));

        Assert.IsTrue(face.TryGetFlattenedAccentGlyph(2, out ushort flat));
        Assert.AreEqual(6, flat);
        Assert.IsFalse(face.TryGetFlattenedAccentGlyph(1, out _));
        Assert.IsFalse(face.TryGetMathScriptGlyph(2, 1, out _));
    }

    /// <summary>A damaged table can name a glyph that the face does not have.</summary>
    [TestMethod]
    public void AGlyphOutsideTheFace_IsRefused()
    {
        FontFace face = Load(("ssty", [2]));

        Assert.IsFalse(face.TryGetMathScriptGlyph(3, 1, out _));
    }

    [TestMethod]
    public void AFontWithoutSubstitutions_HasNoForms()
    {
        FontFace face = FontFace.Load(LayoutTestFonts.Font("Plain", null, ("abc", 500)))[0];

        Assert.IsFalse(face.TryGetMathScriptGlyph(1, 1, out ushort same));
        Assert.AreEqual(1, same);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => face.TryGetMathScriptGlyph(1, 0, out _));
    }

    // Lookup 0 gives glyph 1 the alternates 4 and 5, lookup 1 replaces glyph 2 by 6, and lookup 2 replaces glyph 3 by 60,000.
    private static FontFace Load((string Tag, int[] Lookups) feature)
    {
        byte[] gsub = LayoutTestData.LayoutTable(
            [feature],
            [
                LayoutTestData.Lookup(3, 0, static w => w.U16(1, 14, 1, 8, 2, 4, 5, 1, 1, 1)),
                LayoutTestData.Lookup(1, 0, static w => w.U16(1, 6, 4, 1, 1, 2)),
                LayoutTestData.Lookup(1, 0, static w => w.U16(1, 6, 59_997, 1, 1, 3)),
            ]);
        return FontFace.Load(LayoutTestFonts.Font("Math", [("GSUB", gsub)], ("abc", 500)))[0];
    }
}
