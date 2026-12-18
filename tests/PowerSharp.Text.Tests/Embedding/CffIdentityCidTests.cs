// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Cff;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Embedding;

/// <summary>
/// The CID-keyed output of the CFF subsetter for PDF (<see cref="SubsetRequest.IdentityCidKeyed"/>, spec 27 FR-PDF-182 through T27.09.03):
/// the <c>ROS</c> Adobe-Identity-0, CID equal to glyph ID, one Font DICT for a converted name-keyed font, accented characters written as
/// plain outlines, and the Font DICTs of a CID-keyed font kept.
/// </summary>
/// <remarks>
/// The fonts are written byte by byte with <see cref="CffFontBuilder"/>; the expected CIDs, Font DICT indices and matrices follow from
/// Adobe Technical Note #5176 for the font each test wrote. Outlines are compared with those the original font draws.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CffIdentityCidTests
{
    private const int A = 1;
    private const int Acute = 2;
    private const int Aacute = 3;
    private const int B = 4;

    private static readonly double[] s_defaultMatrix = [0.001, 0, 0, 0.001, 0, 0];
    private static readonly int[] s_identityCids = [0, 1, 2];
    private static readonly int[] s_rekeyedFontDicts = [0, 0, 1];

    [TestMethod]
    [Requirement("FR-PDF-182")]
    public void NameKeyedFont_BecomesCidKeyed_WithIdentityCharset_AndOneFontDict()
    {
        var face = FontFace.LoadCff(NameKeyed().Build());

        FontSubset subset = FontSubsetter.Subset(face, Glyphs(B, Aacute));

        CffTable cff = subset.Face.Cff!;
        Assert.IsTrue(cff.IsCidKeyed);
        Assert.AreEqual("Adobe", cff.Registry);
        Assert.AreEqual("Identity", cff.Ordering);
        Assert.AreEqual(0, cff.Supplement);
        Assert.AreEqual(5, subset.GlyphCount, "Glyph IDs are kept up to B (4).");
        Assert.AreEqual(5, cff.CidCount);
        for (int glyph = 0; glyph < subset.GlyphCount; glyph++)
        {
            Assert.AreEqual(glyph, cff.Charset.GetId(glyph), "CID of glyph " + glyph);
            Assert.AreEqual(0, cff.GetFontDictIndex(glyph));
            Assert.IsTrue(subset.Face.TryGetGlyphByCid(glyph, out ushort found));
            Assert.AreEqual(glyph, found);
        }

        Assert.AreEqual(1, cff.FontDictCount);
        Assert.IsNull(cff.Encoding);
        Assert.IsFalse(cff.TopDict.Contains(CffDict.FontMatrix), "The FontMatrix moves to the Font DICT.");
        CollectionAssert.AreEqual(s_defaultMatrix, cff.GetFontDictMatrix(0).ToArray());
        Assert.AreEqual(1, cff.GetPrivateDict(0).LocalSubrs.Count, "The local subroutine that A calls.");
        Assert.AreEqual(500, cff.GetPrivateDict(0).DefaultWidthX);
        Assert.AreEqual(600, cff.GetPrivateDict(0).NominalWidthX);
        Assert.AreEqual("TestFont", cff.FontName);
        Assert.AreEqual(1000, subset.Face.UnitsPerEm);
        AssertOutlinesKept(face, subset);
    }

    [TestMethod]
    [Requirement("FR-PDF-182")]
    public void AccentedCharacter_IsWrittenAsItsOutline_AndOtherCharstringsAreCopied()
    {
        var face = FontFace.LoadCff(NameKeyed().Build());

        FontSubset subset = FontSubsetter.Subset(face, Glyphs(Aacute));

        CffTable cff = subset.Face.Cff!;

        // Base A (local subroutine: 400 0 rlineto -200 600 rlineto) and acute (150 650, 100 100, -50 0) shifted by (50, 100), width
        // 600 + 100: rmoveto, rlineto, rlineto, rmoveto from (200, 600) to (200, 750), rlineto, rlineto, endchar.
        byte[] expected = Cs.Build(100, 0, 0, "rmoveto", 400, 0, "rlineto", -200, 600, "rlineto", 0, 150, "rmoveto", 100, 100, "rlineto", -50, 0, "rlineto", "endchar");
        CollectionAssert.AreEqual(expected, cff.GetCharstring(Aacute).ToArray());
        CollectionAssert.AreEqual(face.Cff!.GetCharstring(A).ToArray(), cff.GetCharstring(A).ToArray());
        CollectionAssert.AreEqual(face.Cff.GetCharstring(Acute).ToArray(), cff.GetCharstring(Acute).ToArray());
        Assert.AreEqual(700, subset.Face.GetGlyphMetrics(Aacute).Advance);
        AssertOutlinesKept(face, subset);
    }

    [TestMethod]
    [Requirement("FR-PDF-182")]
    public void NameKeyedFont_WithAnExplicitMatrix_MovesItToTheFontDict()
    {
        CffFontBuilder builder = NameKeyed();

        // FontMatrix 0.0005 0 0 0.0005 0 0: reals 0.0005 (BCD a 0 0 0 5 f) and integers 0.
        byte[] half = [30, 0xA0, 0x00, 0x5F];
        builder.ExtraTopDict = [.. half, 139, 139, .. half, 139, 139, 12, 7];
        var face = FontFace.LoadCff(builder.Build());

        FontSubset subset = FontSubsetter.Subset(face, Glyphs(B));

        CffTable cff = subset.Face.Cff!;
        Assert.IsFalse(cff.TopDict.Contains(CffDict.FontMatrix));
        CollectionAssert.AreEqual(new[] { 0.0005, 0, 0, 0.0005, 0, 0 }, cff.GetFontDictMatrix(0).ToArray());
        Assert.AreEqual(2000, subset.Face.UnitsPerEm);
        AssertOutlinesKept(face, subset);
    }

    [TestMethod]
    [Requirement("FR-PDF-182")]
    public void CidKeyedFont_IsRekeyedToIdentity_AndKeepsItsFontDicts()
    {
        var face = FontFace.LoadCff(CidKeyed().Build());

        FontSubset subset = FontSubsetter.Subset(face, Glyphs(2));

        CffTable cff = subset.Face.Cff!;
        Assert.AreEqual("Adobe", cff.Registry);
        Assert.AreEqual("Identity", cff.Ordering);
        Assert.AreEqual(0, cff.Supplement);
        Assert.AreEqual(3, cff.CidCount);

        // .notdef and the placeholder 1 use Font DICT 0; glyph 2 Font DICT 1 of the source, which stays 1.
        CollectionAssert.AreEqual(s_identityCids, Enumerable.Range(0, 3).Select(cff.Charset.GetId).ToArray());
        CollectionAssert.AreEqual(s_rekeyedFontDicts, Enumerable.Range(0, 3).Select(cff.GetFontDictIndex).ToArray());
        Assert.AreEqual(2, cff.FontDictCount);
        Assert.AreEqual(700, cff.GetPrivateDict(1).DefaultWidthX);
        Assert.AreEqual(1, cff.GetPrivateDict(1).LocalSubrs.Count);
        AssertOutlinesKept(face, subset);
    }

    [TestMethod]
    [Requirement("FR-LYT-361")]
    public void IdentityOutput_IsDeterministic_AndDiffersOnlyWhenAskedFor()
    {
        byte[] first = FontSubsetter.Subset(FontFace.LoadCff(NameKeyed().Build()), Glyphs(Aacute)).FontProgram.ToArray();
        byte[] second = FontSubsetter.Subset(FontFace.LoadCff(NameKeyed().Build()), Glyphs(Aacute)).FontProgram.ToArray();
        FontSubset plain = FontSubsetter.Subset(FontFace.LoadCff(NameKeyed().Build()), Glyphs(Aacute) with { IdentityCidKeyed = false });

        CollectionAssert.AreEqual(first, second);
        Assert.IsFalse(plain.Face.Cff!.IsCidKeyed);
    }

    private static SubsetRequest Glyphs(params int[] glyphs)
    {
        return new SubsetRequest(new HashSet<int>(), new HashSet<ushort>(glyphs.Select(static g => (ushort)g)), RetainGlyphIds: true) { IdentityCidKeyed = true };
    }

    private static void AssertOutlinesKept(FontFace face, FontSubset subset)
    {
        foreach (ushort glyph in subset.KeptGlyphs)
        {
            Assert.AreEqual(face.GetOutline(glyph).Path.ToString(), subset.Face.GetOutline(glyph).Path.ToString(), "outline of glyph " + glyph);
            Assert.AreEqual(face.GetGlyphMetrics(glyph).Advance, subset.Face.GetGlyphMetrics(glyph).Advance, "advance of glyph " + glyph);
        }
    }

    /// <summary>A name-keyed font: .notdef, A (calls a local subroutine), acute (width 700), Aacute (A with acute at 50 100), B.</summary>
    private static CffFontBuilder NameKeyed()
    {
        var builder = new CffFontBuilder();
        builder.Strings.Add("Aacute");
        builder.Glyphs.Add(Cs.Build("endchar"));
        builder.Glyphs.Add(Cs.Build(0, 0, "rmoveto", -107, "callsubr", "endchar"));
        builder.Glyphs.Add(Cs.Build(100, 150, 650, "rmoveto", 100, 100, "rlineto", -50, 0, "rlineto", "endchar"));
        builder.Glyphs.Add(Cs.Build(100, 50, 100, 0x41, 0xC2, "endchar"));
        builder.Glyphs.Add(Cs.Build(0, 0, "rmoveto", 0, 700, "rlineto", 300, 0, 100, 100, 0, 200, "rrcurveto", "endchar"));
        builder.LocalSubrs.Add(Cs.Build(400, 0, "rlineto", -200, 600, "rlineto", "return"));
        builder.Charset = [0, 0, 34, 0, 125, 1, 135, 0, 35];
        return builder;
    }

    /// <summary>A CID-keyed font (Adobe-Japan1-0 by its strings): glyphs 1 and 2 with CIDs 100 and 200 in Font DICTs 0 and 1.</summary>
    private static CffFontBuilder CidKeyed()
    {
        var builder = new CffFontBuilder
        {
            FontDicts =
            [
                new CffTestFontDict(500, 600, []),
                new CffTestFontDict(700, 600, [Cs.Build(0, 50, "rlineto", "return")]),
            ],
            FdSelect = [0, 0, 0, 1],
            Charset = [0, 0, 100, 0, 200],
        };
        builder.Strings.AddRange(["Adobe", "Japan1"]);
        builder.Glyphs.Add(Cs.Build("endchar"));
        builder.Glyphs.Add(Cs.Build(0, 0, "rmoveto", 10, 10, "rlineto", "endchar"));
        builder.Glyphs.Add(Cs.Build(0, 0, "rmoveto", -107, "callsubr", 20, 0, "rlineto", "endchar"));
        return builder;
    }
}
