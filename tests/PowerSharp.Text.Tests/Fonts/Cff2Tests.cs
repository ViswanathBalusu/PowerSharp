// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Cff;
using PowerSharp.Text.Fonts.OpenType.Tables;
using PowerSharp.Text.Fonts.Variations;
using PowerSharp.Text.Tests.Fonts.OpenType;
using PowerSharp.Text.Tests.Fonts.Variations;

namespace PowerSharp.Text.Tests.Fonts;

/// <summary>
/// <c>CFF2</c> charstrings (T12.15.04, FR-LYT-015, FR-LYT-332): the table structures with 32-bit INDEX counts, <c>blend</c> and
/// <c>vsindex</c> against the item variation store in charstrings and Private DICTs, the operand stack limit of 513, the <c>CFF2</c>
/// dialect of the Type 2 operators, damaged data, and varied outlines through <see cref="FontFace.GetOutline"/>. No <c>CFF2</c> font is
/// in the corpus, so the tables are written byte by byte (<see cref="Cff2FontBuilder"/>) and every expected coordinate is worked out by
/// hand in the comments.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class Cff2Tests
{
    private const int One = VariationCoordinates.One;

    // The regions of the test store, on the axes (wght, wdth) of VariableFontTestData.Fvar:
    //   R0 wght 0 to +1 (peak +1); R1 wght -1 to 0 (peak -1); R2 wdth 0 to +1 (peak +1).
    // Item variation data 0 refers to (R0, R1), so k = 2; data 1 refers to (R2), so k = 1.
    private static readonly (int Start, int Peak, int End)[][] s_regions =
    [
        [(0, One, One), (0, 0, 0)],
        [(-One, -One, 0), (0, 0, 0)],
        [(0, 0, 0), (0, One, One)],
    ];

    private static readonly double[] s_defaultMatrix = [0.001, 0, 0, 0.001, 0, 0];

    // FDSelect of the test font: glyphs 0-2 use Font DICT 0, glyph 3 Font DICT 1, glyphs 4-5 Font DICT 0.
    private static readonly int[] s_fontDicts = [0, 0, 0, 1, 0, 0];

    [TestMethod]
    [Requirement("FR-LYT-015")]
    public void Parse_ReadsTheStructures()
    {
        (Cff2Table table, CollectingDiagnosticsSink sink) = Parse(StandardFont().Build());

        Assert.AreEqual(2, table.MajorVersion);
        Assert.AreEqual(6, table.GlyphCount);
        Assert.AreEqual(2, table.FontDictCount);
        Assert.AreEqual(1, table.GlobalSubrs.Count);
        CollectionAssert.AreEqual(s_defaultMatrix, table.FontMatrix.ToArray());
        Assert.AreEqual(3, table.VariationStore!.RegionCount);
        Assert.AreEqual(2, table.VariationStore.DataCount);

        // FDSelect format 3: glyphs 0-2 use Font DICT 0, glyph 3 Font DICT 1, glyphs 4-5 Font DICT 0.
        int[] fontDicts = [.. Enumerable.Range(0, 6).Select(table.GetFontDictIndex)];
        CollectionAssert.AreEqual(s_fontDicts, fontDicts);
        Assert.AreEqual(0, table.GetVariationIndex(0));
        Assert.AreEqual(1, table.GetVariationIndex(1));
        Assert.AreEqual(1, table.GetPrivateDict(0).LocalSubrs.Count);
        Assert.IsEmpty(SfntTestFonts.Of(sink, "PS1202"));
    }

    [TestMethod]
    [Requirement("FR-LYT-015")]
    public void PrivateDict_Blend_KeepsTheDefaultValues()
    {
        // FD 0: -10 0 5 5 0 0 2 blend BlueValues. n = 2, k = 2: the defaults (-10, 0) stay, the deltas (5, 5) and (0, 0) go.
        (Cff2Table table, _) = Parse(StandardFont().Build());

        Assert.IsTrue(table.GetPrivateDict(0).Dict.TryGet(CffDict.BlueValues, out ReadOnlySpan<double> blueValues));
        CollectionAssert.AreEqual(new[] { -10.0, 0.0 }, blueValues.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-015")]
    [Requirement("FR-LYT-332")]
    [DataRow(0, "M 100 50 L 300 50 L 300 350 Z", DisplayName = "default: the default values")]
    [DataRow(One, "M 140 60 L 360 60 L 360 360 Z", DisplayName = "wght +1: R0 at 1")]
    [DataRow(One / 2, "M 120 55 L 330 55 L 330 355 Z", DisplayName = "wght +0.5: R0 at 0.5")]
    [DataRow(One / 4, "M 110 52.5 L 315 52.5 L 315 352.5 Z", DisplayName = "wght +0.25: fractional values")]
    [DataRow(-One, "M 80 50 L 240 50 L 240 350 Z", DisplayName = "wght -1: R1 at 1")]
    [DataRow(-One / 2, "M 90 50 L 270 50 L 270 350 Z", DisplayName = "wght -0.5: R1 at 0.5")]
    public void Blend_AtInstances_MatchesTheHandComputedOutline(int wght, string expected)
    {
        // Glyph 1: 100 50 40 -20 10 0 2 blend rmoveto 200 20 -40 1 blend hlineto 300 vlineto, with k = 2 (R0, R1):
        //   x = 100 + 40 s0 - 20 s1, y = 50 + 10 s0, dx = 200 + 20 s0 - 40 s1, then 300 up.
        //   wght 0.25: s0 = 0.25: x = 110, y = 52.5, dx = 205 -> 315.
        (Cff2Table table, CollectingDiagnosticsSink sink) = Parse(StandardFont().Build());

        Assert.AreEqual(expected, Draw(table, 1, [wght]));
        Assert.IsEmpty(SfntTestFonts.Of(sink, "PS1202"));
    }

    [TestMethod]
    [Requirement("FR-LYT-015")]
    [DataRow(0, 0, "M 10 10 L 110 10 L 110 110 Z", DisplayName = "default")]
    [DataRow(0, One, "M 10 10 L 140 10 L 140 110 Z", DisplayName = "wdth +1: R2 at 1")]
    [DataRow(One, 0, "M 10 10 L 110 10 L 110 110 Z", DisplayName = "wght +1: data 1 has no wght region")]
    [DataRow(One, One / 2, "M 10 10 L 125 10 L 125 110 Z", DisplayName = "wght +1, wdth +0.5")]
    public void Vsindex_InTheCharstringAndInThePrivateDict_SelectsTheItemVariationData(int wght, int wdth, string expected)
    {
        // Glyph 2 (Font DICT 0): 1 vsindex 10 10 rmoveto 100 30 1 blend 0 rlineto 0 100 rlineto; data 1 has k = 1 (R2): dx = 100 + 30 s2.
        // Glyph 3 (Font DICT 1, whose Private DICT has 1 vsindex) has the same charstring without the vsindex operator.
        (Cff2Table table, _) = Parse(StandardFont().Build());

        Assert.AreEqual(expected, Draw(table, 2, [wght, wdth]));
        Assert.AreEqual(expected, Draw(table, 3, [wght, wdth]));
    }

    [TestMethod]
    [Requirement("FR-LYT-015")]
    [DataRow(0, "M 0 0 L 50 0 L 50 100 Z")]
    [DataRow(One, "M 0 0 L 60 0 L 60 100 Z")]
    [DataRow(-One, "M 0 0 L 40 0 L 40 100 Z")]
    public void Subroutines_EndWithoutReturn_AndMayBlend(int wght, string expected)
    {
        // Glyph 4: 0 0 rmoveto -107 callgsubr 0 rlineto -107 callsubr. Global subr 0 is "50 10 -10 1 blend" (50 + 10 s0 - 10 s1, no
        // return); local subr 0 of Font DICT 0 is "0 100 rlineto". The bias of one subroutine is 107, so -107 calls subroutine 0.
        (Cff2Table table, _) = Parse(StandardFont().Build());

        Assert.AreEqual(expected, Draw(table, 4, [wght]));
    }

    [TestMethod]
    [Requirement("FR-LYT-015")]
    public void HintsAndCurves_WorkAsInType2_WithoutAWidth()
    {
        // Glyph 5: 10 20 hstemhm 0 0 rmoveto hintmask 0x80 10 0 20 30 0 40 rrcurveto. hstemhm has an even count, so no width is taken
        // (there never is one in CFF2); one stem gives a one-byte mask. The curve: (10, 0), (30, 30), (30, 70).
        (Cff2Table table, _) = Parse(StandardFont().Build());

        Assert.AreEqual("M 0 0 C 10 0 30 30 30 70 Z", Draw(table, 5, []));
        Assert.AreEqual(string.Empty, Draw(table, 0, []));
    }

    [TestMethod]
    [Requirement("FR-LYT-015")]
    public void OperandStack_Holds513Values()
    {
        // 513 operands: 1 1 ... rmoveto takes the first two and ignores the rest (excess operands are dropped). 514 overflow.
        // 60 operands of rlineto (more than the 48 of Type 2) draw 30 lines.
        object[] full = [.. Enumerable.Repeat<object>(1, 513), "rmoveto"];
        object[] over = [.. Enumerable.Repeat<object>(1, 514), "rmoveto"];
        object[] lines = [0, 0, "rmoveto", .. Enumerable.Repeat<object>(1, 60), "rlineto"];

        Assert.AreEqual(CharstringError.None, Interpret(Cs.Build(full), out _));
        Assert.AreEqual(CharstringError.StackOverflow, Interpret(Cs.Build(over), out _));
        Assert.AreEqual(CharstringError.None, Interpret(Cs.Build(lines), out CharstringPath path));
        Assert.AreEqual(32, path.CommandCount, "a move, 30 lines and the close");
    }

    [TestMethod]
    [Requirement("FR-LYT-015")]
    public void Blend_FillsTheStack_WithKDeltasPerValue()
    {
        // 128 values blended with k = 2 need 128 * 3 + 1 = 385 operands, more than Type 2 could hold; the 128 results are pairs of
        // rlineto (64 lines). At wght +1, every value 1 + 2 s0 - 1 s1 is 3: the lines end at (192, 192).
        var tokens = new List<object> { 0, 0, "rmoveto" };
        tokens.AddRange(Enumerable.Repeat<object>(1, 128));
        for (int i = 0; i < 128; i++)
        {
            tokens.AddRange([2, -1]);
        }

        tokens.AddRange([128, new byte[] { 16 }, "rlineto"]);
        Cff2FontBuilder builder = MinimalFont(Cs.Build([.. tokens]));
        (Cff2Table table, _) = Parse(builder.Build());
        var path = new CharstringPath();

        Assert.AreEqual(CharstringError.None, table.Interpret(1, path, table.CreateVariations([One])));
        Assert.AreEqual(66, path.CommandCount);
        Assert.AreEqual(192 << 16, path.Coordinates[^1]);
        Assert.AreEqual(192 << 16, path.Coordinates[^2]);
    }

    [TestMethod]
    [Requirement("FR-LYT-015")]
    [DataRow(new byte[] { 14 }, DisplayName = "endchar")]
    [DataRow(new byte[] { 11 }, DisplayName = "return")]
    [DataRow(new byte[] { 12, 0 }, DisplayName = "dotsection")]
    [DataRow(new byte[] { 140, 140, 12, 10 }, DisplayName = "add")]
    [DataRow(new byte[] { 12, 23 }, DisplayName = "random")]
    [DataRow(new byte[] { 140, 12, 27 }, DisplayName = "dup")]
    public void Type2OnlyOperators_AreReservedInCff2(byte[] charstring)
    {
        Assert.AreEqual(CharstringError.ReservedOperator, Interpret(charstring, out _));
    }

    [TestMethod]
    [Requirement("FR-LYT-015")]
    [DataRow("5 vsindex 1 2 3 1 blend", (int)CharstringError.InvalidOperand, DisplayName = "vsindex without item variation data")]
    [DataRow("1 2 1 blend", (int)CharstringError.StackUnderflow, DisplayName = "fewer operands than n (k + 1) + 1")]
    [DataRow("1 2 3 -1 blend", (int)CharstringError.InvalidOperand, DisplayName = "negative value count")]
    [DataRow("blend", (int)CharstringError.StackUnderflow, DisplayName = "no value count")]
    [DataRow("vsindex", (int)CharstringError.StackUnderflow, DisplayName = "vsindex without operand")]
    public void Blend_BrokenOperands_AreErrors(string program, int expected)
    {
        Assert.AreEqual((CharstringError)expected, Interpret(Charstring(program), out _));
    }

    [TestMethod]
    [Requirement("FR-LYT-015")]
    public void BrokenGlyph_IsDrawnEmpty_WithPS1202()
    {
        (Cff2Table table, CollectingDiagnosticsSink sink) = Parse(MinimalFont(Charstring("0 0 rmoveto 5 vsindex 1 2 3 1 blend rlineto")).Build());
        var recorder = new RecordingPathSink();

        Assert.IsFalse(table.TryDrawGlyph(1, recorder));
        Assert.IsEmpty(recorder.Commands);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1202"));
        Assert.IsFalse(table.TryDrawGlyph(6, recorder), "a glyph outside the font");
    }

    [TestMethod]
    [Requirement("FR-LYT-015")]
    public void WithoutAVariationStore_PlainGlyphsDraw_AndBlendsFail()
    {
        Cff2FontBuilder builder = StandardFont();
        builder.Store = null;
        builder.FontDicts[0] = new Cff2TestFontDict([], builder.FontDicts[0].LocalSubrs);
        builder.FontDicts[1] = new Cff2TestFontDict([], []);
        (Cff2Table table, CollectingDiagnosticsSink sink) = Parse(builder.Build());

        Assert.IsNull(table.VariationStore);
        Assert.IsNull(table.CreateVariations([One]));
        Assert.AreEqual("M 0 0 C 10 0 30 30 30 70 Z", Draw(table, 5, [One]));
        Assert.AreEqual(string.Empty, Draw(table, 1, []));
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1202"));
    }

    [TestMethod]
    [Requirement("FR-LYT-015")]
    public void Unusable_HeaderOrRequiredStructures_ThrowPS1201()
    {
        byte[] good = StandardFont().Build();
        AssertUnusable([2, 0, 5, 0]);
        AssertUnusable([.. new byte[] { 1 }, .. good[1..]]);
        AssertUnusable([.. good[..3], 0xFF, 0xFF, .. good[5..]]);
        AssertUnusable([.. good[..2], 4, .. good[3..]]);

        Cff2FontBuilder noCharStrings = StandardFont();
        noCharStrings.OmitCharStrings = true;
        AssertUnusable(noCharStrings.Build());

        Cff2FontBuilder noGlyphs = StandardFont();
        noGlyphs.Glyphs.Clear();
        AssertUnusable(noGlyphs.Build());

        Cff2FontBuilder noFdArray = StandardFont();
        noFdArray.FontDicts.Clear();
        AssertUnusable(noFdArray.Build());

        // A blend in the Top DICT cannot be resolved before the variation store is known.
        Cff2FontBuilder topBlend = StandardFont();
        topBlend.ExtraTopDict = [.. CffFontBuilder.Int(1), .. CffFontBuilder.Int(1), 23, .. CffFontBuilder.Op(CffDict.StrokeWidth)];
        AssertUnusable(topBlend.Build());
    }

    [TestMethod]
    [Requirement("FR-LYT-015")]
    public void VariationStore_OutsideTheTable_IsIgnoredWithPS1202()
    {
        Cff2FontBuilder builder = StandardFont();
        builder.StoreOffset = 0x7FFFFF00;
        (Cff2Table table, CollectingDiagnosticsSink sink) = Parse(builder.Build());

        // Without the store the Private DICT blend of Font DICT 0 cannot be read either: its defaults are used, with a second PS1202.
        Assert.IsNull(table.VariationStore);
        Assert.HasCount(2, SfntTestFonts.Of(sink, "PS1202"));
        Assert.AreEqual(string.Empty, Draw(table, 1, [One]));
    }

    [TestMethod]
    [Requirement("FR-LYT-015")]
    public void VariationStore_LongerThanTheTable_IsCutAtTheEnd()
    {
        Cff2FontBuilder builder = StandardFont();
        builder.StoreLength = 0xFFFF;
        (Cff2Table table, CollectingDiagnosticsSink sink) = Parse(builder.Build());

        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1202"));
        Assert.AreEqual("M 140 60 L 360 60 L 360 360 Z", Draw(table, 1, [One]));
    }

    [TestMethod]
    [Requirement("FR-LYT-015")]
    public void VariationStore_OfAnUnknownFormat_IsIgnoredWithPS1202()
    {
        Cff2FontBuilder builder = StandardFont();
        builder.Store = [0, 2, .. builder.Store![2..]];
        (Cff2Table table, CollectingDiagnosticsSink sink) = Parse(builder.Build());

        // The store and, without it, the Private DICT blend of Font DICT 0.
        Assert.IsNull(table.VariationStore);
        Assert.HasCount(2, SfntTestFonts.Of(sink, "PS1202"));
    }

    [TestMethod]
    [Requirement("FR-LYT-015")]
    public void DamagedFontDictParts_AreRepairedWithPS1202()
    {
        // FDSelect of an unknown format: every glyph uses Font DICT 0, so glyph 3 (written for vsindex 1) underflows at its blend.
        Cff2FontBuilder badSelect = StandardFont();
        badSelect.FdSelect = [9, 0, 0];
        (Cff2Table select, CollectingDiagnosticsSink selectSink) = Parse(badSelect.Build());
        Assert.AreEqual(0, select.GetFontDictIndex(3));
        Assert.HasCount(1, SfntTestFonts.Of(selectSink, "PS1202"));
        Assert.AreEqual(string.Empty, Draw(select, 3, []));

        // A vsindex in a Private DICT that names no item variation data: 0 is used.
        Cff2FontBuilder badVsindex = StandardFont();
        badVsindex.FontDicts[1] = new Cff2TestFontDict([.. CffFontBuilder.Int(7), CffDict.VsIndex], []);
        (Cff2Table vsindex, CollectingDiagnosticsSink vsindexSink) = Parse(badVsindex.Build());
        Assert.AreEqual(0, vsindex.GetVariationIndex(1));
        Assert.HasCount(1, SfntTestFonts.Of(vsindexSink, "PS1202"));

        // A Private DICT blend with too few operands: the DICT is malformed and its defaults are used (no local subroutines).
        Cff2FontBuilder badBlend = StandardFont();
        badBlend.FontDicts[0] = new Cff2TestFontDict([.. CffFontBuilder.Int(1), .. CffFontBuilder.Int(1), CffDict.Blend, CffDict.BlueValues], badBlend.FontDicts[0].LocalSubrs);
        (Cff2Table blend, CollectingDiagnosticsSink blendSink) = Parse(badBlend.Build());
        Assert.AreEqual(0, blend.GetPrivateDict(0).LocalSubrs.Count);
        Assert.HasCount(1, SfntTestFonts.Of(blendSink, "PS1202"));

        // A local Subr INDEX whose count runs past the table.
        Cff2FontBuilder badSubrs = StandardFont();
        badSubrs.FontDicts[0] = badSubrs.FontDicts[0] with { RawSubrs = [0x7F, 0, 0, 0, 1] };
        (Cff2Table subrs, CollectingDiagnosticsSink subrsSink) = Parse(badSubrs.Build());
        Assert.AreEqual(0, subrs.GetPrivateDict(0).LocalSubrs.Count);
        Assert.HasCount(1, SfntTestFonts.Of(subrsSink, "PS1202"));
    }

    [TestMethod]
    [Requirement("FR-LYT-015")]
    public void FdSelect_Format4_IsReadForCff2Only()
    {
        // Format 4: 3 ranges (0 -> 0), (3 -> 1), (4 -> 0), sentinel 6.
        byte[] format4 = new FontTableWriter().U8(4).U32(3).U32(0).U16(0).U32(3).U16(1).U32(4).U16(0).U32(6).ToArray();
        Cff2FontBuilder builder = StandardFont();
        builder.FdSelect = format4;
        (Cff2Table table, CollectingDiagnosticsSink sink) = Parse(builder.Build());

        CollectionAssert.AreEqual(s_fontDicts, Enumerable.Range(0, 6).Select(table.GetFontDictIndex).ToArray());
        Assert.IsEmpty(SfntTestFonts.Of(sink, "PS1202"));
        Assert.IsFalse(CffFdSelect.TryParse(format4, 0, 6, 2, out _, out _));
        Assert.IsTrue(CffFdSelect.TryParseCff2(format4, 0, 6, 2, out CffFdSelect? select, out _));
        Assert.AreEqual(4, select!.Format);
        Assert.IsFalse(CffFdSelect.TryParseCff2(format4, 0, 6, 1, out _, out _), "Font DICT 1 is not in an FDArray of one");
        Assert.IsFalse(CffFdSelect.TryParseCff2(format4.AsSpan(0, format4.Length - 4), 0, 6, 2, out _, out _), "no sentinel");
    }

    [TestMethod]
    [Requirement("FR-LYT-015")]
    public void Index_HasA32BitCount()
    {
        Assert.IsTrue(CffIndex.TryParseCff2(new byte[] { 0, 0, 0, 0 }, 0, out CffIndex empty, out _));
        Assert.AreEqual(0, empty.Count);
        Assert.AreEqual(4, empty.End);

        byte[] one = [0, 0, 0, 1, 1, 1, 3, 0xAA, 0xBB];
        Assert.IsTrue(CffIndex.TryParseCff2(one, 0, out CffIndex index, out string? fault), fault);
        Assert.AreEqual(1, index.Count);
        CollectionAssert.AreEqual(new byte[] { 0xAA, 0xBB }, index.GetItem(0).ToArray());
        Assert.AreEqual(9, index.End);

        Assert.IsFalse(CffIndex.TryParseCff2(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 1, 1 }, 0, out _, out _), "a count beyond the data");
        Assert.IsFalse(CffIndex.TryParseCff2(new byte[] { 0, 0, 0 }, 0, out _, out _), "a cut count");
        Assert.IsFalse(CffIndex.TryParseCff2(new byte[] { 0, 0, 0, 1 }, 0, out _, out _), "no offset size");
    }

    [TestMethod]
    [Requirement("FR-LYT-015")]
    public void Dict_Cff2Operators_AndTheOperandLimit()
    {
        // 24 is VariationStore in a CFF2 DICT and a reserved byte in a CFF DICT.
        byte[] variationStore = [.. CffFontBuilder.Int(100), 24];
        Assert.IsTrue(CffDict.TryParseCff2(variationStore, null, out CffDict dict, out _, out _));
        Assert.AreEqual(100, dict.GetInteger(CffDict.VariationStore, 0));
        Assert.IsFalse(CffDict.TryParse(variationStore, out _, out _, out _));

        byte[] full = [.. Enumerable.Repeat((byte)140, 513), 6];
        byte[] over = [.. Enumerable.Repeat((byte)140, 514), 6];
        Assert.IsTrue(CffDict.TryParseCff2(full, null, out _, out _, out _));
        Assert.IsFalse(CffDict.TryParseCff2(over, null, out _, out string? fault, out _));
        StringAssert.Contains(fault, "513");
    }

    [TestMethod]
    [Requirement("FR-LYT-015")]
    [Requirement("FR-LYT-332")]
    public void FontFace_GetOutline_VariesCff2Glyphs()
    {
        var sink = new CollectingDiagnosticsSink();
        FontFace face = FontFace.Load(Face(StandardFont().Build()), new FontLoadOptions { Diagnostics = sink }).Single();
        var heavy = VariationCoordinates.FromNormalized([One]);

        Assert.AreEqual(FontOutlineFormat.Cff2, face.OutlineFormat);
        Assert.AreEqual("M 100 50 L 300 50 L 300 350 Z", face.GetOutline(1).Path.ToString());
        Assert.AreEqual("M 140 60 L 360 60 L 360 360 Z", face.GetOutline(1, heavy).Path.ToString());
        Assert.AreEqual("M 80 50 L 240 50 L 240 350 Z", face.GetOutline(1, VariationCoordinates.FromNormalized([-One])).Path.ToString());
        Assert.AreEqual("M 10 10 L 140 10 L 140 110 Z", face.GetOutline(3, VariationCoordinates.FromNormalized([0, One])).Path.ToString());

        // Without HVAR the advance stays that of hmtx; the bounds are those of the varied outline, and the side bearing follows its xMin.
        GlyphMetrics metrics = face.GetGlyphMetrics(1, heavy);
        Assert.AreEqual(RectangleF.FromEdges(140, 60, 360, 360), metrics.Bounds);
        Assert.AreEqual(500, metrics.Advance);
        Assert.AreEqual(40, metrics.SideBearing);
        Assert.AreEqual(RectangleF.FromEdges(100, 50, 300, 350), face.GetGlyphMetrics(1).Bounds);
        Assert.IsEmpty(SfntTestFonts.Of(sink, "PS1202"), string.Join("; ", sink.Diagnostics.Select(static d => d.Message)));
    }

    [TestMethod]
    [Requirement("FR-LYT-015")]
    public void FontFace_UnusableCff2_GivesEmptyOutlinesWithPS1201()
    {
        var sink = new CollectingDiagnosticsSink();
        FontFace face = FontFace.Load(Face([2, 0, 5, 0]), new FontLoadOptions { Diagnostics = sink }).Single();

        Assert.IsTrue(face.GetOutline(1).IsEmpty);
        Assert.IsTrue(face.GetOutline(1, VariationCoordinates.FromNormalized([One])).IsEmpty);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1201"));
    }

    private static (Cff2Table Table, CollectingDiagnosticsSink Sink) Parse(byte[] data)
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("CFF2");
        return (Cff2Table.Parse(data, diagnostics), sink);
    }

    private static void AssertUnusable(byte[] data)
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("CFF2");
        Assert.ThrowsExactly<CorruptDocumentException>(() => Cff2Table.Parse(data, diagnostics));
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1201"));
    }

    private static string Draw(Cff2Table table, int glyphId, int[] coordinates)
    {
        var recorder = new RecordingPathSink();
        table.TryDrawGlyph(glyphId, recorder, table.CreateVariations(VariationCoordinates.FromNormalized(coordinates).Normalized));
        return recorder.Text;
    }

    // Runs glyph 1 of a minimal font with the store of the standard font.
    private static CharstringError Interpret(byte[] charstring, out CharstringPath path)
    {
        (Cff2Table table, _) = Parse(MinimalFont(charstring).Build());
        path = new CharstringPath();
        return table.Interpret(1, path, null);
    }

    /// <summary>Writes a CFF2 charstring: the tokens of <see cref="Cs.Parse"/>, with <c>vsindex</c> and <c>blend</c>.</summary>
    private static byte[] Charstring(string program)
    {
        return Cs.Build([.. Cs.Parse(program).Select(static token => token switch
        {
            "vsindex" => new byte[] { 15 },
            "blend" => new byte[] { 16 },
            _ => token,
        })]);
    }

    private static Cff2FontBuilder MinimalFont(byte[] glyph1)
    {
        var builder = new Cff2FontBuilder { Store = Cff2FontBuilder.VariationStore(s_regions, [0, 1], [2]) };
        builder.Glyphs.AddRange([[], glyph1]);
        builder.FontDicts.Add(new Cff2TestFontDict([], []));
        return builder;
    }

    /// <summary>The test font: six glyphs, one global subroutine, two Font DICTs and the store of <see cref="s_regions"/>.</summary>
    private static Cff2FontBuilder StandardFont()
    {
        var builder = new Cff2FontBuilder
        {
            Store = Cff2FontBuilder.VariationStore(s_regions, [0, 1], [2]),

            // Format 3: (0 -> 0), (3 -> 1), (4 -> 0), sentinel 6.
            FdSelect = new FontTableWriter().U8(3).U16(3).U16(0).U8(0).U16(3).U8(1).U16(4).U8(0).U16(6).ToArray(),
        };

        builder.Glyphs.AddRange(
        [
            [],
            Charstring("100 50 40 -20 10 0 2 blend rmoveto 200 20 -40 1 blend hlineto 300 vlineto"),
            Charstring("1 vsindex 10 10 rmoveto 100 30 1 blend 0 rlineto 0 100 rlineto"),
            Charstring("10 10 rmoveto 100 30 1 blend 0 rlineto 0 100 rlineto"),
            Charstring("0 0 rmoveto -107 callgsubr 0 rlineto -107 callsubr"),
            Cs.Build(10, 20, "hstemhm", 0, 0, "rmoveto", "hintmask", new byte[] { 0x80 }, 10, 0, 20, 30, 0, 40, "rrcurveto"),
        ]);
        builder.GlobalSubrs.Add(Charstring("50 10 -10 1 blend"));

        // FD 0: -10 0 5 5 0 0 2 blend BlueValues, local subr "0 100 rlineto". FD 1: 1 vsindex.
        byte[] blueValues = [.. new[] { -10, 0, 5, 5, 0, 0, 2 }.SelectMany(CffFontBuilder.Int), CffDict.Blend, CffDict.BlueValues];
        builder.FontDicts.Add(new Cff2TestFontDict(blueValues, [Cs.Build(0, 100, "rlineto")]));
        builder.FontDicts.Add(new Cff2TestFontDict([.. CffFontBuilder.Int(1), CffDict.VsIndex], []));
        return builder;
    }

    /// <summary>A variable OpenType face (axes wght and wdth of <see cref="VariableFontTestData.Fvar"/>) around a <c>CFF2</c> table.</summary>
    private static byte[] Face(byte[] cff2)
    {
        const int GlyphCount = 6;
        var hmtx = new FontTableWriter();
        for (int i = 0; i < GlyphCount; i++)
        {
            hmtx.U16(500).S16(0);
        }

        (string Tag, byte[] Data)[] tables =
        [
            ("head", TableBytes.Head(unitsPerEm: 1000, xMin: 0, yMin: 0, xMax: 1000, yMax: 1000)),
            ("hhea", TableBytes.Hhea(numberOfMetrics: GlyphCount)),
            ("maxp", TableBytes.Maxp05(GlyphCount)),
            ("hmtx", hmtx.ToArray()),
            ("cmap", TableBytes.Cmap((3, 1, TableBytes.CmapFormat4([new TableBytes.Segment('a', 'a', 1 - 'a'), new TableBytes.Segment(0xFFFF, 0xFFFF, 1)])))),
            ("OS/2", TableBytes.Os2(4)),
            ("post", TableBytes.PostHeader(0x00030000).ToArray()),
            ("name", VariableFontTestData.Names()),
            ("fvar", VariableFontTestData.Fvar()),
            ("CFF2", cff2),
        ];
        return SfntTestFonts.Font(SfntTestFonts.OpenTypeCff, tables);
    }
}

