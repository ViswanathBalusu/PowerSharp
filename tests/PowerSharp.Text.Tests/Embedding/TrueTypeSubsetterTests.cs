// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Layout;
using PowerSharp.Text.Shaping;
using PowerSharp.Text.Tests.Fonts;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Embedding;

/// <summary>
/// The TrueType subsetter (T12.06.07, FR-LYT-358, FR-LYT-359, FR-LYT-361, FR-LYT-363, TR-LYT-010): glyph collection with composites
/// and the GSUB closure, renumbered and retained glyph IDs, the rebuilt tables, the subset layout tables, deterministic output and the
/// extraction of a face from a collection.
/// </summary>
/// <remarks>
/// The synthetic font of this class is written table by table here, so every expected glyph set, table field and byte is the one the
/// OpenType 1.9.1 rules give for the font the test wrote, worked out by hand. The bundled Noto fonts check that real subsets read back,
/// keep their outlines and shape the used text as the whole font does.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TrueTypeSubsetterTests
{
    // The glyphs of the synthetic font.
    private const int A = 1;
    private const int B = 2;
    private const int F = 3;
    private const int I = 4;
    private const int FiLigature = 5;
    private const int C = 6;
    private const int Unused = 7;
    private const int Emoji = 8;
    private const int AlternateA = 9;
    private const int EmojiVariant = 10;
    private const int GlyphCount = 11;

    private const int EmojiCodePoint = 0x1F600;
    private const int Selector = 0xFE01;
    private const uint SfntChecksumMagic = 0xB1B0AFBA;

    // The layout tables of the test font give every feature to the latn script only through its TRK language system.
    private static readonly ScriptTag s_latin = ScriptTag.Parse("Latn");
    private static readonly LanguageSystemTag s_turkish = LanguageSystemTag.FromLanguage("tr");

    private static readonly int[] s_advances = [500, 600, 700, 550, 300, 800, 700, 400, 1000, 600, 500];
    private static readonly byte[] s_fpgm = [0xB0, 0x01, 0x2C, 0x00];
    private static readonly byte[] s_prep = [0xB0, 0x00];
    private static readonly byte[] s_cvt = [0x00, 0x10, 0x00, 0x20];

    // ------------------------------------------------------------------ glyph collection and numbering

    [TestMethod]
    [Requirement("FR-LYT-358")]
    [Requirement("FR-LYT-359")]
    [Requirement("TR-LYT-010")]
    public void Subset_CompositeComponentsAreKept_AndGlyphsAreRenumberedInAscendingOrder()
    {
        (FontFace face, CollectingDiagnosticsSink sink) = LoadTestFont();

        FontSubset subset = FontSubsetter.Subset(face, Request("AC"));

        // C (6) is a composite of A (1) and B (2): .notdef, A, B and C stay, numbered 0, 1, 2, 3.
        CollectionAssert.AreEqual(new ushort[] { 0, A, B, C }, subset.KeptGlyphs.ToArray());
        Assert.AreEqual(4, subset.GlyphCount);
        Assert.AreEqual(4, subset.Face.GlyphCount);
        Assert.IsFalse(subset.RetainsGlyphIds);
        AssertMapping(subset, (0, 0), (A, 1), (B, 2), (C, 3));
        Assert.IsFalse(subset.TryGetSubsetGlyphId(F, out _));
        CollectionAssert.AreEqual(new Dictionary<int, ushort> { ['A'] = 1, ['C'] = 3 }, subset.CharacterMap.ToDictionary());
        Assert.IsTrue(subset.Face.TryGetGlyph('C', out ushort c));
        Assert.AreEqual(3, c);
        Assert.IsFalse(subset.Face.TryGetGlyph('B', out _), "B is kept as a component, but it was not asked for, so the cmap does not map it.");
        AssertOutlinesAndAdvancesKept(face, subset);
        AssertNoFaults(sink);
    }

    [TestMethod]
    [Requirement("FR-LYT-359")]
    public void Subset_RetainGlyphIds_KeepsTheOriginalIdsAndEmptiesTheOthers()
    {
        (FontFace face, _) = LoadTestFont();

        FontSubset subset = FontSubsetter.Subset(face, Request("C") with { RetainGlyphIds = true });

        CollectionAssert.AreEqual(new ushort[] { 0, A, B, C }, subset.KeptGlyphs.ToArray());
        Assert.IsTrue(subset.RetainsGlyphIds);
        Assert.AreEqual(C + 1, subset.GlyphCount, "The subset ends at the highest kept glyph.");
        Assert.AreEqual(C + 1, subset.Face.GlyphCount);
        AssertMapping(subset, (0, 0), (A, A), (B, B), (C, C));
        Assert.IsFalse(subset.TryGetOriginalGlyphId(F, out _), "Glyph 3 is a placeholder.");
        foreach (ushort placeholder in new ushort[] { F, I, FiLigature })
        {
            Assert.IsTrue(subset.Face.GetOutline(placeholder).IsEmpty, "glyph " + placeholder);
        }

        Assert.IsTrue(subset.Face.TryGetGlyph('C', out ushort c));
        Assert.AreEqual(C, c);
        AssertOutlinesAndAdvancesKept(face, subset);
    }

    [TestMethod]
    [Requirement("FR-LYT-358")]
    public void Subset_ExtraGlyphsAreKept_AndIdsOrCodePointsOutsideTheFontAreIgnored()
    {
        (FontFace face, _) = LoadTestFont();

        FontSubset subset = FontSubsetter.Subset(face, new SubsetRequest(new HashSet<int> { 'B', 0x10FFFF + 1, -5, 'Z' }, new HashSet<ushort> { Unused, 500 }));

        CollectionAssert.AreEqual(new ushort[] { 0, B, Unused }, subset.KeptGlyphs.ToArray());
        CollectionAssert.AreEqual(new Dictionary<int, ushort> { ['B'] = 1 }, subset.CharacterMap.ToDictionary(), "Z is not in the font, so it maps to nothing.");
        AssertOutlinesAndAdvancesKept(face, subset);
    }

    [TestMethod]
    [Requirement("FR-LYT-358")]
    public void Subset_LayoutClosure_AddsLigaturesAndTheOutputsOfContextLookups()
    {
        (FontFace face, _) = LoadTestFont();

        FontSubset ligature = FontSubsetter.Subset(face, Request("fi"));
        FontSubset withoutClosure = FontSubsetter.Subset(face, Request("fi") with { LayoutClosure = false });
        FontSubset context = FontSubsetter.Subset(face, new SubsetRequest(new HashSet<int> { EmojiCodePoint }));

        // liga: f i -> fi. calt: a chained context on the emoji calls lookup 2, which no feature names: emoji -> glyph 10, a
        // composite of glyph 7, which the composite closure then adds.
        CollectionAssert.AreEqual(new ushort[] { 0, F, I, FiLigature }, ligature.KeptGlyphs.ToArray());
        CollectionAssert.AreEqual(new ushort[] { 0, F, I }, withoutClosure.KeptGlyphs.ToArray());
        CollectionAssert.AreEqual(new ushort[] { 0, Unused, Emoji, EmojiVariant }, context.KeptGlyphs.ToArray());
        AssertOutlinesAndAdvancesKept(face, context);
    }

    // ------------------------------------------------------------------ rebuilt tables

    [TestMethod]
    [Requirement("FR-LYT-358")]
    public void Subset_RebuildsHeadHheaHmtxMaxpAndOs2()
    {
        (FontFace face, _) = LoadTestFont();

        FontSubset subset = FontSubsetter.Subset(face, Request("AC"));

        byte[] head = Table(subset, "head");
        Assert.AreEqual(0, S16(head, 36), "xMin");
        Assert.AreEqual(0, S16(head, 38), "yMin");
        Assert.AreEqual(1090, S16(head, 40), "xMax: C puts B at x = 600, and B ends at 490.");
        Assert.AreEqual(700, S16(head, 42), "yMax");
        Assert.AreEqual(0, S16(head, 50), "The glyf of four small glyphs fits the short loca format.");
        Assert.AreEqual(2 * 5, Table(subset, "loca").Length);

        // The advances of the kept glyphs are 500, 600, 700, 700: the last one repeats, so three long metrics.
        byte[] hhea = Table(subset, "hhea");
        Assert.AreEqual(3, U16(hhea, 34), "numberOfHMetrics");
        Assert.AreEqual(700, U16(hhea, 10), "advanceWidthMax");
        byte[] hmtx = Table(subset, "hmtx");
        Assert.AreEqual((3 * 4) + 2, hmtx.Length);
        Assert.AreEqual("500 600 700", $"{U16(hmtx, 0)} {U16(hmtx, 4)} {U16(hmtx, 8)}");

        // Without hinting nothing needs zones, storage, functions or a stack.
        byte[] maxp = Table(subset, "maxp");
        Assert.AreEqual(4, U16(maxp, 4), "numGlyphs");
        Assert.AreEqual("100 101 102 103 1 0 0 0 0 0 0 111 112", string.Join(" ", Enumerable.Range(0, 13).Select(i => U16(maxp, 6 + (2 * i)))));

        byte[] os2 = Table(subset, "OS/2");
        Assert.AreEqual('A', U16(os2, 64), "usFirstCharIndex");
        Assert.AreEqual('C', U16(os2, 66), "usLastCharIndex");
        Assert.AreEqual(0x0003_0000u, BinaryPrimitives.ReadUInt32BigEndian(Table(subset, "post")), "post format 3 by default");
    }

    [TestMethod]
    [Requirement("FR-LYT-358")]
    public void Subset_WithoutHinting_InstructionsAndHintingTablesAreRemoved()
    {
        (FontFace face, _) = LoadTestFont();

        FontSubset subset = FontSubsetter.Subset(face, Request("AC"));

        CollectionAssert.AreEqual(GlyphA(instructionLength: 0), Glyph(subset, 1));
        CollectionAssert.AreEqual(GlyphC(withInstructions: false), Glyph(subset, 3));
        Assert.IsTrue(subset.Face.GetTable(OpenTypeTag.Create("fpgm")).IsEmpty);
        Assert.IsTrue(subset.Face.GetTable(OpenTypeTag.Create("prep")).IsEmpty);
        Assert.IsTrue(subset.Face.GetTable(OpenTypeTag.Create("cvt ")).IsEmpty);
    }

    [TestMethod]
    [Requirement("FR-LYT-358")]
    public void Subset_KeepHinting_KeepsInstructionsAndHintingTables()
    {
        (FontFace face, _) = LoadTestFont();

        FontSubset subset = FontSubsetter.Subset(face, Request("AC") with { KeepHinting = true });

        CollectionAssert.AreEqual(GlyphA(instructionLength: 3), Glyph(subset, 1));
        CollectionAssert.AreEqual(GlyphC(withInstructions: true), Glyph(subset, 3), "A and B keep their IDs, so C is unchanged.");
        CollectionAssert.AreEqual(s_fpgm, Table(subset, "fpgm"));
        CollectionAssert.AreEqual(s_prep, Table(subset, "prep"));
        CollectionAssert.AreEqual(s_cvt, Table(subset, "cvt "));
        Assert.AreEqual(104, U16(Table(subset, "maxp"), 14), "maxZones is kept with the instructions.");
    }

    [TestMethod]
    [Requirement("FR-LYT-358")]
    public void Subset_CompositeComponentsAreRenumbered()
    {
        (FontFace face, _) = LoadTestFont();

        FontSubset subset = FontSubsetter.Subset(face, new SubsetRequest(new HashSet<int> { EmojiCodePoint }));

        // Glyph 10 (now 3) is a composite of glyph 7 (now 1).
        CollectionAssert.AreEqual(GlyfTestData.Composite([new GlyfComponent(1)], false, [0, 0, 10, 10]), Glyph(subset, 3));
        Assert.AreEqual(subset.Face.GetOutline(1).Path.ToString(), subset.Face.GetOutline(3).Path.ToString());
    }

    [TestMethod]
    [Requirement("FR-LYT-358")]
    public void Subset_CmapGetsFormat12ForSupplementaryCodePointsAndFormat14ForVariationSequences()
    {
        (FontFace face, _) = LoadTestFont();

        FontSubset bmp = FontSubsetter.Subset(face, Request("AB"));
        FontSubset full = FontSubsetter.Subset(face, new SubsetRequest(new HashSet<int> { 'A', 'B', EmojiCodePoint, Selector }));

        CollectionAssert.AreEqual(new[] { (3, 1, 4) }, CmapRecords(Table(bmp, "cmap")));
        CollectionAssert.AreEqual(new[] { (0, 5, 14), (3, 1, 4), (3, 10, 12) }, CmapRecords(Table(full, "cmap")));

        // Kept: .notdef, A, B, the emoji with glyphs 10 and 7 of its closure, and A.alt (the non-default variation of A) -> 0..6.
        CollectionAssert.AreEqual(new ushort[] { 0, A, B, Unused, Emoji, AlternateA, EmojiVariant }, full.KeptGlyphs.ToArray());
        Assert.IsTrue(full.Face.TryGetGlyph(EmojiCodePoint, out ushort emoji));
        Assert.AreEqual(4, emoji);
        Assert.IsTrue(full.Face.TryGetGlyph('A', Selector, out ushort alternate));
        Assert.AreEqual(5, alternate);
        Assert.IsTrue(full.Face.TryGetGlyph('B', Selector, out ushort defaultB), "B with the selector is a default sequence.");
        Assert.AreEqual(2, defaultB);
        Assert.AreEqual(0xFFFF, U16(Table(full, "OS/2"), 66), "usLastCharIndex is capped at U+FFFF.");
        CollectionAssert.DoesNotContain(bmp.KeptGlyphs.ToArray(), (ushort)AlternateA, "Without the selector the variation glyph is not needed.");
    }

    [TestMethod]
    [Requirement("FR-LYT-358")]
    public void Subset_SymbolFont_GetsOnlyASymbolCmap()
    {
        List<(string Tag, byte[] Data)> tables = TestTables();
        tables[tables.FindIndex(static t => t.Tag == "cmap")] = ("cmap", TableBytes.Cmap((3, 0, TableBytes.CmapFormat4(
            [new TableBytes.Segment(0xF041, 0xF042, A - 0xF041), new TableBytes.Segment(0xFFFF, 0xFFFF, 1)]))));
        FontFace face = FontFace.Load(SfntTestFonts.Font(SfntTestFonts.TrueType, tables))[0];
        Assert.IsTrue(face.IsSymbolFont);

        FontSubset subset = FontSubsetter.Subset(face, Request("B"));

        CollectionAssert.AreEqual(new ushort[] { 0, B }, subset.KeptGlyphs.ToArray());
        CollectionAssert.AreEqual(new[] { (3, 0, 4) }, CmapRecords(Table(subset, "cmap")));
        Assert.IsTrue(subset.Face.IsSymbolFont);
        Assert.IsTrue(subset.Face.TryGetGlyph('B', out ushort b), "B is U+F042 in the symbol subtable.");
        Assert.AreEqual(1, b);
        Assert.AreEqual(0xF042, U16(Table(subset, "OS/2"), 64), "usFirstCharIndex is the code of the symbol subtable.");
    }

    [TestMethod]
    [Requirement("FR-LYT-358")]
    public void Subset_KeepGlyphNames_WritesPostFormat2()
    {
        (FontFace face, _) = LoadTestFont();

        FontSubset subset = FontSubsetter.Subset(face, Request("fi") with { KeepGlyphNames = true });

        // Kept: .notdef, f, i, f_i -> 0..3; f and i are standard Macintosh names (73, 76), f_i is the first custom name (258).
        byte[] post = Table(subset, "post");
        Assert.AreEqual(0x0002_0000u, BinaryPrimitives.ReadUInt32BigEndian(post));
        Assert.AreEqual(4, U16(post, 32));
        Assert.AreEqual("0 73 76 258", string.Join(" ", Enumerable.Range(0, 4).Select(i => U16(post, 34 + (2 * i)))));
        CollectionAssert.AreEqual(TableBytes.Pascal("f_i"), post[42..]);
        Assert.IsTrue(subset.Face.TryGetGlyphByName("f_i", out ushort ligature));
        Assert.AreEqual(3, ligature);
        Assert.IsTrue(subset.Face.TryGetGlyphByName("i", out ushort i));
        Assert.AreEqual(2, i);
    }

    [TestMethod]
    [Requirement("FR-LYT-358")]
    public void Subset_NameTable_IsKeptOrMinimal()
    {
        (FontFace face, _) = LoadTestFont();

        FontSubset kept = FontSubsetter.Subset(face, Request("A"));
        FontSubset minimal = FontSubsetter.Subset(face, Request("A") with { Names = SubsetNameTable.Minimal });

        CollectionAssert.AreEqual(TestNames(includeLicense: true), Table(kept, "name"));
        CollectionAssert.AreEqual(TestNames(includeLicense: false), Table(minimal, "name"), "Name ID 13 is not in the minimal set.");
        Assert.AreEqual("Sub", minimal.Face.FamilyName);
    }

    [TestMethod]
    [Requirement("FR-LYT-363")]
    public void Subset_FaceOfACollection_IsAStandaloneFont()
    {
        List<(string Tag, byte[] Data)> first = TestTables();
        List<(string Tag, byte[] Data)> second = TestTables();
        byte[][] glyphs = TestGlyphs();
        glyphs[A] = GlyfTestData.Simple(GlyfTestData.On((0, 0), (0, 333), (444, 333), (444, 0)));
        (byte[] glyf, byte[] loca) = GlyfTestData.Tables(glyphs);
        second[second.FindIndex(static t => t.Tag == "glyf")] = ("glyf", glyf);
        second[second.FindIndex(static t => t.Tag == "loca")] = ("loca", loca);
        IReadOnlyList<FontFace> faces = FontFace.Load(SfntTestFonts.Collection(1, [first, second]));
        Assert.HasCount(2, faces);

        FontSubset subset = FontSubsetter.Subset(faces[1], Request("A"));

        byte[] program = subset.FontProgram.ToArray();
        Assert.AreEqual(0x0001_0000u, BinaryPrimitives.ReadUInt32BigEndian(program), "An sfnt, not a collection.");
        IReadOnlyList<FontFace> reloaded = FontFace.Load(program);
        Assert.HasCount(1, reloaded);
        Assert.AreEqual("M 0 0 L 0 333 L 444 333 L 444 0 Z", reloaded[0].GetOutline(1).Path.ToString(), "The glyph of the second face.");
        AssertOutlinesAndAdvancesKept(faces[1], subset);
    }

    [TestMethod]
    [Requirement("FR-LYT-358")]
    public void Subset_OfABitmapOnlyFace_IsNotSupported()
    {
        List<(string Tag, byte[] Data)> bitmapOnly = [.. TestTables().Where(static t => t.Tag is not "glyf" and not "loca"), ("EBLC", SfntTestFonts.Pattern(16, 3)), ("EBDT", SfntTestFonts.Pattern(8, 5))];
        FontFace bitmaps = FontFace.Load(SfntTestFonts.Font(SfntTestFonts.TrueType, bitmapOnly))[0];
        Assert.AreEqual(FontOutlineFormat.BitmapOnly, bitmaps.OutlineFormat);

        Assert.ThrowsExactly<NotSupportedException>(() => FontSubsetter.Subset(bitmaps, Request("A")));
        Assert.ThrowsExactly<ArgumentNullException>(() => FontSubsetter.Subset(null!, Request("A")));
        Assert.ThrowsExactly<ArgumentNullException>(() => FontSubsetter.Subset(bitmaps, null!));
    }

    // ------------------------------------------------------------------ determinism and structure

    [TestMethod]
    [Requirement("FR-LYT-361")]
    public void Subset_IsDeterministic_WithSortedPaddedTablesAndValidChecksums()
    {
        (FontFace face, _) = LoadTestFont();
        SubsetRequest request = Request("ABCfi") with { KeepHinting = true };

        byte[] first = FontSubsetter.Subset(face, request).FontProgram.ToArray();
        byte[] second = FontSubsetter.Subset(LoadTestFont().Face, request).FontProgram.ToArray();

        CollectionAssert.AreEqual(first, second);
        int count = U16(first, 4);
        var tags = new List<string>();
        for (int i = 0; i < count; i++)
        {
            int record = 12 + (16 * i);
            string tag = Encoding.ASCII.GetString(first, record, 4);
            uint checksum = BinaryPrimitives.ReadUInt32BigEndian(first.AsSpan(record + 4));
            int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(first.AsSpan(record + 8));
            int length = (int)BinaryPrimitives.ReadUInt32BigEndian(first.AsSpan(record + 12));
            tags.Add(tag);
            Assert.AreEqual(0, offset % 4, tag + " starts on a 4-byte boundary");
            Assert.AreEqual(SfntTestFonts.Checksum(first.AsSpan(offset, length).ToArray(), zeroHeadAdjustment: tag == "head"), checksum, tag);
        }

        CollectionAssert.AreEqual(tags.Order(StringComparer.Ordinal).ToArray(), tags.ToArray(), "Tables are in tag order.");
        Assert.AreEqual("GDEF GPOS GSUB OS/2 cmap cvt  fpgm glyf head hhea hmtx kern loca maxp name post prep", string.Join(" ", tags));
        Assert.AreEqual(0, first.Length % 4);
        Assert.AreEqual(SfntChecksumMagic, SfntTestFonts.Checksum(first), "checkSumAdjustment makes the file sum to 0xB1B0AFBA.");
    }

    // ------------------------------------------------------------------ layout tables

    [TestMethod]
    [Requirement("FR-LYT-358")]
    [Requirement("TR-LYT-010")]
    public void Subset_LayoutTablesShapeTheUsedTextAsTheWholeFontDoes()
    {
        (FontFace face, _) = LoadTestFont();
        string text = "ABfiC" + char.ConvertFromUtf32(EmojiCodePoint);

        FontSubset renumbered = FontSubsetter.Subset(face, Request(text));
        FontSubset retained = FontSubsetter.Subset(face, Request(text) with { RetainGlyphIds = true });

        ShapedText whole = Shape(face, text, s_latin, TextDirection.LeftToRight, s_turkish);
        CollectionAssert.AreEqual(new ushort[] { A, B, FiLigature, C, EmojiVariant }, whole.GlyphIds.ToArray(), "The test font itself: liga and calt apply.");
        AssertSameShaping(face, renumbered, text, s_latin, TextDirection.LeftToRight, s_turkish);
        AssertSameShaping(face, retained, text, s_latin, TextDirection.LeftToRight, s_turkish);

        // The pair adjustment, read from the subset GPOS: A B keeps -50. Glyph 7 is kept here (a component of glyph 10, which calt
        // makes from the emoji), so A with glyph 7 stays too; without the emoji it goes.
        Assert.IsTrue(renumbered.TryGetSubsetGlyphId(A, out ushort a));
        Assert.IsTrue(renumbered.TryGetSubsetGlyphId(B, out ushort b));
        var pairs = (PairPositioningSubtable)renumbered.Face.Gpos!.GetLookup(0)!.GetSubtable(0)!;
        Assert.IsTrue(pairs.TryGetPair(a, b, out ValueRecord first, out _));
        Assert.AreEqual(-50, first.XAdvance);
        var retainedPairs = (PairPositioningSubtable)retained.Face.Gpos!.GetLookup(0)!.GetSubtable(0)!;
        Assert.IsTrue(retainedPairs.TryGetPair(A, B, out ValueRecord retainedFirst, out _));
        Assert.AreEqual(-50, retainedFirst.XAdvance);
        Assert.IsTrue(retainedPairs.TryGetPair(A, Unused, out ValueRecord withSeven, out _));
        Assert.AreEqual(-20, withSeven.XAdvance);
        FontSubset withoutEmoji = FontSubsetter.Subset(face, Request("AB") with { RetainGlyphIds = true });
        var fewerPairs = (PairPositioningSubtable)withoutEmoji.Face.Gpos!.GetLookup(0)!.GetSubtable(0)!;
        Assert.IsTrue(fewerPairs.TryGetPair(A, B, out _, out _));
        Assert.IsFalse(fewerPairs.TryGetPair(A, Unused, out _, out _));
    }

    [TestMethod]
    [Requirement("FR-LYT-358")]
    public void Subset_GdefAndKern_KeepOnlyTheKeptGlyphs()
    {
        (FontFace face, _) = LoadTestFont();

        FontSubset subset = FontSubsetter.Subset(face, Request("ABfi"));

        // Kept: 0, A, B, f, i, f_i -> 0..5. GDEF classes: 1 for A, B, f, i; 2 for the ligature.
        Assert.IsNotNull(subset.Face.Gdef?.GlyphClasses);
        Assert.AreEqual("0 1 1 1 1 2", string.Join(" ", Enumerable.Range(0, 6).Select(g => subset.Face.Gdef!.GlyphClasses!.GetClass((ushort)g))));

        // kern: (A, B) -40 and (B, A) 30 stay; (A, glyph 7) goes with glyph 7.
        byte[] expected = new FontTableWriter().U16(0).U16(1)
            .U16(0).U16(14 + 12).U16(0x0001).U16(2).U16(12).U16(1).U16(0)
            .U16(1).U16(2).S16(-40).U16(2).U16(1).S16(30)
            .ToArray();
        CollectionAssert.AreEqual(expected, Table(subset, "kern"));
    }

    [TestMethod]
    [Requirement("FR-LYT-358")]
    public void Subset_KeepLayoutTablesFalse_DropsThem()
    {
        (FontFace face, _) = LoadTestFont();

        FontSubset subset = FontSubsetter.Subset(face, Request("fi") with { KeepLayoutTables = false });

        foreach (string tag in new[] { "GSUB", "GPOS", "GDEF", "kern" })
        {
            Assert.IsTrue(subset.Face.GetTable(OpenTypeTag.Create(tag)).IsEmpty, tag);
        }

        CollectionAssert.AreEqual(new ushort[] { 0, F, I, FiLigature }, subset.KeptGlyphs.ToArray(), "The closure still keeps the ligature.");
    }

    [TestMethod]
    [Requirement("FR-LYT-358")]
    public void Subset_LookupsBeyond64KiB_AreWrittenAsExtensionLookups()
    {
        // 20 001 glyphs; three single substitution lookups of format 2 (40 000 bytes of substitutes each): the subtable of the third
        // starts about 80 000 bytes after the lookup tables, beyond a 16-bit offset.
        const int Count = 20_001;
        byte[][] glyphs = new byte[Count][];
        glyphs[0] = GlyfTestData.Simple(GlyfTestData.Square());
        for (int g = 1; g < Count; g++)
        {
            glyphs[g] = [];
        }

        (byte[] glyf, byte[] loca) = GlyfTestData.Tables(glyphs);
        FontTableWriter hmtx = new FontTableWriter().U16(500).S16(0).Zeros(2 * (Count - 1));
        byte[] gsub = ExtensionGsub(3, w =>
        {
            int subtable = w.Position;
            w.U16(2);
            int coverage = w.Offset16();
            w.U16(Count - 1);
            for (int g = 1; g < Count; g++)
            {
                w.U16(Count - g);
            }

            w.Here16(coverage, subtable);
            w.Coverage2((1, Count - 1, 0));
        });
        List<(string Tag, byte[] Data)> tables =
        [
            ("head", TableBytes.Head(indexToLocFormat: 1)),
            ("hhea", TableBytes.Hhea(numberOfMetrics: 1)),
            ("maxp", TableBytes.Maxp10(Count)),
            ("hmtx", hmtx.ToArray()),
            ("cmap", TableBytes.Cmap((3, 1, TableBytes.CmapFormat4([new TableBytes.Segment(0xFFFF, 0xFFFF, 1)])))),
            ("loca", loca),
            ("glyf", glyf),
            ("GSUB", gsub),
            ("name", TestNames(includeLicense: false)),
        ];
        var sink = new CollectingDiagnosticsSink();
        FontFace face = FontFace.Load(SfntTestFonts.Font(SfntTestFonts.TrueType, tables), new FontLoadOptions { Diagnostics = sink })[0];
        HashSet<ushort> all = [.. Enumerable.Range(1, Count - 1).Select(static g => (ushort)g)];

        FontSubset subset = FontSubsetter.Subset(face, new SubsetRequest(new HashSet<int>(), all));

        AssertNoFaults(sink);
        byte[] table = Table(subset, "GSUB");
        int lookupList = U16(table, 8);
        Assert.AreEqual(3, U16(table, lookupList));
        for (int lookup = 0; lookup < 3; lookup++)
        {
            int at = lookupList + U16(table, lookupList + 2 + (2 * lookup));
            Assert.AreEqual(7, U16(table, at), "lookup " + lookup + " is an extension lookup");
            LayoutLookup read = subset.Face.Gsub!.GetLookup(lookup)!;
            Assert.AreEqual(1, read.LookupType);
            var single = (SingleSubstitutionSubtable)read.GetSubtable(0)!;
            Assert.IsTrue(single.TrySubstitute(5, out ushort substitute));
            Assert.AreEqual(Count - 5, substitute);
        }
    }

    /// <summary>
    /// A GSUB whose lookups are all extension lookups of single substitutions, with the subtables behind every lookup table, as a
    /// font with large lookups is written; one feature per lookup in the default language of DFLT.
    /// </summary>
    private static byte[] ExtensionGsub(int lookups, Action<TableWriter> subtable)
    {
        var w = new TableWriter();
        w.U16(1, 0);
        int scriptListField = w.Offset16();
        int featureListField = w.Offset16();
        int lookupListField = w.Offset16();
        w.Here16(scriptListField, 0);
        int scriptList = w.Position;
        w.U16(1).Tag("DFLT");
        int scriptField = w.Offset16();
        w.Here16(scriptField, scriptList);
        int script = w.Position;
        int defaultField = w.Offset16();
        w.U16(0);
        w.Here16(defaultField, script);
        w.U16(0, 0xFFFF, lookups);
        w.U16([.. Enumerable.Range(0, lookups)]);
        w.Here16(featureListField, 0);
        int featureList = w.Position;
        w.U16(lookups);
        var featureFields = new List<int>();
        for (int i = 0; i < lookups; i++)
        {
            w.Tag("ss0" + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
            featureFields.Add(w.Offset16());
        }

        for (int i = 0; i < lookups; i++)
        {
            w.Here16(featureFields[i], featureList);
            w.U16(0, 1, i);
        }

        w.Here16(lookupListField, 0);
        int lookupList = w.Position;
        w.U16(lookups);
        var lookupFields = new List<int>();
        for (int i = 0; i < lookups; i++)
        {
            lookupFields.Add(w.Offset16());
        }

        var targets = new List<(int Field, int Extension)>();
        for (int i = 0; i < lookups; i++)
        {
            w.Here16(lookupFields[i], lookupList);
            int lookup = w.Position;
            w.U16(7, 0, 1);
            int subtableField = w.Offset16();
            w.Here16(subtableField, lookup);
            int extension = w.Position;
            w.U16(1, 1);
            targets.Add((w.Offset32(), extension));
        }

        foreach ((int field, int extension) in targets)
        {
            w.Here32(field, extension);
            subtable(w);
        }

        return w.ToArray();
    }

    // ------------------------------------------------------------------ bundled fonts

    [TestMethod]
    [Requirement("FR-LYT-358")]
    [Requirement("FR-LYT-361")]
    [Requirement("TR-LYT-010")]
    public void Subset_NotoSans_ReparsesKeepsOutlinesAndShapesIdentically()
    {
        CheckBundledFont("Noto Sans", "The quick brown fox jumps over the lazy dog: office, ﬁne, 1/2, café, Ǆ.", "Latn", TextDirection.LeftToRight);
    }

    [TestMethod]
    [Requirement("FR-LYT-358")]
    [Requirement("TR-LYT-010")]
    public void Subset_NotoSansArabic_ReparsesKeepsOutlinesAndShapesIdentically()
    {
        CheckBundledFont("Noto Sans Arabic", "بِسْمِ اللَّهِ الرَّحْمَٰنِ الرَّحِيمِ لا إله", "Arab", TextDirection.RightToLeft);
    }

    [TestMethod]
    [Requirement("FR-LYT-358")]
    [Requirement("TR-LYT-010")]
    public void Subset_NotoSansDevanagari_ReparsesKeepsOutlinesAndShapesIdentically()
    {
        CheckBundledFont("Noto Sans Devanagari", "नमस्ते दुनिया क्षत्रिय श्री हिन्दी", "Deva", TextDirection.LeftToRight);
    }

    [TestMethod]
    [Requirement("FR-LYT-358")]
    [Requirement("FR-LYT-359")]
    [Requirement("FR-LYT-361")]
    public void Subset_NotoSans_WithEveryOption_ReparsesAndKeepsOutlines()
    {
        byte[] font = TestFontFiles.Get("Noto Sans").ReadAllBytes();
        FontFace face = FontFace.Load(font)[0];
        var codePoints = new HashSet<int>(Enumerable.Range(0x20, 0x250 - 0x20));
        var request = new SubsetRequest(codePoints, null, LayoutClosure: true, RetainGlyphIds: true, KeepHinting: true, KeepLayoutTables: true, Names: SubsetNameTable.Minimal)
        {
            KeepGlyphNames = true,
        };

        FontSubset subset = FontSubsetter.Subset(face, request);

        var sink = new CollectingDiagnosticsSink();
        IReadOnlyList<FontFace> reloaded = FontFace.Load(subset.FontProgram, new FontLoadOptions { Diagnostics = sink });
        Assert.HasCount(1, reloaded);
        Assert.IsEmpty(sink.Diagnostics, string.Join("; ", sink.Diagnostics.Select(static d => d.Code.Value + " " + d.Message)));
        Assert.AreEqual(subset.KeptGlyphs[^1] + 1, subset.GlyphCount);
        AssertOutlinesAndAdvancesKept(face, subset);
        int named = 0;
        foreach (ushort glyph in subset.KeptGlyphs)
        {
            if (face.Post is { } post && post.TryGetGlyphName(glyph, out string? name))
            {
                Assert.IsTrue(subset.Face.TryGetGlyphByName(name, out ushort byName), name);
                Assert.AreEqual(glyph, byName, name);
                named++;
            }
        }

        AssertSameShaping(face, subset, "Ŧhe ǅ office final ĳ ŀ", s_latin, TextDirection.LeftToRight, LanguageSystemTag.Default);
        Assert.AreEqual(subset.KeptGlyphs.Count, named, "Every kept glyph of Noto Sans has a name, and the subset keeps it.");
    }

    private static void CheckBundledFont(string family, string text, string script, TextDirection direction)
    {
        byte[] font = TestFontFiles.Get(family).ReadAllBytes();
        var sink = new CollectingDiagnosticsSink();
        FontFace face = FontFace.Load(font, new FontLoadOptions { Diagnostics = sink })[0];
        int faultsBefore = sink.Diagnostics.Count;
        var codePoints = new HashSet<int>();
        for (int i = 0; i < text.Length; i += char.IsSurrogatePair(text, i) ? 2 : 1)
        {
            codePoints.Add(char.ConvertToUtf32(text, i));
        }

        FontSubset subset = FontSubsetter.Subset(face, new SubsetRequest(codePoints));
        FontSubset again = FontSubsetter.Subset(face, new SubsetRequest(codePoints));

        CollectionAssert.AreEqual(subset.FontProgram.ToArray(), again.FontProgram.ToArray(), "Deterministic.");
        Assert.AreEqual(faultsBefore, sink.Diagnostics.Count, "Subsetting reports nothing: " + string.Join("; ", sink.Diagnostics.Skip(faultsBefore).Select(static d => d.Code.Value + " " + d.Message)));
        var reloadSink = new CollectingDiagnosticsSink();
        IReadOnlyList<FontFace> reloaded = FontFace.Load(subset.FontProgram, new FontLoadOptions { Diagnostics = reloadSink });
        Assert.HasCount(1, reloaded);
        Assert.IsEmpty(reloadSink.Diagnostics, string.Join("; ", reloadSink.Diagnostics.Select(static d => d.Code.Value + " " + d.Message)));
        Assert.IsLessThan(face.GlyphCount, subset.GlyphCount);
        Assert.AreEqual(SfntChecksumMagic, SfntTestFonts.Checksum(subset.FontProgram.ToArray()));
        AssertOutlinesAndAdvancesKept(face, subset);
        AssertSameShaping(face, subset, text, ScriptTag.Parse(script), direction, LanguageSystemTag.Default);
        Assert.IsGreaterThan(0, AssertSamePositioning(face, subset, Shape(face, text, ScriptTag.Parse(script), direction, LanguageSystemTag.Default).GlyphIds.ToArray()));
    }

    /// <summary>
    /// Compares, for every GPOS lookup and every ordered pair of the shaped glyphs, the first pair adjustment, mark-to-base attachment
    /// or cursive attachment the whole font and the subset give; returns how many applied.
    /// </summary>
    private static int AssertSamePositioning(FontFace face, FontSubset subset, ushort[] shaped)
    {
        if (face.Gpos is not { } original)
        {
            return 0;
        }

        OpenTypeLayoutTable copy = subset.Face.Gpos!;
        Assert.AreEqual(original.LookupCount, copy.LookupCount, "Every lookup is kept, so lookup indexes do not change.");
        ushort[] glyphs = [.. shaped.Distinct().Order()];
        int applied = 0;
        for (int lookup = 0; lookup < original.LookupCount; lookup++)
        {
            if (original.GetLookup(lookup) is not { } whole)
            {
                continue;
            }

            LayoutLookup part = copy.GetLookup(lookup)!;
            Assert.AreEqual(whole.LookupType, part.LookupType);
            foreach (ushort first in glyphs)
            {
                foreach (ushort second in glyphs)
                {
                    Assert.IsTrue(subset.TryGetSubsetGlyphId(first, out ushort mappedFirst));
                    Assert.IsTrue(subset.TryGetSubsetGlyphId(second, out ushort mappedSecond));
                    string? expected = Positioning(whole, first, second);
                    Assert.AreEqual(expected, Positioning(part, mappedFirst, mappedSecond), "lookup " + lookup + ", glyphs " + first + " " + second);
                    applied += expected is null ? 0 : 1;
                }
            }
        }

        return applied;
    }

    private static string? Positioning(LayoutLookup lookup, ushort first, ushort second)
    {
        for (int i = 0; i < lookup.SubtableCount; i++)
        {
            switch (lookup.GetSubtable(i))
            {
                case PairPositioningSubtable pair when pair.TryGetPair(first, second, out ValueRecord firstValue, out ValueRecord secondValue):
                    return "pair " + Values(firstValue) + " " + Values(secondValue);
                case MarkAttachmentSubtable mark when mark.BaseCoverage.IndexOf(first) is >= 0 and int baseIndex && mark.Coverage.IndexOf(second) is >= 0 and int markIndex
                    && mark.Marks.TryGetMark(markIndex, out int markClass, out AnchorTable markAnchor):
                    AnchorTable baseAnchor = mark.Bases.GetAnchor(baseIndex, markClass);
                    return $"mark {markClass} {Anchor(markAnchor)} on {Anchor(baseAnchor)}";
                case CursivePositioningSubtable cursive when first == second && cursive.TryGetAnchors(first, out AnchorTable entry, out AnchorTable exit):
                    return $"cursive {Anchor(entry)} {Anchor(exit)}";
            }
        }

        return null;
    }

    private static string Values(ValueRecord value)
    {
        return $"{value.XPlacement},{value.YPlacement},{value.XAdvance},{value.YAdvance}";
    }

    private static string Anchor(AnchorTable anchor)
    {
        return anchor.IsPresent ? $"{anchor.X},{anchor.Y}" : "none";
    }

    // ------------------------------------------------------------------ helpers

    private static SubsetRequest Request(string text)
    {
        var codePoints = new HashSet<int>();
        for (int i = 0; i < text.Length; i += char.IsSurrogatePair(text, i) ? 2 : 1)
        {
            codePoints.Add(char.ConvertToUtf32(text, i));
        }

        return new SubsetRequest(codePoints);
    }

    private static void AssertMapping(FontSubset subset, params (int Original, int Subset)[] pairs)
    {
        foreach ((int original, int mapped) in pairs)
        {
            Assert.IsTrue(subset.TryGetSubsetGlyphId((ushort)original, out ushort actual), "glyph " + original);
            Assert.AreEqual(mapped, actual, "glyph " + original);
            Assert.IsTrue(subset.TryGetOriginalGlyphId((ushort)mapped, out ushort back));
            Assert.AreEqual(original, back);
        }
    }

    private static void AssertOutlinesAndAdvancesKept(FontFace face, FontSubset subset)
    {
        foreach (ushort original in subset.KeptGlyphs)
        {
            Assert.IsTrue(subset.TryGetSubsetGlyphId(original, out ushort mapped));
            Assert.AreEqual(face.GetOutline(original).Path.ToString(), subset.Face.GetOutline(mapped).Path.ToString(), "outline of glyph " + original);
            Assert.AreEqual(face.GetGlyphMetrics(original).Advance, subset.Face.GetGlyphMetrics(mapped).Advance, "advance of glyph " + original);
            Assert.AreEqual(face.GetGlyphMetrics(original).SideBearing, subset.Face.GetGlyphMetrics(mapped).SideBearing, "side bearing of glyph " + original);
        }
    }

    private static void AssertSameShaping(FontFace face, FontSubset subset, string text, ScriptTag script, TextDirection direction, LanguageSystemTag language)
    {
        ShapedText expected = Shape(face, text, script, direction, language);
        ShapedText actual = Shape(subset.Face, text, script, direction, language);
        Assert.AreEqual(expected.GlyphIds.Length, actual.GlyphIds.Length, "glyph count");
        for (int i = 0; i < expected.GlyphIds.Length; i++)
        {
            Assert.IsTrue(subset.TryGetSubsetGlyphId(expected.GlyphIds[i], out ushort mapped), "glyph " + expected.GlyphIds[i] + " at " + i + " was kept");
            Assert.AreEqual(mapped, actual.GlyphIds[i], "glyph at " + i);
            Assert.AreEqual(expected.Clusters[i], actual.Clusters[i], "cluster at " + i);
            Assert.AreEqual(expected.Positions[i], actual.Positions[i], "position at " + i);
        }
    }

    private static ShapedText Shape(FontFace face, string text, ScriptTag script, TextDirection direction, LanguageSystemTag language)
    {
        return TextShaper.Shared.Shape(text, 0, text.Length, new ShapingRequest(face, 12, direction, script, language, false));
    }

    private static void AssertNoFaults(CollectingDiagnosticsSink sink)
    {
        Assert.IsEmpty(sink.Diagnostics, string.Join("; ", sink.Diagnostics.Select(static d => d.Code.Value + " " + d.Message + " " + string.Join(",", d.Arguments.Select(static a => a.Key + "=" + a.Value)))));
    }

    private static byte[] Table(FontSubset subset, string tag)
    {
        return subset.Face.GetTable(OpenTypeTag.Create(tag)).ToArray();
    }

    private static byte[] Glyph(FontSubset subset, int glyph)
    {
        byte[] loca = Table(subset, "loca");
        byte[] glyf = Table(subset, "glyf");
        bool longFormat = S16(Table(subset, "head"), 50) == 1;
        int start = longFormat ? (int)BinaryPrimitives.ReadUInt32BigEndian(loca.AsSpan(glyph * 4)) : U16(loca, glyph * 2) * 2;
        int end = longFormat ? (int)BinaryPrimitives.ReadUInt32BigEndian(loca.AsSpan((glyph + 1) * 4)) : U16(loca, (glyph + 1) * 2) * 2;
        byte[] data = glyf[start..end];

        // The glyph is padded to 4 bytes; the expectation is the unpadded glyph.
        return data;
    }

    private static (int Platform, int Encoding, int Format)[] CmapRecords(byte[] cmap)
    {
        int count = U16(cmap, 2);
        return [.. Enumerable.Range(0, count).Select(i =>
        {
            int record = 4 + (8 * i);
            int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(cmap.AsSpan(record + 4));
            return (U16(cmap, record), U16(cmap, record + 2), U16(cmap, offset));
        })];
    }

    private static int U16(byte[] data, int position)
    {
        return BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(position));
    }

    private static int S16(byte[] data, int position)
    {
        return BinaryPrimitives.ReadInt16BigEndian(data.AsSpan(position));
    }

    // ------------------------------------------------------------------ the synthetic font

    private static (FontFace Face, CollectingDiagnosticsSink Sink) LoadTestFont()
    {
        var sink = new CollectingDiagnosticsSink();
        FontFace face = FontFace.Load(SfntTestFonts.Font(SfntTestFonts.TrueType, TestTables()), new FontLoadOptions { Diagnostics = sink })[0];
        AssertNoFaults(sink);
        Assert.AreEqual(GlyphCount, face.GlyphCount);
        return (face, sink);
    }

    /// <summary>Glyph A with an instruction program of a length; padded to 4 bytes, as glyf stores it.</summary>
    private static byte[] GlyphA(int instructionLength)
    {
        return Padded(GlyfTestData.Simple([GlyfTestData.On((0, 0), (0, 700), (500, 700), (500, 0))], instructionLength: instructionLength));
    }

    /// <summary>Glyph C: A, then B moved to x = 600; padded to 4 bytes.</summary>
    private static byte[] GlyphC(bool withInstructions)
    {
        return Padded(GlyfTestData.Composite([new GlyfComponent(A), new GlyfComponent(B, 600, 0)], withInstructions, [0, 0, 1090, 700]));
    }

    private static byte[] Padded(byte[] glyph)
    {
        return [.. glyph, .. new byte[(4 - (glyph.Length % 4)) % 4]];
    }

    private static byte[][] TestGlyphs()
    {
        return
        [
            GlyfTestData.Simple(GlyfTestData.Square()),
            GlyfTestData.Simple([GlyfTestData.On((0, 0), (0, 700), (500, 700), (500, 0))], instructionLength: 3),
            GlyfTestData.Simple(GlyfTestData.On((10, 0), (250, 600), (490, 0))),
            GlyfTestData.Simple(GlyfTestData.On((0, 0), (0, 500), (100, 500), (100, 0))),
            GlyfTestData.Simple(GlyfTestData.On((0, 0), (0, 300), (50, 300), (50, 0))),
            GlyfTestData.Simple(GlyfTestData.On((0, 0), (0, 500), (300, 500), (300, 0))),
            GlyfTestData.Composite([new GlyfComponent(A), new GlyfComponent(B, 600, 0)], true, [0, 0, 1090, 700]),
            GlyfTestData.Simple(GlyfTestData.On((0, 0), (0, 10), (10, 10), (10, 0))),
            GlyfTestData.Simple(GlyfTestData.On((0, 0), (0, 900), (900, 900), (900, 0))),
            GlyfTestData.Simple(GlyfTestData.On((0, 0), (0, 650), (450, 650), (450, 0))),
            GlyfTestData.Composite([new GlyfComponent(Unused)], false, [0, 0, 10, 10]),
        ];
    }

    private static List<(string Tag, byte[] Data)> TestTables()
    {
        (byte[] glyf, byte[] loca) = GlyfTestData.Tables(TestGlyphs());
        var hmtx = new FontTableWriter();
        foreach (int advance in s_advances)
        {
            hmtx.U16(advance).S16(0);
        }

        byte[] cmap = TableBytes.Cmap(
            (0, 5, TableBytes.CmapFormat14([((uint)Selector, [('B', 0)], [('A', AlternateA)])])),
            (3, 1, TableBytes.CmapFormat4(
            [
                new TableBytes.Segment('A', 'B', A - 'A'),
                new TableBytes.Segment('C', 'C', C - 'C'),
                new TableBytes.Segment('f', 'f', F - 'f'),
                new TableBytes.Segment('i', 'i', I - 'i'),
                new TableBytes.Segment(0xFFFF, 0xFFFF, 1),
            ])),
            (3, 10, TableBytes.CmapFormat12(12, [('A', 'B', A), ('C', 'C', C), ('f', 'f', F), ('i', 'i', I), (EmojiCodePoint, EmojiCodePoint, Emoji)])));

        FontTableWriter post = TableBytes.PostHeader(0x00020000).U16(GlyphCount);
        foreach (int index in new[] { 0, 36, 37, 73, 76, 258, 38, 259, 260, 261, 262 })
        {
            post.U16(index);
        }

        foreach (string name in new[] { "f_i", "unused", "u1F600", "A.alt", "comp" })
        {
            post.Bytes(TableBytes.Pascal(name));
        }

        return
        [
            ("head", TableBytes.Head(indexToLocFormat: 1)),
            ("hhea", TableBytes.Hhea(numberOfMetrics: GlyphCount)),
            ("maxp", TableBytes.Maxp10(GlyphCount)),
            ("OS/2", TableBytes.Os2(4)),
            ("hmtx", hmtx.ToArray()),
            ("cmap", cmap),
            ("loca", loca),
            ("glyf", glyf),
            ("post", post.ToArray()),
            ("name", TestNames(includeLicense: true)),
            ("fpgm", s_fpgm),
            ("prep", s_prep),
            ("cvt ", s_cvt),
            ("GSUB", TestGsub()),
            ("GPOS", TestGpos()),
            ("GDEF", TestGdef()),
            ("kern", TestKern((A, B, -40), (A, Unused, -10), (B, A, 30))),
        ];
    }

    /// <summary>A name table of Windows English records, strings in record order.</summary>
    private static byte[] TestNames(bool includeLicense)
    {
        var records = new List<(int NameId, string Value)> { (1, "Sub"), (2, "Regular"), (4, "Sub Regular"), (6, "Sub-Regular") };
        if (includeLicense)
        {
            records.Add((13, "Licensed for tests"));
        }

        FontTableWriter writer = new FontTableWriter().U16(0).U16(records.Count).U16(6 + (12 * records.Count));
        int offset = 0;
        foreach ((int nameId, string value) in records)
        {
            writer.U16(3).U16(1).U16(0x0409).U16(nameId).U16(value.Length * 2).U16(offset);
            offset += value.Length * 2;
        }

        foreach ((int _, string value) in records)
        {
            writer.Utf16(value);
        }

        return writer.ToArray();
    }

    /// <summary>GSUB: liga (lookup 0: f i -> fi) and calt (lookup 1: a chained context on the emoji that calls lookup 2: emoji -> glyph 10).</summary>
    private static byte[] TestGsub()
    {
        return LayoutTestData.LayoutTable(
            [("calt", [1]), ("liga", [0])],
            [
                LayoutTestData.Lookup(4, 0, w =>
                {
                    int subtable = w.Position;
                    w.U16(1);
                    int coverage = w.Offset16();
                    w.U16(1);
                    int setField = w.Offset16();
                    w.Here16(coverage, subtable);
                    w.Coverage1(F);
                    w.Here16(setField, subtable);
                    int set = w.Position;
                    w.U16(1);
                    int ligatureField = w.Offset16();
                    w.Here16(ligatureField, set);
                    w.U16(FiLigature, 2, I);
                }),
                LayoutTestData.Lookup(6, 0, w =>
                {
                    int subtable = w.Position;
                    w.U16(3, 0, 1);
                    int coverage = w.Offset16();
                    w.U16(0, 1, 0, 2);
                    w.Here16(coverage, subtable);
                    w.Coverage1(Emoji);
                }),
                LayoutTestData.Lookup(1, 0, w =>
                {
                    int subtable = w.Position;
                    w.U16(2);
                    int coverage = w.Offset16();
                    w.U16(1, EmojiVariant);
                    w.Here16(coverage, subtable);
                    w.Coverage1(Emoji);
                }),
            ]);
    }

    /// <summary>GPOS: kern (lookup 0: pair adjustment format 1, A B -50 and A glyph-7 -20 on the advance of the first glyph).</summary>
    private static byte[] TestGpos()
    {
        return LayoutTestData.LayoutTable(
            [("kern", [0])],
            [
                LayoutTestData.Lookup(2, 0, w =>
                {
                    int subtable = w.Position;
                    w.U16(1);
                    int coverage = w.Offset16();
                    w.U16(0x0004, 0, 1);
                    int setField = w.Offset16();
                    w.Here16(coverage, subtable);
                    w.Coverage1(A);
                    w.Here16(setField, subtable);
                    w.U16(2, B, -50, Unused, -20);
                }),
            ]);
    }

    /// <summary>GDEF 1.0 with glyph classes: 1 (base) for A to i, C and glyphs 7 to 9; 2 (ligature) for fi.</summary>
    private static byte[] TestGdef()
    {
        var w = new TableWriter();
        w.U16(1, 0);
        int classes = w.Offset16();
        w.U16(0, 0, 0);
        w.Here16(classes, 0);
        w.ClassDef2((A, I, 1), (FiLigature, FiLigature, 2), (C, AlternateA, 1));
        return w.ToArray();
    }

    /// <summary>A Microsoft kern table with one horizontal format 0 subtable.</summary>
    private static byte[] TestKern(params (int Left, int Right, int Value)[] pairs)
    {
        int count = pairs.Length;
        int searchRange = (1 << BitOperations.Log2((uint)count)) * 6;
        FontTableWriter writer = new FontTableWriter().U16(0).U16(1)
            .U16(0).U16(14 + (6 * count)).U16(0x0001).U16(count).U16(searchRange).U16(BitOperations.Log2((uint)count)).U16((6 * count) - searchRange);
        foreach ((int left, int right, int value) in pairs)
        {
            writer.U16(left).U16(right).S16(value);
        }

        return writer.ToArray();
    }
}
