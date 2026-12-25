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
/// The Arabic shaper (T12.08.01, FR-LYT-170): joining analysis by Joining_Type with ZWJ, ZWNJ and transparent marks, the forms
/// <c>isol</c>, <c>fina</c>, <c>fin2</c>, <c>fin3</c>, <c>medi</c>, <c>med2</c> and <c>init</c>, then <c>rlig</c>, <c>calt</c> and
/// <c>mset</c>, and the mark reordering of UTR #53, for the scripts of chapter 12 section 6.10.2.
/// </summary>
/// <remarks>
/// <para>
/// The expected forms follow the cursive joining rules R1 to R7 of the Unicode Standard section 9.2 and the Alaph rules S1 to S3 of
/// section 9.3 applied by hand to the Joining_Type of each letter in ArabicShaping.txt; the expected mark orders follow UTR #53 section
/// 3.2 with the classes of UnicodeData.txt.
/// </para>
/// <para>
/// The shaping tests use the tables of the bundled Noto Sans Hebrew with a <c>cmap</c> and a <c>GSUB</c> written by the test (the font has
/// no Arabic): characters map to glyphs 1 to 15 (<see cref="s_map"/>), and each joining feature maps a letter to the glyph that names its
/// form: isolated 20 + n, final 30 + n, medial 50 + n, initial 60 + n for the letter of glyph n, Alaph <c>fin2</c> 40, <c>fin3</c> 41,
/// <c>med2</c> 42. <c>rlig</c> joins initial lam and final alef to 70 and medial lam and final alef to 71; <c>calt</c> turns 70 into 72;
/// <c>mset</c> turns fatha into 75; <c>liga</c> turns 75 into 76 only after <c>mset</c>.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ArabicShaperTests
{
    private const string BaseFont = "Noto Sans Hebrew";

    private const int Beh = 0x0628;
    private const int Teh = 0x062A;
    private const int Alef = 0x0627;
    private const int Lam = 0x0644;
    private const int Hamza = 0x0621;
    private const int Fatha = 0x064E;
    private const int Damma = 0x064F;
    private const int Kasra = 0x0650;
    private const int Shadda = 0x0651;
    private const int Maddah = 0x0653;
    private const int HamzaAbove = 0x0654;
    private const int HamzaBelow = 0x0655;
    private const int SmallHighSeen = 0x06DC;
    private const int Tatweel = 0x0640;
    private const int Zwnj = 0x200C;
    private const int Zwj = 0x200D;
    private const int Cgj = 0x034F;
    private const int Alaph = 0x0710;
    private const int Beth = 0x0712;
    private const int Dalath = 0x0715;
    private const int He = 0x0717;
    private const int Rish = 0x072A;
    private const int NkoA = 0x07CA;
    private const int NkoLajanyalan = 0x07FA;
    private const int MongolianA = 0x1820;
    private const int MongolianFvs1 = 0x180B;
    private const int ManichaeanAleph = 0x10AC0;
    private const int ManichaeanHeth = 0x10ACD;

    private const int N = (int)JoiningForm.None;
    private const int Isol = (int)JoiningForm.Isolated;
    private const int Fina = (int)JoiningForm.Final;
    private const int Fin2 = (int)JoiningForm.Final2;
    private const int Fin3 = (int)JoiningForm.Final3;
    private const int Medi = (int)JoiningForm.Medial;
    private const int Med2 = (int)JoiningForm.Medial2;
    private const int Init = (int)JoiningForm.Initial;

    private static readonly Dictionary<int, int> s_map = new()
    {
        [Beh] = 1,
        [Teh] = 2,
        [Alef] = 3,
        [Lam] = 4,
        [Fatha] = 5,
        [Shadda] = 6,
        [Alaph] = 8,
        [Beth] = 9,
        [Dalath] = 10,
        [He] = 11,
        [NkoA] = 12,
        [Kasra] = 13,
        [HamzaBelow] = 14,
        [Zwj] = 15,
    };

    private static readonly int[] s_letters = [1, 2, 3, 4, 8, 9, 10, 11, 12];

    private static readonly Lazy<FontFace> s_face = new(static () => Face(Gsub()));

    [TestMethod]
    [Requirement("FR-LYT-170")]
    [DataRow(new[] { Beh, Teh, Beh }, new[] { Init, Medi, Fina }, DisplayName = "dual joining letters")]
    [DataRow(new[] { Beh, Alef, Beh }, new[] { Init, Fina, Isol }, DisplayName = "a right joining letter ends the join")]
    [DataRow(new[] { Alef, Beh }, new[] { Isol, Isol }, DisplayName = "alef does not join the following letter")]
    [DataRow(new[] { Beh, Hamza, Beh }, new[] { Isol, N, Isol }, DisplayName = "a non-joining letter takes no form")]
    [DataRow(new[] { Beh, Zwnj, Beh }, new[] { Isol, N, Isol }, DisplayName = "ZWNJ breaks the join")]
    [DataRow(new[] { Beh, Zwj }, new[] { Init, N }, DisplayName = "ZWJ joins without a partner")]
    [DataRow(new[] { Zwj, Beh, Zwj }, new[] { N, Medi, N }, DisplayName = "ZWJ on both sides")]
    [DataRow(new[] { Tatweel, Beh }, new[] { N, Fina }, DisplayName = "tatweel causes joining")]
    [DataRow(new[] { Beh, Fatha, Shadda, Beh }, new[] { Init, N, N, Fina }, DisplayName = "marks are transparent")]
    [DataRow(new[] { Beh }, new[] { Isol }, DisplayName = "a letter alone")]
    public void Arabic_JoiningFollowsTheJoiningTypes(int[] text, int[] expected)
    {
        AssertForms(text, expected);
    }

    [TestMethod]
    [Requirement("FR-LYT-170")]
    [DataRow(new[] { Alaph }, new[] { Isol }, DisplayName = "alaph alone: isolated, since no letter is before it")]
    [DataRow(new[] { Beth, Alaph }, new[] { Init, Fina }, DisplayName = "after a joining letter: final joining (S1)")]
    [DataRow(new[] { Dalath, Alaph }, new[] { Isol, Fin3 }, DisplayName = "after dalath (S3)")]
    [DataRow(new[] { Rish, Alaph }, new[] { Isol, Fin3 }, DisplayName = "after rish (S3)")]
    [DataRow(new[] { He, Alaph }, new[] { Isol, Fin2 }, DisplayName = "after another right joining letter (S2)")]
    [DataRow(new[] { Beth, Alaph, Beth }, new[] { Init, Med2, Isol }, DisplayName = "joined inside a word: med2")]
    [DataRow(new[] { Alaph, Beth }, new[] { Isol, Isol }, DisplayName = "not joined inside a word: isol")]
    [DataRow(new[] { Beth, Alaph, Zwnj }, new[] { Init, Fina, N }, DisplayName = "ZWNJ ends the word")]
    [DataRow(new[] { Dalath, Fatha, Alaph }, new[] { Isol, N, Fin3 }, DisplayName = "marks are skipped by the alaph rules")]
    public void Syriac_AlaphTakesItsFinalAndMedialForms(int[] text, int[] expected)
    {
        AssertForms(text, expected);
    }

    [TestMethod]
    [Requirement("FR-LYT-170")]
    public void NkoMongolianAndManichaean_JoinByTheirJoiningTypes()
    {
        AssertForms([NkoA, NkoA, NkoA], [Init, Medi, Fina]);
        AssertForms([NkoA, NkoLajanyalan], [Init, N]);
        AssertForms([MongolianA, MongolianFvs1, MongolianA], [Init, N, Fina]);

        // Manichaean heth is Left_Joining: it joins the following letter only.
        AssertForms([ManichaeanHeth, ManichaeanAleph], [Init, Fina]);
        AssertForms([ManichaeanAleph, ManichaeanHeth], [Isol, Isol]);
    }

    [TestMethod]
    [Requirement("FR-LYT-170")]
    public void Joining_TakesTheTextAroundTheSequenceAsContext()
    {
        AssertForms([Teh], [Medi], "\u0628", "\u0628");
        AssertForms([Teh], [Init], "\u0627", "\u0628\u064E");
        AssertForms([Teh], [Fina], "\u0628\u064E\u0651", " ");
        AssertForms([Teh], [Isol], "\u0628\u200C", "\u200C\u0628");
        AssertForms([Alaph], [Med2], "\u0712", "\u0712");

        // A context of more transparent characters than the analysis reads counts as none.
        string marks = new('\u064E', ArabicJoining.MaxContextScan);
        AssertForms([Teh], [Init], "\u0628" + marks, "\u0628");
        AssertForms([Teh], [Medi], "\u0628" + marks[1..], "\u0628");
    }

    [TestMethod]
    [Requirement("FR-LYT-170")]
    public void Joining_ReportsWhichCharacterEachJoins()
    {
        int[] text = [Beh, Fatha, Beh, Zwnj, Beh, Alef, Beh];
        var forms = new JoiningForm[text.Length];
        int[] joinedTo = new int[text.Length];

        ArabicJoining.Analyze(text, [], [], forms, joinedTo);

        CollectionAssert.AreEqual(new[] { -1, -1, 0, -1, -1, 4, -1 }, joinedTo);
        Assert.ThrowsExactly<ArgumentException>(() => ArabicJoining.Analyze(text, [], [], new JoiningForm[1], joinedTo));
    }

    [TestMethod]
    [Requirement("FR-LYT-170")]
    [DataRow(new[] { Beh, Fatha, Shadda }, new[] { Beh, Shadda, Fatha }, DisplayName = "shadda first")]
    [DataRow(new[] { Alef, Damma, HamzaAbove }, new[] { Alef, HamzaAbove, Damma }, DisplayName = "UTR 53 example 1a: damma over hamza")]
    [DataRow(new[] { Alef, Kasra, HamzaBelow }, new[] { Alef, HamzaBelow, Kasra }, DisplayName = "UTR 53 example 1b: kasra below hamza")]
    [DataRow(new[] { Beh, Kasra, SmallHighSeen, Shadda, HamzaBelow, Fatha }, new[] { Beh, HamzaBelow, SmallHighSeen, Shadda, Fatha, Kasra }, DisplayName = "below MCM, above MCM, shadda, the rest")]
    [DataRow(new[] { Alef, Maddah, HamzaAbove }, new[] { Alef, Maddah, HamzaAbove }, DisplayName = "an MCM after another above mark stays")]
    [DataRow(new[] { Alef, Kasra, Cgj, HamzaBelow }, new[] { Alef, Kasra, Cgj, HamzaBelow }, DisplayName = "CGJ keeps the order written")]
    [DataRow(new[] { Beh, Shadda, Fatha, Beh, HamzaAbove, Fatha }, new[] { Beh, Shadda, Fatha, Beh, HamzaAbove, Fatha }, DisplayName = "already in order")]
    public void ReorderMarks_FollowsUtr53(int[] text, int[] expected)
    {
        ShapingBuffer buffer = Buffer(text, clusters: null);

        ArabicShaper.ReorderMarks(buffer);

        CollectionAssert.AreEqual(expected, buffer.Info.ToArray().Select(static g => g.CodePoint).ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-170")]
    public void ReorderMarks_MergesTheClustersOfAReorderedRun()
    {
        ShapingBuffer buffer = Buffer([Beh, Fatha, Shadda, Beh, Shadda], clusters: [0, 1, 2, 3, 4]);

        ArabicShaper.ReorderMarks(buffer);

        CollectionAssert.AreEqual(new[] { Beh, Shadda, Fatha, Beh, Shadda }, buffer.Info.ToArray().Select(static g => g.CodePoint).ToArray());
        int[] expectedClusters = [0, 1, 1, 3, 4];
        CollectionAssert.AreEqual(expectedClusters, buffer.Info.ToArray().Select(static g => g.Cluster).ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-170")]
    public void ModifierCombiningMarks_AreThoseOfPropList()
    {
        string path = Path.Combine(LineBreakConformanceTests.RepositoryRoot(), "eng", "unicode", "17.0.0", "PropList.txt");
        var expected = new HashSet<int>();
        foreach (string line in File.ReadLines(path))
        {
            string data = line.Split('#')[0];
            string[] fields = data.Split(';');
            if (fields.Length != 2 || fields[1].Trim() != "Modifier_Combining_Mark")
            {
                continue;
            }

            string[] range = fields[0].Trim().Split("..");
            int first = int.Parse(range[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            int last = range.Length == 2 ? int.Parse(range[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture) : first;
            for (int c = first; c <= last; c++)
            {
                expected.Add(c);
            }
        }

        Assert.IsNotEmpty(expected);
        for (int c = 0; c <= 0x10FFFF; c++)
        {
            Assert.AreEqual(expected.Contains(c), ArabicShaper.IsModifierCombiningMark(c), c.ToString("X4", CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-170")]
    public void ScriptShaper_ChoosesTheArabicShaperForItsScripts()
    {
        string[] scripts = ["Arab", "Syrc", "Nkoo", "Mong", "Mand", "Mani", "Phlp", "Adlm", "Rohg", "Sogd", "Ougr", "Chrs"];
        foreach (string code in scripts)
        {
            Assert.AreSame(ArabicShaper.Instance, ScriptShaper.For(ScriptTag.Parse(code)), code);
        }

        Assert.AreNotSame(ArabicShaper.Instance, ScriptShaper.For(ScriptTag.Parse("Latn")));
        Assert.AreNotSame(ArabicShaper.Instance, ScriptShaper.For(ScriptTag.Parse("Hebr")));
        Assert.AreNotSame(ArabicShaper.Instance, ScriptShaper.For(ScriptTag.Unspecified));
    }

    [TestMethod]
    [Requirement("FR-LYT-170")]
    public void Plan_HasTheJoiningFeaturesInOrder_ThenRligRcltCaltMset_ThenTheLigatures()
    {
        var builder = new FeaturePlanBuilder();
        FeaturePlan.AddDefaultFeatures(builder, TextDirection.RightToLeft, false, ArabicShaper.Instance.AddFeatures);
        FeaturePlan plan = builder.Build(s_face.Value, ScriptTag.Parse("Arab"), LanguageSystemTag.Default);

        string[] stages = [.. plan.SubstitutionStages.Select(static s => string.Join(",", s.Lookups.Select(static l => Text(l.FeatureTag))))];

        // Stage 0 has ccmp and locl, which the test font lacks; lookups 0 to 6 are the joining features, 7 rlig, 8 calt, 9 mset, 10 liga.
        string[] expected = ["", "isol", "fina", "fin2", "fin3", "medi", "med2", "init", "rlig", "", "calt", "mset", "liga"];
        CollectionAssert.AreEqual(expected, stages);
        foreach (string tag in new[] { "isol", "fina", "fin2", "fin3", "medi", "med2", "init" })
        {
            uint mask = plan.GetMask(Tag(tag));
            Assert.AreNotEqual(0u, mask, tag);
            Assert.AreNotEqual(FeaturePlan.GlobalMask, mask, tag);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-170")]
    public void Shape_SelectsTheJoiningForms()
    {
        // Glyphs in visual order: right to left.
        AssertGlyphs(Shape("\u0628\u062A\u0628"), 31, 52, 61);
        AssertGlyphs(Shape("\u0628\u0627\u0628"), 21, 33, 61);
        AssertGlyphs(Shape("\u0628"), 21);

        // The face has no space glyph, so the hidden ZWNJ is removed (DefaultIgnorables); both behs stay isolated.
        AssertGlyphs(Shape("\u0628\u200C\u0628"), 21, 21);
        AssertGlyphs(Shape("\u0628\u064E\u0628"), 31, 76, 61);
    }

    [TestMethod]
    [Requirement("FR-LYT-170")]
    public void Shape_LamAlef_IsARequiredLigature_ThenCalt()
    {
        AssertGlyphs(Shape("\u0644\u0627"), 72);
        AssertGlyphs(Shape("\u0628\u0644\u0627"), 71, 61);

        // rlig is required: switching optional ligatures off keeps it, and calt.
        AssertGlyphs(Shape("\u0644\u0627", new FeatureSettings { DisableLigatures = true }), 72);
    }

    [TestMethod]
    [Requirement("FR-LYT-170")]
    public void Shape_MsetAppliesAfterTheJoiningForms_AndBeforeLiga()
    {
        AssertGlyphs(Shape("\u0628\u064E"), 76, 21);
        AssertGlyphs(Shape("\u0628\u064E", new FeatureSettings { DisableLigatures = true }), 75, 21);
    }

    [TestMethod]
    [Requirement("FR-LYT-170")]
    public void Shape_ReordersMarksBeforeSubstitution()
    {
        // fatha shadda becomes shadda fatha (UTR #53); fatha then goes through mset and liga.
        AssertGlyphs(Shape("\u0628\u064E\u0651"), 76, 6, 21);
        AssertGlyphs(Shape("\u0628\u0650\u0655"), 13, 14, 21);
    }

    [TestMethod]
    [Requirement("FR-LYT-170")]
    public void Shape_SyriacFinalForms()
    {
        AssertGlyphs(Shape("\u0710", "Syrc"), 28);
        AssertGlyphs(Shape("\u0712\u0710", "Syrc"), 34, 69);
        AssertGlyphs(Shape("\u0715\u0710", "Syrc"), 41, 30);
        AssertGlyphs(Shape("\u0717\u0710", "Syrc"), 40, 31);
        AssertGlyphs(Shape("\u0712\u0710\u0712", "Syrc"), 29, 42, 69);
    }

    [TestMethod]
    [Requirement("FR-LYT-170")]
    public void Shape_Nko()
    {
        // N'Ko is written right to left: final, medial, initial in visual order.
        AssertGlyphs(Shape("\u07CA\u07CA\u07CA", "Nkoo"), 42, 62, 72);
    }

    [TestMethod]
    [Requirement("FR-LYT-170")]
    public void Shape_UsesTheTextAroundTheItem()
    {
        const string Context = "\u0628\u062A\u0628";
        ShapedText middle = TextShaper.Shared.Shape(Context, 1, 1, Request("Arab", default));
        ShapedText last = TextShaper.Shared.Shape(Context, 2, 1, Request("Arab", default));

        AssertGlyphs(middle, 52);
        AssertGlyphs(last, 31);
    }

    [TestMethod]
    [Requirement("FR-LYT-150")]
    [Requirement("FR-LYT-170")]
    public void Shape_JoinedLetters_AreUnsafeToBreak()
    {
        // Logical order: beh teh ZWNJ beh; the hidden ZWNJ joins the cluster of teh. The result is in visual order, so it is read back
        // to front.
        ShapedText shaped = Shape("\u0628\u062A\u200C\u0628");
        GlyphFlags[] logical = [.. shaped.Flags.ToArray().Reverse()];
        int[] clusters = [.. shaped.Clusters.ToArray().Reverse()];

        int[] expectedClusters = [0, 1, 3];
        CollectionAssert.AreEqual(expectedClusters, clusters);
        Assert.AreEqual(GlyphFlags.None, logical[0] & GlyphFlags.UnsafeToBreak);
        Assert.AreEqual(GlyphFlags.UnsafeToBreak, logical[1] & GlyphFlags.UnsafeToBreak, "teh joins beh");
        Assert.AreEqual(GlyphFlags.None, logical[2] & GlyphFlags.UnsafeToBreak, "beh after ZWNJ joins nothing");
    }

    private static void AssertForms(int[] text, int[] expected, string before = "", string after = "")
    {
        var forms = new JoiningForm[text.Length];
        int[] joinedTo = new int[text.Length];

        ArabicJoining.Analyze(text, before, after, forms, joinedTo);

        CollectionAssert.AreEqual(expected, forms.Select(static f => (int)f).ToArray(), string.Join(" ", forms));
    }

    private static ShapingBuffer Buffer(int[] text, int[]? clusters)
    {
        var buffer = new ShapingBuffer(0, text.Length, TextDirection.RightToLeft, false);
        for (int i = 0; i < text.Length; i++)
        {
            Assert.IsTrue(buffer.TryAdd(text[i], clusters?[i] ?? 0));
        }

        return buffer;
    }

    private static ShapedText Shape(string text, string script = "Arab")
    {
        return Shape(text, default, script);
    }

    private static ShapedText Shape(string text, FeatureSettings settings, string script = "Arab")
    {
        return TextShaper.Shared.Shape(text, 0, text.Length, Request(script, settings));
    }

    private static ShapingRequest Request(string script, FeatureSettings settings)
    {
        return new ShapingRequest(s_face.Value, 12, TextDirection.RightToLeft, ScriptTag.Parse(script), LanguageSystemTag.Default, false, settings);
    }

    private static void AssertGlyphs(ShapedText shaped, params int[] expected)
    {
        CollectionAssert.AreEqual(expected, shaped.GlyphIds.ToArray().Select(static glyph => (int)glyph).ToArray());
    }

    private static uint Tag(string text)
    {
        return SfntTestFonts.Tag(text.PadRight(4));
    }

    private static string Text(uint tag)
    {
        return Encoding.ASCII.GetString([(byte)(tag >> 24), (byte)(tag >> 16), (byte)(tag >> 8), (byte)tag]);
    }

    /// <summary>The GSUB of the class remarks.</summary>
    private static byte[] Gsub()
    {
        int[] medial = [1, 2, 4, 9, 12];
        int[] initial = [1, 2, 4, 9, 12];
        int[] final = [.. s_letters.Where(static g => g != 8)];
        Action<TableWriter, int>[] lookups =
        [
            LayoutTestData.Lookup(1, 0, Single(s_letters, [.. s_letters.Select(static g => 20 + g)])),
            LayoutTestData.Lookup(1, 0, Single([.. final, 8], [.. final.Select(static g => 30 + g), 34])),
            LayoutTestData.Lookup(1, 0, Single([8], [40])),
            LayoutTestData.Lookup(1, 0, Single([8], [41])),
            LayoutTestData.Lookup(1, 0, Single(medial, [.. medial.Select(static g => 50 + g)])),
            LayoutTestData.Lookup(1, 0, Single([8], [42])),
            LayoutTestData.Lookup(1, 0, Single(initial, [.. initial.Select(static g => 60 + g)])),
            LayoutTestData.Lookup(4, 0, Ligatures((54, 33, 71), (64, 33, 70))),
            LayoutTestData.Lookup(1, 0, Single([70], [72])),
            LayoutTestData.Lookup(1, 0, Single([5], [75])),
            LayoutTestData.Lookup(1, 0, Single([75], [76])),
        ];
        (string Tag, int[] Lookups)[] features =
        [
            ("isol", [0]),
            ("fina", [1]),
            ("fin2", [2]),
            ("fin3", [3]),
            ("medi", [4]),
            ("med2", [5]),
            ("init", [6]),
            ("rlig", [7]),
            ("calt", [8]),
            ("mset", [9]),
            ("liga", [10]),
        ];
        return LayoutTestData.LayoutTable(features, lookups);
    }

    /// <summary>A single substitution subtable of format 2; the glyphs are sorted for the coverage table.</summary>
    private static Action<TableWriter> Single(int[] glyphs, int[] substitutes)
    {
        int[] order = [.. Enumerable.Range(0, glyphs.Length).OrderBy(i => glyphs[i])];
        int[] sortedGlyphs = [.. order.Select(i => glyphs[i])];
        int[] sortedSubstitutes = [.. order.Select(i => substitutes[i])];
        return w =>
        {
            int subtable = w.Position;
            w.U16(2);
            int coverage = w.Offset16();
            w.U16(sortedSubstitutes.Length).U16(sortedSubstitutes);
            w.Here16(coverage, subtable);
            w.Coverage1(sortedGlyphs);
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

    private static FontFace Face(byte[] gsub)
    {
        List<(string Tag, byte[] Data)> tables = [.. ReadTables(TestFontFiles.Get(BaseFont).ReadAllBytes()).Where(static t => t.Tag is not ("cmap" or "GSUB" or "GPOS" or "GDEF"))];
        List<(uint Start, uint End, uint Glyph)> groups = [.. s_map.OrderBy(static p => p.Key).Select(static p => ((uint)p.Key, (uint)p.Key, (uint)p.Value))];
        tables.Add(("cmap", TableBytes.Cmap((3, 10, TableBytes.CmapFormat12(12, groups)))));
        tables.Add(("GSUB", gsub));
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