/// <summary>A Font DICT of a <see cref="Cff2FontBuilder"/> font: the first bytes of its Private DICT and its local subroutines.</summary>
/// <param name="PrivateDict">The Private DICT bytes before the <c>Subrs</c> entry.</param>
/// <param name="LocalSubrs">The local subroutines; none writes no <c>Subrs</c> entry unless <paramref name="RawSubrs"/> is set.</param>
/// <param name="RawSubrs">Bytes written in place of the local Subr INDEX, to damage it.</param>
internal sealed record Cff2TestFontDict(byte[] PrivateDict, IReadOnlyList<byte[]> LocalSubrs, byte[]? RawSubrs = null);

/// <summary>
/// Builds <c>CFF2</c> tables byte by byte (OpenType 1.9.1, "CFF2"): header, Top DICT, Global Subr INDEX, VariationStore, CharStrings,
/// FDSelect, FDArray, then each Private DICT with its local subroutines. Offsets use the five-byte DICT integer so that the layout is
/// known in one pass.
/// </summary>
internal sealed class Cff2FontBuilder
{
    public byte Major { get; set; } = 2;

    public List<byte[]> Glyphs { get; } = [];

    public List<byte[]> GlobalSubrs { get; } = [];

    public List<Cff2TestFontDict> FontDicts { get; } = [];

