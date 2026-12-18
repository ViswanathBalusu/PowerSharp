// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Cff;
using PowerSharp.Text.Fonts.OpenType.Tables;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Embedding;

/// <summary>
/// The CFF subsetter (T12.06.08, FR-LYT-360, FR-LYT-361): reachable subroutines kept in place or the charstrings desubroutinized, the
/// parts of accented characters, the rebuilt charset, encoding and String INDEX, and CID-keyed fonts with their Font DICTs.
/// </summary>
/// <remarks>
/// The synthetic fonts are written byte by byte with <see cref="CffFontBuilder"/>, so every expected subroutine, charstring, SID and
/// CID is the one Adobe Technical Notes #5176 and #5177 give for the font the test wrote, worked out by hand (local and global
/// subroutines have the bias 107 when there are fewer than 1240 of them). The bundled Noto Sans CJK SC, a CID-keyed font with many Font
/// DICTs, checks that real subsets read back and keep their outlines, advances and vertical origins in both modes.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CffSubsetterTests
{
    // The glyphs of the name-keyed font and their SIDs (TN5176 Appendix A: A is 34, B 35, C 36, D 37, acute 125; 391 on are custom).
    private const int A = 1;
    private const int B = 2;
    private const int C = 3;
    private const int D = 4;
    private const int Acute = 5;
    private const int Aacute = 6;
    private const int Unused = 7;
    private const uint SfntChecksumMagic = 0xB1B0AFBA;
    private const string Cjk = "Noto Sans CJK SC";

    private static readonly byte[] s_local0 = Cs.Build(100, 0, "rlineto", "return");
    private static readonly byte[] s_local1 = Cs.Build(0, 100, "rlineto", "return");
    private static readonly byte[] s_local2 = Cs.Build(50, 50, "rlineto", "return");
    private static readonly byte[] s_global0 = Cs.Build(-100, 0, "rlineto", "return");
    private static readonly byte[] s_global1 = Cs.Build(0, -100, "rlineto", "return");
    private static readonly int[] s_retainedSids = [34, 35, 36];
    private static readonly int[] s_retainedCids = [0, 10, 20, 30];
    private static readonly int[] s_retainedFontDicts = [0, 0, 0, 1];

    // ------------------------------------------------------------------ subroutines

    [TestMethod]
    [Requirement("FR-LYT-360")]
    public void Subset_KeepsTheReachedSubroutinesInPlace_AndEmptiesTheOthers()
    {
        var face = FontFace.LoadCff(NameKeyed().Build());

        FontSubset subset = FontSubsetter.Subset(face, Glyphs(A, C, D));

        CollectionAssert.AreEqual(new ushort[] { 0, A, C, D }, subset.KeptGlyphs.ToArray());
        CffTable cff = subset.Face.Cff!;
        CffIndex locals = cff.GetPrivateDict(0).LocalSubrs;

        // A calls local 0 and global 0, C computes the call of local 0, D calls local 2; local 1 (B) becomes a lone return so that
        // local 2 keeps its number, and global 1 (glyph 7 only) is left out at the end.
        Assert.AreEqual(3, locals.Count);
        CollectionAssert.AreEqual(s_local0, locals.GetItem(0).ToArray());
        CollectionAssert.AreEqual(new byte[] { 11 }, locals.GetItem(1).ToArray());
        CollectionAssert.AreEqual(s_local2, locals.GetItem(2).ToArray());
        Assert.AreEqual(1, cff.GlobalSubrCount);
        CollectionAssert.AreEqual(s_global0, cff.GlobalSubrs.GetItem(0).ToArray());

        // The charstrings are copied as they are.
        CffTable original = face.Cff!;
        for (int glyph = 0; glyph < subset.GlyphCount; glyph++)
        {
            Assert.IsTrue(subset.TryGetOriginalGlyphId((ushort)glyph, out ushort source));
            CollectionAssert.AreEqual(original.GetCharstring(source).ToArray(), cff.GetCharstring(glyph).ToArray(), "glyph " + source);
        }

        AssertOutlinesAndAdvancesKept(face, subset);
    }

    [TestMethod]
    [Requirement("FR-LYT-360")]
    public void Subset_Desubroutinized_InlinesEveryCall_AndHasNoSubroutines()
    {
        var face = FontFace.LoadCff(NameKeyed().Build());

        FontSubset subset = FontSubsetter.Subset(face, Glyphs(A, C, D) with { Desubroutinize = true });

        CffTable cff = subset.Face.Cff!;
        Assert.AreEqual(0, cff.GlobalSubrCount);
        Assert.AreEqual(0, cff.GetPrivateDict(0).LocalSubrs.Count);
        Assert.IsFalse(cff.GetPrivateDict(0).Dict.Contains(CffDict.Subrs));

        // The number before a call is left out; a computed one is popped with drop. Returns are not written.
        CollectionAssert.AreEqual(Cs.Build(10, 20, "rmoveto", 100, 0, "rlineto", -100, 0, "rlineto", "endchar"), cff.GetCharstring(1).ToArray());
        CollectionAssert.AreEqual(Cs.Build(0, 0, "rmoveto", 5, 5, "rlineto", -110, 3, "add", "drop", 100, 0, "rlineto", "endchar"), cff.GetCharstring(2).ToArray());
        CollectionAssert.AreEqual(Cs.Build(0, 0, "rmoveto", 50, 50, "rlineto", "endchar"), cff.GetCharstring(3).ToArray());
        AssertOutlinesAndAdvancesKept(face, subset);
    }

    [TestMethod]
    [Requirement("FR-LYT-360")]
    public void Subset_Desubroutinized_KeepsTheSubroutinesWhenACharstringWouldBeTooLong()
    {
        // The subroutine is 100 lines of 16.16 numbers, 11 bytes each: 60 calls would make a charstring of 66,000 bytes.
        object[] line = [1.0, 0.0, "rlineto"];
        var builder = new CffFontBuilder();
        builder.LocalSubrs.Add(Cs.Build([.. Enumerable.Repeat(line, 100).SelectMany(static tokens => tokens), "return"]));
        builder.Glyphs.Add(Cs.Build("endchar"));
        builder.Glyphs.Add(Cs.Build([0, 0, "rmoveto", .. Enumerable.Repeat(new object[] { -107, "callsubr" }, 60).SelectMany(static tokens => tokens), "endchar"]));
        var face = FontFace.LoadCff(builder.Build());

        FontSubset subset = FontSubsetter.Subset(face, Glyphs(1) with { Desubroutinize = true });

        CffTable cff = subset.Face.Cff!;
        Assert.AreEqual(1, cff.GetPrivateDict(0).LocalSubrs.Count);
        CollectionAssert.AreEqual(builder.Glyphs[1], cff.GetCharstring(1).ToArray());
        AssertOutlinesAndAdvancesKept(face, subset);
    }

    // ------------------------------------------------------------------ accented characters, strings and encodings

    [TestMethod]
    [Requirement("FR-LYT-360")]
    public void Subset_KeepsTheBaseAndAccentOfAnAccentedCharacter_AndRebuildsTheStrings()
    {
        var face = FontFace.LoadCff(NameKeyed().Build());

        FontSubset subset = FontSubsetter.Subset(face, Glyphs(Aacute));

        CollectionAssert.AreEqual(new ushort[] { 0, A, Acute, Aacute }, subset.KeptGlyphs.ToArray());
        CffTable cff = subset.Face.Cff!;
        Assert.AreEqual(34, cff.Charset.GetId(1), "A");
        Assert.AreEqual(125, cff.Charset.GetId(2), "acute");

        // The custom strings in use, in their order: the glyph name (old 391) and the Notice (old 393); the name of glyph 7 is gone.
        Assert.AreEqual(391, cff.Charset.GetId(3));
        Assert.AreEqual("Aacute.alt", cff.GetString(391));
        Assert.AreEqual(392, cff.TopDict.GetInteger(CffDict.Notice, -1));
        Assert.AreEqual("Notice text", cff.GetString(392));
        Assert.IsNull(cff.GetString(393));
        Assert.IsFalse(cff.TopDict.Contains(CffDict.UniqueId), "UniqueID names the whole font.");
        Assert.AreEqual(-12, cff.TopDict.GetNumber(CffDict.ItalicAngle, 0));
        Assert.AreEqual(0.039625, cff.GetPrivateDict(0).Dict.GetNumber(CffDict.BlueScale, 0));
        Assert.AreEqual("TestFont", cff.FontName);
        AssertOutlinesAndAdvancesKept(face, subset);
        Assert.AreNotEqual(string.Empty, subset.Face.GetOutline(3).Path.ToString());
    }

    [TestMethod]
    [Requirement("FR-LYT-360")]
    public void Subset_OfACustomEncoding_MapsTheCodesOfTheKeptGlyphs()
    {
        CffFontBuilder builder = NameKeyed();

        // Format 0: one code for each glyph from 1 on.
        builder.Encoding = [0, 7, 0x41, 0x42, 0x43, 0x44, 0xC2, 0xE0, 0x55];
        var face = FontFace.LoadCff(builder.Build());

        FontSubset subset = FontSubsetter.Subset(face, Glyphs(Aacute));

        Assert.IsTrue(subset.Face.TryGetGlyphByCode(0x41, out ushort a));
        Assert.AreEqual(1, a);
        Assert.IsTrue(subset.Face.TryGetGlyphByCode(0xC2, out ushort acute));
        Assert.AreEqual(2, acute);
        Assert.IsTrue(subset.Face.TryGetGlyphByCode(0xE0, out ushort aacute));
        Assert.AreEqual(3, aacute);
        Assert.IsFalse(subset.Face.TryGetGlyphByCode(0x42, out _));
        Assert.IsFalse(subset.Face.TryGetGlyphByCode(0x55, out _));
        Assert.IsFalse(subset.Face.Cff!.Encoding!.IsPredefined);
    }

    [TestMethod]
    [Requirement("FR-LYT-360")]
    public void Subset_OfAPredefinedEncoding_KeepsIt()
    {
        var face = FontFace.LoadCff(NameKeyed().Build());

        FontSubset subset = FontSubsetter.Subset(face, Glyphs(B));

        CffEncoding encoding = subset.Face.Cff!.Encoding!;
        Assert.IsTrue(encoding.IsPredefined);
        Assert.AreEqual(0, encoding.Format, "Standard encoding.");
        Assert.IsTrue(subset.Face.TryGetGlyphByCode(0x42, out ushort b));
        Assert.AreEqual(1, b, "Code 0x42 is B in the Standard encoding, glyph 1 of the subset.");
    }

    [TestMethod]
    [Requirement("FR-LYT-360")]
    public void Subset_WritesBrokenGlyphsAndAccentedCharactersWithoutParts_AsEmptyGlyphs()
    {
        CffFontBuilder builder = NameKeyed();

        // Glyph 2 calls local subroutine 157, which does not exist; glyph 4 is an accented character whose accent (code 0xC1, grave)
        // has no glyph; glyph 7 is A with the broken B as its accent.
        builder.Glyphs[B] = Cs.Build(0, 0, "rmoveto", 50, "callsubr", "endchar");
        builder.Glyphs[D] = Cs.Build(0, 0, 0x41, 0xC1, "endchar");
        builder.Glyphs[Unused] = Cs.Build(0, 0, 0x41, 0x42, "endchar");
        var face = FontFace.LoadCff(builder.Build());

        FontSubset subset = FontSubsetter.Subset(face, Glyphs(D, Unused));

        CollectionAssert.AreEqual(new ushort[] { 0, A, B, D, Unused }, subset.KeptGlyphs.ToArray(), "The parts of glyph 7 are kept; glyph 4 has none.");
        CffTable cff = subset.Face.Cff!;
        CollectionAssert.AreEqual(face.Cff!.GetCharstring(A).ToArray(), cff.GetCharstring(1).ToArray());
        CollectionAssert.AreEqual(new byte[] { 14 }, cff.GetCharstring(2).ToArray());
        CollectionAssert.AreEqual(new byte[] { 14 }, cff.GetCharstring(3).ToArray());
        CollectionAssert.AreEqual(new byte[] { 14 }, cff.GetCharstring(4).ToArray());
        Assert.AreEqual(1, cff.GetPrivateDict(0).LocalSubrs.Count, "Local 0, which A calls; B fails before its call.");
        AssertOutlinesAndAdvancesKept(face, subset);
    }

    [TestMethod]
    [Requirement("FR-LYT-360")]
    public void Subset_WithRetainedGlyphIds_KeepsTheNamesOfThePlaceholders()
    {
        var face = FontFace.LoadCff(NameKeyed().Build());

        FontSubset subset = FontSubsetter.Subset(face, Glyphs(C) with { RetainGlyphIds = true });

        Assert.AreEqual(4, subset.GlyphCount);
        CffTable cff = subset.Face.Cff!;
        CollectionAssert.AreEqual(new byte[] { 14 }, cff.GetCharstring(1).ToArray());
        CollectionAssert.AreEqual(new byte[] { 14 }, cff.GetCharstring(2).ToArray());
        CollectionAssert.AreEqual(face.Cff!.GetCharstring(C).ToArray(), cff.GetCharstring(3).ToArray());
        CollectionAssert.AreEqual(s_retainedSids, Enumerable.Range(1, 3).Select(cff.Charset.GetId).ToArray());
        AssertOutlinesAndAdvancesKept(face, subset);
    }

    // ------------------------------------------------------------------ CID-keyed fonts

    [TestMethod]
    [Requirement("FR-LYT-360")]
    public void Subset_OfACidKeyedFont_KeepsTheCidsAndOnlyTheFontDictsInUse()
    {
        var face = FontFace.LoadCff(CidKeyed().Build());

        FontSubset subset = FontSubsetter.Subset(face, Glyphs(3));

        CffTable cff = subset.Face.Cff!;
        Assert.IsTrue(cff.IsCidKeyed);
        Assert.AreEqual("Adobe", cff.Registry);
        Assert.AreEqual("Identity", cff.Ordering);
        Assert.AreEqual(2, subset.GlyphCount);
        Assert.AreEqual(30, cff.Charset.GetId(1));

        // .notdef uses Font DICT 0 and glyph 3 Font DICT 2, which becomes 1; Font DICT 1 is left out.
        Assert.AreEqual(2, cff.FontDictCount);
        Assert.AreEqual(0, cff.GetFontDictIndex(0));
        Assert.AreEqual(1, cff.GetFontDictIndex(1));
        Assert.AreEqual(0, cff.GetPrivateDict(0).LocalSubrs.Count, ".notdef calls nothing.");
        Assert.AreEqual(1, cff.GetPrivateDict(1).LocalSubrs.Count);
        Assert.AreEqual(900, face.GetGlyphMetrics(3).Advance, "the default width of Font DICT 2");
        AssertOutlinesAndAdvancesKept(face, subset);
    }

    [TestMethod]
    [Requirement("FR-LYT-360")]
    public void Subset_OfACidKeyedFont_WithRetainedGlyphIds_KeepsEveryCid()
    {
        var face = FontFace.LoadCff(CidKeyed().Build());

        FontSubset subset = FontSubsetter.Subset(face, Glyphs(3) with { RetainGlyphIds = true, Desubroutinize = true });

        CffTable cff = subset.Face.Cff!;
        Assert.AreEqual(4, subset.GlyphCount);
        CollectionAssert.AreEqual(s_retainedCids, Enumerable.Range(0, 4).Select(cff.Charset.GetId).ToArray());
        CollectionAssert.AreEqual(s_retainedFontDicts, Enumerable.Range(0, 4).Select(cff.GetFontDictIndex).ToArray());
        CollectionAssert.AreEqual(Cs.Build(0, 0, "rmoveto", 0, 50, "rlineto", "endchar"), cff.GetCharstring(3).ToArray());
        Assert.AreEqual(0, cff.GetPrivateDict(1).LocalSubrs.Count);
        AssertOutlinesAndAdvancesKept(face, subset);
    }

    // ------------------------------------------------------------------ the font around the CFF table

    [TestMethod]
    [Requirement("FR-LYT-361")]
    public void Subset_IsDeterministic_AndWritesAnOpenTypeCffFont()
    {
        byte[] first = FontSubsetter.Subset(FontFace.LoadCff(NameKeyed().Build()), Glyphs(A, Aacute)).FontProgram.ToArray();
        FontSubset second = FontSubsetter.Subset(FontFace.LoadCff(NameKeyed().Build()), Glyphs(A, Aacute));

        CollectionAssert.AreEqual(first, second.FontProgram.ToArray());
        Assert.AreEqual(0x4F54544Fu, BinaryPrimitives.ReadUInt32BigEndian(first), "OTTO");
        Assert.AreEqual(SfntChecksumMagic, SfntTestFonts.Checksum(first));
        Assert.AreEqual(FontOutlineFormat.Cff, second.Face.OutlineFormat);
        Assert.IsTrue(second.Face.GetTable(OpenTypeTag.Create("glyf")).IsEmpty);
        Assert.IsTrue(second.Face.GetTable(OpenTypeTag.Create("loca")).IsEmpty);
        byte[] maxp = second.Face.GetTable(OpenTypeTag.Create("maxp")).ToArray();
        Assert.AreEqual(0x00005000u, BinaryPrimitives.ReadUInt32BigEndian(maxp), "maxp 0.5");
        Assert.AreEqual(4, BinaryPrimitives.ReadUInt16BigEndian(maxp.AsSpan(4)));
    }

    [TestMethod]
    [Requirement("FR-LYT-360")]
    [Requirement("FR-LYT-361")]
    public void Subset_NotoSansCjk_InBothModes_ReparsesAndKeepsOutlinesAdvancesAndVerticalOrigins()
    {
        byte[] font = TestFontFiles.Get(Cjk).ReadAllBytes();
        var sink = new CollectingDiagnosticsSink();
        FontFace face = FontFace.Load(font, new FontLoadOptions { Diagnostics = sink })[0];
        const string Text = "汉字漢字かなカナ、ABC 123。中文日本語「」";
        var codePoints = new HashSet<int>();
        foreach (char c in Text)
        {
            codePoints.Add(c);
        }

        int faultsBefore = sink.Diagnostics.Count;
        FontSubset kept = FontSubsetter.Subset(face, new SubsetRequest(codePoints));
        FontSubset flat = FontSubsetter.Subset(face, new SubsetRequest(codePoints) { Desubroutinize = true });

        Assert.AreEqual(faultsBefore, sink.Diagnostics.Count, "Subsetting reports nothing.");
        CollectionAssert.AreEqual(kept.FontProgram.ToArray(), FontSubsetter.Subset(face, new SubsetRequest(codePoints)).FontProgram.ToArray(), "Deterministic.");
        CollectionAssert.AreEqual(kept.KeptGlyphs.ToArray(), flat.KeptGlyphs.ToArray());
        VorgTable vorg = Vorg(face);
        foreach (FontSubset subset in new[] { kept, flat })
        {
            var reloadSink = new CollectingDiagnosticsSink();
            IReadOnlyList<FontFace> reloaded = FontFace.Load(subset.FontProgram, new FontLoadOptions { Diagnostics = reloadSink });
            Assert.HasCount(1, reloaded);
            Assert.IsEmpty(reloadSink.Diagnostics, string.Join("; ", reloadSink.Diagnostics.Select(static d => d.Code.Value + " " + d.Message)));
            Assert.AreEqual(SfntChecksumMagic, SfntTestFonts.Checksum(subset.FontProgram.ToArray()));
            Assert.IsLessThan(face.GlyphCount / 50, subset.GlyphCount);
            Assert.IsTrue(subset.Face.Cff!.IsCidKeyed);
            Assert.IsLessThan(face.Cff!.FontDictCount + 1, subset.Face.Cff.FontDictCount + 1);
            Assert.IsLessThan(face.GetTable(OpenTypeTag.Create("CFF ")).Length / 20, subset.Face.GetTable(OpenTypeTag.Create("CFF ")).Length);
            AssertOutlinesAndAdvancesKept(face, subset);

            VorgTable subsetVorg = Vorg(subset.Face);
            Assert.AreEqual(vorg.DefaultVertOriginY, subsetVorg.DefaultVertOriginY);
            foreach (ushort original in subset.KeptGlyphs)
            {
                Assert.IsTrue(subset.TryGetSubsetGlyphId(original, out ushort mapped));
                Assert.AreEqual(vorg.GetVertOriginY(original), subsetVorg.GetVertOriginY(mapped), "vertical origin of glyph " + original);
                Assert.AreEqual(face.Cff!.GetCharstring(original).Length > 1, subset.Face.Cff.GetCharstring(mapped).Length > 1, "glyph " + original);
            }
        }

        Assert.AreEqual(0, flat.Face.Cff!.GlobalSubrCount);
        Assert.IsGreaterThan(0, kept.Face.Cff!.GlobalSubrCount);
        Assert.IsTrue(face.Cff!.IsCidKeyed);
    }

    // ------------------------------------------------------------------ helpers

    private static SubsetRequest Glyphs(params int[] glyphs)
    {
        return new SubsetRequest(new HashSet<int>(), new HashSet<ushort>(glyphs.Select(static g => (ushort)g)));
    }

    private static VorgTable Vorg(FontFace face)
    {
        return VorgTable.Load(face.Directory, new DiagnosticsReporter(DiagnosticsSinks.Null))!;
    }

    private static void AssertOutlinesAndAdvancesKept(FontFace face, FontSubset subset)
    {
        foreach (ushort original in subset.KeptGlyphs)
        {
            Assert.IsTrue(subset.TryGetSubsetGlyphId(original, out ushort mapped));
            Assert.AreEqual(face.GetOutline(original).Path.ToString(), subset.Face.GetOutline(mapped).Path.ToString(), "outline of glyph " + original);
            Assert.AreEqual(face.GetGlyphMetrics(original).Advance, subset.Face.GetGlyphMetrics(mapped).Advance, "advance of glyph " + original);
            Assert.AreEqual(face.GetGlyphMetrics(original).SideBearing, subset.Face.GetGlyphMetrics(mapped).SideBearing, "side bearing of glyph " + original);
            Assert.AreEqual(face.GetGlyphMetrics(original).Bounds, subset.Face.GetGlyphMetrics(mapped).Bounds, "bounds of glyph " + original);
        }
    }

    /// <summary>The name-keyed font: glyphs 0 to 7 (see the constants), three local and two global subroutines, custom strings.</summary>
    private static CffFontBuilder NameKeyed()
    {
        var builder = new CffFontBuilder();
        builder.Strings.AddRange(["Aacute.alt", "Unused", "Notice text"]);
        builder.Glyphs.Add(Cs.Build("endchar"));
        builder.Glyphs.Add(Cs.Build(10, 20, "rmoveto", -107, "callsubr", -107, "callgsubr", "endchar"));
        builder.Glyphs.Add(Cs.Build(0, 0, "rmoveto", -106, "callsubr", "endchar"));
        builder.Glyphs.Add(Cs.Build(0, 0, "rmoveto", 5, 5, "rlineto", -110, 3, "add", "callsubr", "endchar"));
        builder.Glyphs.Add(Cs.Build(0, 0, "rmoveto", -105, "callsubr", "endchar"));
        builder.Glyphs.Add(Cs.Build(200, 600, "rmoveto", 50, 100, "rlineto", "endchar"));
        builder.Glyphs.Add(Cs.Build(0, 0, 0x41, 0xC2, "endchar"));
        builder.Glyphs.Add(Cs.Build(0, 0, "rmoveto", -106, "callgsubr", "endchar"));
        builder.LocalSubrs.AddRange([s_local0, s_local1, s_local2]);
        builder.GlobalSubrs.AddRange([s_global0, s_global1]);
        builder.Charset = [0, 0, 34, 0, 35, 0, 36, 0, 37, 0, 125, 1, 135, 1, 136];

        // Notice (393), UniqueID (dropped) and ItalicAngle -12 in the Top DICT; BlueScale 0.039625 as a real in the Private DICT.
        builder.ExtraTopDict = [.. CffFontBuilder.Int(393), .. CffFontBuilder.Op(CffDict.Notice), .. CffFontBuilder.Int(4711), .. CffFontBuilder.Op(CffDict.UniqueId), .. CffFontBuilder.Int(-12), .. CffFontBuilder.Op(CffDict.ItalicAngle)];
        builder.ExtraPrivateDict = [30, 0x0A, 0x03, 0x96, 0x25, 0xFF, .. CffFontBuilder.Op(CffDict.BlueScale)];
        return builder;
    }

    /// <summary>
    /// The CID-keyed font: glyphs 1 to 4 with CIDs 10, 20, 30 and 31 and Font DICTs 0, 1, 2 and 2; Font DICTs 0 and 2 have a local
    /// subroutine that glyphs 1 and 3 call.
    /// </summary>
    private static CffFontBuilder CidKeyed()
    {
        var builder = new CffFontBuilder
        {
            FontDicts =
            [
                new CffTestFontDict(500, 600, [Cs.Build(100, 0, "rlineto", "return")]),
                new CffTestFontDict(700, 600, []),
                new CffTestFontDict(900, 600, [Cs.Build(0, 50, "rlineto", "return")]),
            ],
            FdSelect = [0, 0, 0, 1, 2, 2],
            Charset = [0, 0, 10, 0, 20, 0, 30, 0, 31],
        };
        builder.Strings.AddRange(["Adobe", "Identity"]);
        builder.Glyphs.Add(Cs.Build("endchar"));
        builder.Glyphs.Add(Cs.Build(0, 0, "rmoveto", -107, "callsubr", "endchar"));
        builder.Glyphs.Add(Cs.Build(0, 0, "rmoveto", 10, 10, "rlineto", "endchar"));
        builder.Glyphs.Add(Cs.Build(0, 0, "rmoveto", -107, "callsubr", "endchar"));
        builder.Glyphs.Add(Cs.Build("endchar"));
        return builder;
    }
}
