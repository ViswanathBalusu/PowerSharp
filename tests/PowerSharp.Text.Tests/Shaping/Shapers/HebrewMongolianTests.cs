// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Shaping;
using PowerSharp.Text.Tests.Fonts.OpenType;
using PowerSharp.Text.Tests.Unicode.LineBreaking;

namespace PowerSharp.Text.Tests.Shaping.Shapers;

/// <summary>
/// The Mongolian free variation selectors (FR-LYT-171) and the Hebrew composition of presentation forms (FR-LYT-172) of T12.08.02.
/// </summary>
/// <remarks>
/// <para>
/// The faces are the bundled Noto Sans Hebrew with a <c>cmap</c>, <c>GSUB</c> and <c>GPOS</c> written by the test: characters map to
/// glyph IDs of the test's choosing (<see cref="s_mongolianMap"/>, <see cref="s_hebrewMap"/>), and every lookup names its result glyph,
/// so a lookup that applied to the wrong glyph or in the wrong form shows as another glyph ID.
/// </para>
/// <para>
/// The Mongolian GSUB, glyph IDs in brackets: <c>isol</c> turns letter A [1] into 21 and E [2] into 22, and the sequence A FVS2 [17] into
/// 72; <c>fina</c> turns A into 31 and the sequence A FVS3 [18] into 73; <c>medi</c> turns A into 51 and FVS1 [16] into 80; <c>init</c>
/// turns A into 61 and the sequence A FVS1 into 71. The <c>cmap</c> format 14 subtable lists (E, FVS1) as glyph 40, (E, FVS4) as
/// glyph 41, and (A, FVS3) as a default sequence.
/// </para>
/// <para>
/// The Hebrew expectations are the decomposition mappings of UnicodeData.txt applied by hand: FB49 is shin with dagesh and FB2C is FB49
/// with the shin dot.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class HebrewMongolianTests
{
    private const string BaseFont = "Noto Sans Hebrew";

    private const int MongolianA = 0x1820;
    private const int MongolianE = 0x1821;
    private const int Fvs1 = 0x180B;
    private const int Fvs2 = 0x180C;
    private const int Fvs3 = 0x180D;
    private const int Fvs4 = 0x180F;

    private const int Alef = 0x05D0;
    private const int Bet = 0x05D1;
    private const int Vav = 0x05D5;
    private const int Yod = 0x05D9;
    private const int Shin = 0x05E9;
    private const int Hiriq = 0x05B4;
    private const int Patah = 0x05B7;
    private const int Qamats = 0x05B8;
    private const int Holam = 0x05B9;
    private const int Dagesh = 0x05BC;
    private const int Rafe = 0x05BF;
    private const int Meteg = 0x05BD;
    private const int ShinDot = 0x05C1;
    private const int YiddishYodYodPatahBase = 0x05F2;

    private static readonly (uint Start, int Additional)[] s_noDefaults = [];
    private static readonly int[] s_selectors = [0x180B, 0x180C, 0x180D, 0x180F];
    private static readonly int[] s_others = [0x180A, 0x180E, 0x1810, 0x1820, 0xFE00, 0x200D];

    private static readonly Dictionary<int, int> s_mongolianMap = new()
    {
        [MongolianA] = 1,
        [MongolianE] = 2,
        [Fvs1] = 16,
        [Fvs2] = 17,
        [Fvs3] = 18,
        [Fvs4] = 19,
    };

    private static readonly Dictionary<int, int> s_hebrewMap = new()
    {
        [Shin] = 1,
        [Dagesh] = 2,
        [ShinDot] = 3,
        [Qamats] = 4,
        [0xFB49] = 5,
        [0xFB2C] = 6,
        [Yod] = 7,
        [Hiriq] = 8,
        [0xFB1D] = 9,
        [YiddishYodYodPatahBase] = 10,
        [Patah] = 11,
        [0xFB1F] = 12,
        [Vav] = 13,
        [Holam] = 14,
        [0xFB4B] = 15,
        [Alef] = 16,
        [Bet] = 17,
        [Rafe] = 18,
        [0xFB4C] = 19,
        [0xFB31] = 20,
    };

    private static readonly Lazy<FontFace> s_mongolian = new(static () => Face(s_mongolianMap, MongolianGsub(), gpos: null, cmap14: true));
    private static readonly Lazy<FontFace> s_noMarks = new(static () => Face(s_hebrewMap, gsub: null, gpos: null, cmap14: false));
    private static readonly Lazy<FontFace> s_withMarks = new(static () => Face(s_hebrewMap, gsub: null, gpos: MarkGpos("mark"), cmap14: false));
    private static readonly Lazy<FontFace> s_kernOnly = new(static () => Face(s_hebrewMap, gsub: null, gpos: MarkGpos("kern"), cmap14: false));

    #region Mongolian

    [TestMethod]
    [Requirement("FR-LYT-171")]
    public void Mongolian_Cmap14_SelectsTheVariantOfTheSequence()
    {
        // (E, FVS1) is glyph 40: the positional lookups list the plain E only, so the variant stays; the selector is hidden.
        AssertShape(s_mongolian, "\u1821\u180B", "Mong", [40], [0]);
        AssertShape(s_mongolian, "\u1821\u180F", "Mong", [41], [0]);

        // After another letter the variant is still the font's explicit choice: A (initial), then E and FVS1 (final).
        AssertShape(s_mongolian, "\u1820\u1821\u180B", "Mong", [61, 40], [0, 1]);
    }

    [TestMethod]
    [Requirement("FR-LYT-171")]
    public void Mongolian_Cmap14_DefaultSequenceKeepsThePositionalForms()
    {
        // (A, FVS3) is a default sequence: the glyph of A, which isol then replaces.
        AssertShape(s_mongolian, "\u1820\u180D", "Mong", [21], [0]);
    }

    [TestMethod]
    [Requirement("FR-LYT-171")]
    public void Mongolian_Gsub_SelectsVariantsThroughTheSelectorGlyph()
    {
        // A FVS2 isolated: 72; A FVS1 A: the sequence in the initial form, then the final A.
        AssertShape(s_mongolian, "\u1820\u180C", "Mong", [72], [0]);
        AssertShape(s_mongolian, "\u1820\u180B\u1820", "Mong", [71, 31], [0, 2]);

        // A A FVS3: initial A, then the sequence in the final form.
        AssertShape(s_mongolian, "\u1820\u1820\u180D", "Mong", [61, 73], [0, 1]);
    }

    [TestMethod]
    [Requirement("FR-LYT-171")]
    public void Mongolian_SelectorsAreTransparentToJoining_AndHiddenWhenNothingUsesThem()
    {
        AssertShape(s_mongolian, "\u1820\u1820", "Mong", [61, 31], [0, 1]);
        AssertShape(s_mongolian, "\u1820\u180C\u1820", "Mong", [61, 31], [0, 2]);
        AssertShape(s_mongolian, "\u1820\u180F", "Mong", [21], [0]);
    }

    [TestMethod]
    [Requirement("FR-LYT-171")]
    public void Mongolian_SelectorTakesTheFormOfItsLetter()
    {
        // The medial lookup keyed on the selector's own glyph applies only to a selector after a medial letter.
        AssertShape(s_mongolian, "\u1820\u1820\u180B\u1820", "Mong", [61, 51, 80, 31], [0, 1, 1, 3]);
        AssertShape(s_mongolian, "\u1820\u180B\u1820", "Mong", [71, 31], [0, 2]);
        AssertShape(s_mongolian, "\u1820\u180B", "Mong", [21], [0]);
    }

    [TestMethod]
    [Requirement("FR-LYT-171")]
    public void MongolianSupport_RecognisesTheFourFreeVariationSelectors()
    {
        foreach (int codePoint in s_selectors)
        {
            Assert.IsTrue(MongolianSupport.IsFreeVariationSelector(codePoint), codePoint.ToString("X4", CultureInfo.InvariantCulture));
        }

        foreach (int codePoint in s_others)
        {
            Assert.IsFalse(MongolianSupport.IsFreeVariationSelector(codePoint), codePoint.ToString("X4", CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-171")]
    public void MongolianSupport_InheritFormMasks_SkipsSelectorsOutsideTheClusterOfALetter()
    {
        var buffer = new ShapingBuffer(0, 4, TextDirection.LeftToRight, false);
        Assert.IsTrue(buffer.TryAdd(Fvs1, 0));
        Assert.IsTrue(buffer.TryAdd(MongolianA, 1));
        Assert.IsTrue(buffer.TryAdd(Fvs1, 1));
        Assert.IsTrue(buffer.TryAdd(Fvs2, 1));
        buffer.Info[1].Mask = 0b110;
        buffer.Info[0].Mask = 1;
        buffer.Info[2].Mask = 1;
        buffer.Info[3].Mask = 1;

        MongolianSupport.InheritFormMasks(buffer);

        CollectionAssert.AreEqual(new uint[] { 1, 0b110, 0b111, 0b111 }, buffer.Info.ToArray().Select(static g => g.Mask).ToArray());

        // A selector in a cluster of its own, after a letter of another cluster, gets nothing.
        var apart = new ShapingBuffer(0, 2, TextDirection.LeftToRight, false);
        Assert.IsTrue(apart.TryAdd(MongolianA, 0));
        Assert.IsTrue(apart.TryAdd(Fvs1, 1));
        apart.Info[0].Mask = 0b110;
        apart.Info[1].Mask = 1;
        MongolianSupport.InheritFormMasks(apart);
        Assert.AreEqual(1u, apart.Info[1].Mask);
    }

    [TestMethod]
    [Requirement("FR-LYT-171")]
    public void Mongolian_IsShapedByTheArabicShaper()
    {
        Assert.AreSame(ArabicShaper.Instance, ScriptShaper.For(ScriptTag.Parse("Mong")));
    }

    #endregion

    #region Hebrew

    [TestMethod]
    [Requirement("FR-LYT-172")]
    public void Hebrew_ComposesLetterAndPointsIntoPresentationForms_WhenTheFaceHasNoMarkPositioning()
    {
        // shin dagesh shin-dot: FB49 (shin + dagesh), then FB2C (FB49 + shin dot).
        AssertShape(s_noMarks, "\u05E9\u05BC\u05C1", "Hebr", [6], [0]);

        // The points are written in any order; canonical order puts qamats (18), dagesh (21) and shin dot (24) in sequence, and the
        // qamats, which has no form with shin, stays behind the composed letter.
        AssertShape(s_noMarks, "\u05E9\u05C1\u05BC\u05B8", "Hebr", [6, 4], [0, 0]);

        // yod hiriq (FB1D); the Yiddish ligature yod-yod-patah (FB1F) is the pair of tsvey yudn and patah; vav holam (FB4B).
        AssertShape(s_noMarks, "\u05D9\u05B4", "Hebr", [9], [0]);
        AssertShape(s_noMarks, "\u05F2\u05B7", "Hebr", [12], [0]);
        AssertShape(s_noMarks, "\u05D5\u05B9", "Hebr", [15], [0]);

        // The letter's own form when only the first step has a glyph in the face.
        AssertShape(s_noMarks, "\u05E9\u05BC", "Hebr", [5], [0]);
    }

    [TestMethod]
    [Requirement("FR-LYT-172")]
    public void Hebrew_PresentationFormsInTheText_AreDecomposedForAFaceWithMarkPositioning()
    {
        // FB2C is shin, dagesh, shin dot: a face that attaches marks shows the letter and its points.
        AssertShape(s_withMarks, "\uFB2C", "Hebr", [1, 2, 3], [0, 0, 0]);
        AssertShape(s_withMarks, "\u05E9\u05BC\u05C1", "Hebr", [1, 2, 3], [0, 0, 0]);

        // A face without mark positioning composes them again.
        AssertShape(s_noMarks, "\uFB2C", "Hebr", [6], [0]);
    }

    [TestMethod]
    [Requirement("FR-LYT-172")]
    public void Hebrew_FaceWithGposThatLacksMarkPositioning_StillComposes()
    {
        AssertShape(s_kernOnly, "\u05E9\u05BC\u05C1", "Hebr", [6], [0]);
    }

    [TestMethod]
    [Requirement("FR-LYT-172")]
    public void Hebrew_HasMarkPositioning_FollowsTheGposFeatures()
    {
        Assert.IsTrue(HebrewShaper.HasMarkPositioning(s_withMarks.Value));
        Assert.IsFalse(HebrewShaper.HasMarkPositioning(s_kernOnly.Value));
        Assert.IsFalse(HebrewShaper.HasMarkPositioning(s_noMarks.Value));
    }

    [TestMethod]
    [Requirement("FR-LYT-172")]
    public void Hebrew_CompositionNeedsAGlyphInTheFace()
    {
        // The face maps FB49 but not FB2C: the second step is left out, the first stays.
        Dictionary<int, int> map = new(s_hebrewMap);
        map.Remove(0xFB2C);
        FontFace face = Face(map, gsub: null, gpos: null, cmap14: false);

        AssertShape(face, "\u05E9\u05BC\u05C1", "Hebr", [5, 3], [0, 0]);

        // A face with neither form keeps the letter and the points.
        map.Remove(0xFB49);
        AssertShape(Face(map, gsub: null, gpos: null, cmap14: false), "\u05E9\u05BC\u05C1", "Hebr", [1, 2, 3], [0, 0, 0]);
    }

    [TestMethod]
    [Requirement("FR-LYT-172")]
    public void Hebrew_CompositionKeepsTheClustersOfTheText()
    {
        AssertShape(s_noMarks, "\u05D0\u05E9\u05BC\u05D1\u05BC\u05BF", "Hebr", [16, 5, 20, 18], [0, 1, 3, 3]);
    }

    [TestMethod]
    [Requirement("FR-LYT-172")]
    public void Hebrew_AMarkWithTheSameOrAHigherClassBetweenBlocksTheComposition()
    {
        // Out of canonical order (the normalization stage never leaves it so): meteg (class 22) blocks the dagesh (class 21), which
        // would otherwise compose with the shin.
        var buffer = new ShapingBuffer(0, 3, TextDirection.LeftToRight, false);
        Assert.IsTrue(buffer.TryAdd(Shin, 0));
        Assert.IsTrue(buffer.TryAdd(Meteg, 0));
        Assert.IsTrue(buffer.TryAdd(Dagesh, 0));

        HebrewShaper.Instance.AfterNormalization(buffer, s_noMarks.Value);

        AssertCodePoints(buffer, Shin, Meteg, Dagesh);

        // In canonical order the dagesh composes and the meteg stays; a rafe next to the letter composes as well (bet rafe is U+FB4C).
        var ordered = new ShapingBuffer(0, 3, TextDirection.LeftToRight, false);
        Assert.IsTrue(ordered.TryAdd(Shin, 0));
        Assert.IsTrue(ordered.TryAdd(Dagesh, 0));
        Assert.IsTrue(ordered.TryAdd(Meteg, 0));
        HebrewShaper.Instance.AfterNormalization(ordered, s_noMarks.Value);
        AssertCodePoints(ordered, 0xFB49, Meteg);

        var rafe = new ShapingBuffer(0, 2, TextDirection.LeftToRight, false);
        Assert.IsTrue(rafe.TryAdd(Bet, 0));
        Assert.IsTrue(rafe.TryAdd(Rafe, 0));
        HebrewShaper.Instance.AfterNormalization(rafe, s_noMarks.Value);
        AssertCodePoints(rafe, 0xFB4C);
    }

    [TestMethod]
    [Requirement("FR-LYT-172")]
    public void Hebrew_OnlyCharactersOfOneClusterCompose()
    {
        var buffer = new ShapingBuffer(0, 2, TextDirection.LeftToRight, false);
        Assert.IsTrue(buffer.TryAdd(Shin, 0));
        Assert.IsTrue(buffer.TryAdd(Dagesh, 1));

        HebrewShaper.Instance.AfterNormalization(buffer, s_noMarks.Value);

        AssertCodePoints(buffer, Shin, Dagesh);
    }

    [TestMethod]
    [Requirement("FR-LYT-172")]
    public void Hebrew_RightToLeftItem_GivesTheGlyphsInVisualOrder()
    {
        ShapedText shaped = TextShaper.Shared.Shape("\u05D0\u05E9\u05BC\u05C1", 0, 4, Request(s_noMarks.Value, "Hebr", TextDirection.RightToLeft));

        int[] expected = [6, 16];
        CollectionAssert.AreEqual(expected, shaped.GlyphIds.ToArray().Select(static g => (int)g).ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-172")]
    public void Hebrew_CompositionPairs_AreTheCanonicalMappingsOfTheBlock()
    {
        string path = Path.Combine(LineBreakConformanceTests.RepositoryRoot(), "eng", "unicode", "17.0.0", "UnicodeData.txt");
        var expected = new Dictionary<(int, int), int>();
        foreach (string line in File.ReadLines(path))
        {
            string[] fields = line.Split(';');
            int codePoint = int.Parse(fields[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            if (codePoint is < 0xFB1D or > 0xFB4F || fields[5].Length == 0 || fields[5][0] == '<')
            {
                continue;
            }

            string[] parts = fields[5].Split(' ');
            if (parts.Length == 2)
            {
                expected[(int.Parse(parts[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture), int.Parse(parts[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture))] = codePoint;
            }
        }

        // Spot checks that do not depend on the parsing above: shin + dagesh, FB49 + shin dot, and a letter without a form.
        Assert.AreEqual(0xFB49, expected[(Shin, Dagesh)]);
        Assert.AreEqual(0xFB2C, expected[(0xFB49, ShinDot)]);
        Assert.IsGreaterThan(30, expected.Count);

        foreach (((int first, int second), int composite) in expected)
        {
            Assert.IsTrue(HebrewShaper.TryGetComposition(first, second, out int actual), $"{first:X4} {second:X4}");
            Assert.AreEqual(composite, actual, $"{first:X4} {second:X4}");
        }

        Assert.IsFalse(HebrewShaper.TryGetComposition(0x05D2, Qamats, out _), "gimel qamats has no presentation form");
        Assert.IsFalse(HebrewShaper.TryGetComposition(Alef, 0x0301, out _));
    }

    [TestMethod]
    [Requirement("FR-LYT-172")]
    public void Hebrew_ScriptShaperSelection()
    {
        Assert.AreSame(HebrewShaper.Instance, ScriptShaper.For(ScriptTag.Parse("Hebr")));
        Assert.AreNotSame(HebrewShaper.Instance, ScriptShaper.For(ScriptTag.Parse("Arab")));
        Assert.AreNotSame(HebrewShaper.Instance, ScriptShaper.For(ScriptTag.Parse("Latn")));
    }

    #endregion

    private static void AssertShape(Lazy<FontFace> face, string text, string script, int[] expectedGlyphs, int[] expectedClusters)
    {
        AssertShape(face.Value, text, script, expectedGlyphs, expectedClusters);
    }

    private static void AssertShape(FontFace face, string text, string script, int[] expectedGlyphs, int[] expectedClusters)
    {
        ShapedText shaped = TextShaper.Shared.Shape(text, 0, text.Length, Request(face, script, TextDirection.LeftToRight));

        CollectionAssert.AreEqual(expectedGlyphs, shaped.GlyphIds.ToArray().Select(static g => (int)g).ToArray(), "glyphs of " + Escape(text));
        CollectionAssert.AreEqual(expectedClusters, shaped.Clusters.ToArray(), "clusters of " + Escape(text));
    }

    private static void AssertCodePoints(ShapingBuffer buffer, params int[] expected)
    {
        CollectionAssert.AreEqual(expected, buffer.Info.ToArray().Select(static g => g.CodePoint).ToArray());
    }

    private static string Escape(string text)
    {
        return string.Join(" ", text.Select(static c => ((int)c).ToString("X4", CultureInfo.InvariantCulture)));
    }

    private static ShapingRequest Request(FontFace face, string script, TextDirection direction)
    {
        return new ShapingRequest(face, 12, direction, ScriptTag.Parse(script), LanguageSystemTag.Default, false);
    }

    /// <summary>The GSUB of the class remarks.</summary>
    private static byte[] MongolianGsub()
    {
        Action<TableWriter, int>[] lookups =
        [
            LayoutTestData.Lookup(4, 0, Ligatures((1, 17, 72))),
            LayoutTestData.Lookup(1, 0, Single([1, 2], [21, 22])),
            LayoutTestData.Lookup(4, 0, Ligatures((1, 18, 73))),
            LayoutTestData.Lookup(1, 0, Single([1, 2], [31, 32])),
            LayoutTestData.Lookup(1, 0, Single([1, 2], [51, 52])),
            LayoutTestData.Lookup(1, 0, Single([16], [80])),
            LayoutTestData.Lookup(4, 0, Ligatures((1, 16, 71))),
            LayoutTestData.Lookup(1, 0, Single([1, 2], [61, 62])),
        ];
        (string Tag, int[] Lookups)[] features =
        [
            ("isol", [0, 1]),
            ("fina", [2, 3]),
            ("medi", [4, 5]),
            ("init", [6, 7]),
        ];
        return LayoutTestData.LayoutTable(features, lookups);
    }

    /// <summary>A GPOS with one feature of the given tag whose lookup is a mark-to-base attachment (dagesh on shin).</summary>
    private static byte[] MarkGpos(string feature)
    {
        Action<TableWriter, int> lookup = feature == "mark"
            ? LayoutTestData.Lookup(4, 0, ShapingTestFaces.MarkToBase([(2, 0, 0), (3, 0, 0)], [(1, 0, 0)]))
            : LayoutTestData.Lookup(2, 0, ShapingTestFaces.PairAdjustment(1, 1, -10));
        return LayoutTestData.LayoutTable([(feature, [0])], [lookup]);
    }

    /// <summary>A single substitution subtable of format 2; the glyphs are in increasing order.</summary>
    private static Action<TableWriter> Single(int[] glyphs, int[] substitutes)
    {
        return w =>
        {
            int subtable = w.Position;
            w.U16(2);
            int coverage = w.Offset16();
            w.U16(substitutes.Length).U16(substitutes);
            w.Here16(coverage, subtable);
            w.Coverage1(glyphs);
        };
    }

    /// <summary>A ligature substitution subtable of two-glyph ligatures (first, second, ligature), the firsts in increasing order.</summary>
    private static Action<TableWriter> Ligatures(params (int First, int Second, int Ligature)[] ligatures)
    {
        return w =>
        {
            int subtable = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(ligatures.Length);
            var setFields = new List<int>();
            for (int i = 0; i < ligatures.Length; i++)
            {
                setFields.Add(w.Offset16());
            }

            w.Here16(coverage, subtable);
            w.Coverage1([.. ligatures.Select(static l => l.First)]);
            for (int i = 0; i < ligatures.Length; i++)
            {
                w.Here16(setFields[i], subtable);
                int set = w.Position;
                w.U16(1);
                int ligatureField = w.Offset16();
                w.Here16(ligatureField, set);
                w.U16(ligatures[i].Ligature, 2, ligatures[i].Second);
            }
        };
    }

    private static FontFace Face(Dictionary<int, int> map, byte[]? gsub, byte[]? gpos, bool cmap14)
    {
        List<(string Tag, byte[] Data)> tables = [.. ReadTables(TestFontFiles.Get(BaseFont).ReadAllBytes()).Where(static t => t.Tag is not ("cmap" or "GSUB" or "GPOS" or "GDEF"))];
        List<(uint Start, uint End, uint Glyph)> groups = [.. map.OrderBy(static p => p.Key).Select(static p => ((uint)p.Key, (uint)p.Key, (uint)p.Value))];
        byte[] format12 = TableBytes.CmapFormat12(12, groups);
        if (cmap14)
        {
            byte[] variations = TableBytes.CmapFormat14(
            [
                ((uint)Fvs1, s_noDefaults, [((uint)MongolianE, 40)]),
                ((uint)Fvs3, [((uint)MongolianA, 0)], []),
                ((uint)Fvs4, s_noDefaults, [((uint)MongolianE, 41)]),
            ]);
            tables.Add(("cmap", TableBytes.Cmap((0, 5, variations), (3, 10, format12))));
        }
        else
        {
            tables.Add(("cmap", TableBytes.Cmap((3, 10, format12))));
        }

        if (gsub is not null)
        {
            tables.Add(("GSUB", gsub));
        }

        if (gpos is not null)
        {
            tables.Add(("GPOS", gpos));
        }

        var sink = new CollectingDiagnosticsSink();
        IReadOnlyList<FontFace> faces = FontFace.Load(SfntTestFonts.Font(SfntTestFonts.TrueType, tables), new FontLoadOptions { Diagnostics = sink });
        Assert.HasCount(1, faces, string.Join("; ", sink.Diagnostics.Select(static d => d.Code.Value + " " + d.Message)));
        Assert.IsGreaterThan(80, faces[0].GlyphCount);
        return faces[0];
    }

    private static List<(string Tag, byte[] Data)> ReadTables(byte[] font)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        var tables = new List<(string Tag, byte[] Data)>(count);
        for (int i = 0; i < count; i++)
        {
            int record = 12 + (16 * i);
            string tag = Encoding.ASCII.GetString(font, record, 4);
            int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8));
            int length = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 12));
            tables.Add((tag, font.AsSpan(offset, length).ToArray()));
        }

        return tables;
    }
}