    public byte[]? FdSelect { get; set; }

    /// <summary>Gets or sets the item variation store, without the length that precedes it; <see langword="null"/> for none.</summary>
    public byte[]? Store { get; set; }

    /// <summary>Gets or sets the length written before the store, in place of its true length.</summary>
    public int? StoreLength { get; set; }

    /// <summary>Gets or sets the VariationStore offset of the Top DICT, in place of the true one.</summary>
    public int? StoreOffset { get; set; }

    public bool OmitCharStrings { get; set; }

    /// <summary>Gets or sets extra Top DICT bytes written first.</summary>
    public byte[] ExtraTopDict { get; set; } = [];

    /// <summary>Writes a <c>CFF2</c> INDEX: a 32-bit count, then as in CFF.</summary>
    public static byte[] Index(IReadOnlyList<byte[]> items)
    {
        if (items.Count == 0)
        {
            return [0, 0, 0, 0];
        }

        int total = items.Sum(static item => item.Length) + 1;
        int offSize = total <= 0xFF ? 1 : total <= 0xFFFF ? 2 : 3;
        var bytes = new List<byte> { (byte)(items.Count >> 24), (byte)(items.Count >> 16), (byte)(items.Count >> 8), (byte)items.Count, (byte)offSize };
        int offset = 1;
        for (int i = 0; i <= items.Count; i++)
        {
            for (int b = offSize - 1; b >= 0; b--)
            {
                bytes.Add((byte)(offset >> (8 * b)));
            }

            if (i < items.Count)
            {
                offset += items[i].Length;
            }
        }

        foreach (byte[] item in items)
        {
            bytes.AddRange(item);
        }

        return [.. bytes];
    }

    /// <summary>Writes an item variation store of format 1 whose item variation data have no rows, only region indexes (as in <c>CFF2</c>).</summary>
    /// <param name="regions">The regions: for each, the (start, peak, end) of each axis in <c>F2DOT14</c>.</param>
    /// <param name="data">The region indexes of each item variation data subtable.</param>
    /// <returns>The store.</returns>
    public static byte[] VariationStore((int Start, int Peak, int End)[][] regions, params int[][] data)
    {
        int axisCount = regions[0].Length;
        int regionList = 8 + (4 * data.Length);
        int position = regionList + 4 + (regions.Length * axisCount * 6);
        FontTableWriter writer = new FontTableWriter().U16(1).U32((uint)regionList).U16(data.Length);
        foreach (int[] indexes in data)
        {
            writer.U32((uint)position);
            position += 6 + (2 * indexes.Length);
        }

        writer.U16(axisCount).U16(regions.Length);
        foreach ((int Start, int Peak, int End)[] region in regions)
        {
            foreach ((int start, int peak, int end) in region)
            {
                writer.S16(start).S16(peak).S16(end);
            }
        }

        foreach (int[] indexes in data)
        {
            writer.U16(0).U16(0).U16(indexes.Length);
            foreach (int index in indexes)
            {
                writer.U16(index);
            }
        }

        return writer.ToArray();
    }

    public byte[] Build()
    {
        int topLength = TopDict(0, 0, 0, 0).Length;
        int position = 5 + topLength;
        byte[] globals = Index(GlobalSubrs);
        position += globals.Length;
        int storeOffset = position;
        byte[] store = Store is null ? [] : [(byte)((StoreLength ?? Store.Length) >> 8), (byte)(StoreLength ?? Store.Length), .. Store];
        position += store.Length;
        byte[] charStrings = Index(Glyphs);
        int charStringsOffset = position;
        position += charStrings.Length;
        int fdSelectOffset = position;
        position += FdSelect?.Length ?? 0;
        int fdArrayOffset = position;
        int privatePosition = position + Index([.. FontDicts.Select(static _ => FontDict(0, 0))]).Length;

        var fontDicts = new List<byte[]>();
        var privates = new List<byte>();
        foreach (Cff2TestFontDict fd in FontDicts)
        {
            bool hasSubrs = fd.LocalSubrs.Count > 0 || fd.RawSubrs is not null;

            // Subrs counts from the Private DICT, and the INDEX follows the DICT, whose length includes this six-byte entry.
            byte[] privateDict = hasSubrs ? [.. fd.PrivateDict, .. CffFontBuilder.Int32(fd.PrivateDict.Length + 6), CffDict.Subrs] : fd.PrivateDict;
            fontDicts.Add(FontDict(privateDict.Length, privatePosition + privates.Count));
            privates.AddRange(privateDict);
            if (hasSubrs)
            {
                privates.AddRange(fd.RawSubrs ?? Index(fd.LocalSubrs));
            }
        }

        byte[] top = TopDict(charStringsOffset, StoreOffset ?? storeOffset, fdArrayOffset, fdSelectOffset);
        return
        [
            Major, 0, 5, (byte)(top.Length >> 8), (byte)top.Length,
            .. top,
            .. globals,
            .. store,
            .. charStrings,
            .. FdSelect ?? [],
            .. FontDicts.Count == 0 ? [] : Index(fontDicts),
            .. privates,
        ];
    }

    private static byte[] FontDict(int privateSize, int privateOffset)
    {
        return [.. CffFontBuilder.Int32(privateSize), .. CffFontBuilder.Int32(privateOffset), CffDict.Private];
    }

    private byte[] TopDict(int charStrings, int store, int fdArray, int fdSelect)
    {
        var bytes = new List<byte>(ExtraTopDict);
        if (!OmitCharStrings)
        {
            bytes.AddRange([.. CffFontBuilder.Int32(charStrings), CffDict.CharStrings]);
        }

        if (Store is not null)
        {
            bytes.AddRange([.. CffFontBuilder.Int32(store), CffDict.VariationStore]);
        }

        if (FontDicts.Count > 0)
        {
            bytes.AddRange([.. CffFontBuilder.Int32(fdArray), .. CffFontBuilder.Op(CffDict.FdArray)]);
        }

        if (FdSelect is not null)
        {
            bytes.AddRange([.. CffFontBuilder.Int32(fdSelect), .. CffFontBuilder.Op(CffDict.FdSelect)]);
        }

        return [.. bytes];
    }
}
