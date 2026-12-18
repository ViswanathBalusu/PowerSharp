// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Equations;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>
/// The letter styles of the math layout (T19.13.02, FR-MTH-184, chapter 19 section 6.6.3): every script and style combination, the 24
/// holes of the Mathematical Alphanumeric Symbols block, the italic convention and the rule that stored alphanumeric characters stay as
/// they are. The expectations do not come from the code under test and are not typed here: they are read from the Unicode Character Database
/// file <c>UnicodeData.txt</c> of the repository (<see cref="Oracle"/>). Its character names give the alphabet of every code point of the
/// block U+1D400 to U+1D7FF ("MATHEMATICAL SANS-SERIF BOLD ITALIC SMALL A"), its <c>&lt;font&gt;</c> decompositions give the base character,
/// the code points it does not list are the reserved ones, and the Letterlike Symbols whose names and decompositions say they are
/// the script, black-letter, double-struck or Planck forms of a letter that the block reserves are the characters that stand in for the holes.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MathAlphanumericTests
{
    // The words that the Unicode names use for the 13 alphabets, in the order of MathAlphabet.
    private static readonly string[] s_alphabetNames =
    [
        "BOLD",
        "ITALIC",
        "BOLD ITALIC",
        "SCRIPT",
        "BOLD SCRIPT",
        "FRAKTUR",
        "DOUBLE-STRUCK",
        "BOLD FRAKTUR",
        "SANS-SERIF",
        "SANS-SERIF BOLD",
        "SANS-SERIF ITALIC",
        "SANS-SERIF BOLD ITALIC",
        "MONOSPACE",
    ];

    private static readonly MathScript?[] s_scripts =
    [
        null,
        MathScript.Roman,
        MathScript.Script,
        MathScript.Fraktur,
        MathScript.DoubleStruck,
        MathScript.SansSerif,
        MathScript.Monospace,
        MathScript.Unknown,
    ];

    private static readonly MathStyle?[] s_styles = [null, MathStyle.Plain, MathStyle.Bold, MathStyle.Italic, MathStyle.BoldItalic, MathStyle.Unknown];

    private static readonly MathItalicConvention[] s_conventions = [MathItalicConvention.TeX, MathItalicConvention.Iso];

    private static readonly Lazy<Oracle> s_oracle = new(Oracle.Load);

    [TestMethod]
    [Requirement("FR-MTH-184")]
    public void Oracle_ReadsTheBlockAsTheStandardDescribesIt()
    {
        // The facts of the Unicode Standard (section 22.2) that the oracle must show before it can be trusted: 996 assigned code points
        // of 1024, 24 letters in the Letterlike Symbols block, 13 alphabets.
        Oracle oracle = s_oracle.Value;
        Assert.AreEqual(996, oracle.Assigned.Count);
        Assert.HasCount(24, oracle.Holes);
        Assert.AreEqual(996 + 24, oracle.Reverse.Count);
        Assert.AreEqual(13, oracle.Forward.Keys.Select(k => k.Alphabet).Distinct().Count());
        CollectionAssert.AreEquivalent(s_alphabetNames, oracle.Forward.Keys.Select(k => k.Alphabet).Distinct().ToArray());
        Assert.AreEqual(0x210E, oracle.Forward[("ITALIC", 'h')]);
        Assert.AreEqual(0x212C, oracle.Forward[("SCRIPT", 'B')]);
        Assert.AreEqual(0x212D, oracle.Forward[("FRAKTUR", 'C')]);
        Assert.AreEqual(0x211D, oracle.Forward[("DOUBLE-STRUCK", 'R')]);
        Assert.AreEqual(0x1D6A4, oracle.Forward[("ITALIC", 0x0131)]);
    }

    [TestMethod]
    [Requirement("FR-MTH-184")]
    public void Block_EveryCodePoint_IsDecodedAsTheDatabaseSays_AndTheReservedOnesAreNot()
    {
        Oracle oracle = s_oracle.Value;
        for (int codePoint = 0x1D400; codePoint <= 0x1D7FF; codePoint++)
        {
            bool assigned = oracle.Assigned.Contains(codePoint);
            Assert.AreEqual(assigned, MathAlphanumerics.TryDecode(codePoint, out int baseCodePoint, out MathAlphabet alphabet), $"U+{codePoint:X}");
            Assert.AreEqual(assigned, MathAlphanumerics.IsStyledAlphanumeric(codePoint), $"U+{codePoint:X}");
            if (assigned)
            {
                (string name, int expectedBase) = oracle.Reverse[codePoint];
                Assert.AreEqual(expectedBase, baseCodePoint, $"U+{codePoint:X}");
                Assert.AreEqual(name, s_alphabetNames[(int)alphabet], $"U+{codePoint:X}");
            }
        }

        // The 24 Letterlike Symbols are styled letters too, and nothing else outside the block is.
        foreach (Hole hole in oracle.Holes)
        {
            Assert.IsTrue(MathAlphanumerics.TryDecode(hole.Letterlike, out int baseCodePoint, out MathAlphabet alphabet), $"U+{hole.Letterlike:X}");
            Assert.AreEqual(hole.Base, baseCodePoint);
            Assert.AreEqual(hole.Alphabet, s_alphabetNames[(int)alphabet]);
            Assert.IsTrue(MathAlphanumerics.IsStyledAlphanumeric(hole.Letterlike));
        }

        foreach (int other in new[] { 'a', '1', 0x03B1, 0x2202, 0x1D3FF, 0x1D800, 0x2113, 0x2145, 0x2139 })
        {
            Assert.IsFalse(MathAlphanumerics.IsStyledAlphanumeric(other), $"U+{other:X}");
        }
    }

    [TestMethod]
    [Requirement("FR-MTH-184")]
    public void Holes_AreTheReservedCodePointsAndTheLetterlikeSymbolsThatStandForThem()
    {
        Oracle oracle = s_oracle.Value;
        IReadOnlyList<(int Hole, int Letterlike)> holes = MathAlphanumerics.GetHoles();
        Assert.HasCount(24, holes);
        CollectionAssert.AreEqual(
            oracle.Holes.OrderBy(h => h.Reserved).Select(h => (h.Reserved, h.Letterlike)).ToArray(),
            holes.ToArray());
        foreach (Hole hole in oracle.Holes)
        {
            Assert.IsFalse(oracle.Assigned.Contains(hole.Reserved), $"U+{hole.Reserved:X} is reserved");
            Assert.IsTrue(MathAlphanumerics.TryGetLetterlike(hole.Reserved, out int letterlike), $"U+{hole.Reserved:X}");
            Assert.AreEqual(hole.Letterlike, letterlike, $"U+{hole.Reserved:X}");
            Assert.IsFalse(MathAlphanumerics.TryDecode(hole.Reserved, out _, out _));

            // The character that Map gives for the letter in its alphabet is the Letterlike Symbol.
            int alphabet = Array.IndexOf(s_alphabetNames, hole.Alphabet);
            Assert.IsTrue(MathAlphanumerics.TryMap((MathAlphabet)alphabet, hole.Base, out int mapped));
            Assert.AreEqual(hole.Letterlike, mapped, $"{hole.Alphabet} {(char)hole.Base}");
        }

        // The four reserved code points of the block that are not holes: they stay unassigned and no letter maps to them.
        foreach (int reserved in new[] { 0x1D6A6, 0x1D6A7, 0x1D7CC, 0x1D7CD })
        {
            Assert.IsFalse(oracle.Assigned.Contains(reserved));
            Assert.IsFalse(MathAlphanumerics.TryGetLetterlike(reserved, out _));
            Assert.IsFalse(oracle.Holes.Any(h => h.Reserved == reserved));
        }

        Assert.IsFalse(MathAlphanumerics.TryGetLetterlike(0x1D454, out _));
        Assert.IsFalse(MathAlphanumerics.TryGetLetterlike(0x210E, out _));

        // The examples of chapter 19 section 6.6.3.
        Assert.AreEqual(0x210E, MathAlphanumerics.Map('h', MathScript.Roman, MathStyle.Italic));
        Assert.AreEqual(0x212C, MathAlphanumerics.Map('B', MathScript.Script, MathStyle.Plain));
        Assert.AreEqual(0x212D, MathAlphanumerics.Map('C', MathScript.Fraktur, MathStyle.Plain));
        Assert.AreEqual(0x211D, MathAlphanumerics.Map('R', MathScript.DoubleStruck, MathStyle.Plain));
    }

    [TestMethod]
    [Requirement("FR-MTH-184")]
    public void TryMap_EveryAlphabetAndBaseCharacter_GivesTheCharacterOfTheDatabase()
    {
        Oracle oracle = s_oracle.Value;
        Assert.AreEqual(13, MathAlphanumerics.AlphabetCount);
        int[] bases = oracle.Forward.Keys.Select(k => k.Base).Distinct().Order().ToArray();
        int present = 0;
        for (int a = 0; a < s_alphabetNames.Length; a++)
        {
            string name = s_alphabetNames[a];
            foreach (int baseCodePoint in bases)
            {
                bool expected = oracle.Forward.TryGetValue((name, baseCodePoint), out int expectedMapped);
                bool actual = MathAlphanumerics.TryMap((MathAlphabet)a, baseCodePoint, out int mapped);
                Assert.AreEqual(expected, actual, $"{name} U+{baseCodePoint:X}");
                if (expected)
                {
                    Assert.AreEqual(expectedMapped, mapped, $"{name} U+{baseCodePoint:X}");
                    present++;
                }
                else
                {
                    Assert.AreEqual(0, mapped);
                }
            }
        }

        Assert.AreEqual(oracle.Forward.Count, present);

        // 13 Latin alphabets of 52, 5 Greek ones of 58, 5 digit ones of 10, two dotless letters and two digammas.
        Assert.AreEqual((13 * 52) + (5 * 58) + (5 * 10) + 2 + 2, present);
        Assert.IsFalse(MathAlphanumerics.TryMap(MathAlphabet.Bold, '+', out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MathAlphanumerics.TryMap((MathAlphabet)13, 'a', out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MathAlphanumerics.TryMap((MathAlphabet)(-1), 'a', out _));
    }

    [TestMethod]
    [Requirement("FR-MTH-184")]
    public void Map_EveryScriptAndStyleCombination_GivesTheCharacterOfTheDatabase()
    {
        Oracle oracle = s_oracle.Value;
        string others = "+=(\u00E9";
        int[] bases = [.. oracle.Forward.Keys.Select(k => k.Base).Distinct().Order(), .. others.Select(c => (int)c)];
        int checkedCharacters = 0;
        foreach (MathScript? script in s_scripts)
        {
            foreach (MathStyle? style in s_styles)
            {
                foreach (MathItalicConvention convention in s_conventions)
                {
                    var expectedText = new StringBuilder();
                    var baseText = new StringBuilder();
                    foreach (int baseCodePoint in bases)
                    {
                        int expected = oracle.Expected(baseCodePoint, script, style, convention);
                        Assert.AreEqual(expected, MathAlphanumerics.Map(baseCodePoint, script, style, convention), $"U+{baseCodePoint:X4} {script} {style} {convention}");
                        expectedText.Append(char.ConvertFromUtf32(expected));
                        baseText.Append(char.ConvertFromUtf32(baseCodePoint));
                        checkedCharacters++;
                    }

                    // The text overload maps the same characters in a row.
                    Assert.AreEqual(expectedText.ToString(), MathAlphanumerics.MapText(baseText.ToString(), script, style, convention), $"{script} {style} {convention}");
                }
            }
        }

        Assert.AreEqual(8 * 6 * 2 * bases.Length, checkedCharacters);
    }

    [TestMethod]
    [Requirement("FR-MTH-184")]
    public void Select_EveryScriptAndStyle_ChoosesTheAlphabetOfTheTable()
    {
        // The table of chapter 19 section 6.6.3: which alphabet each script and style select; the script, fraktur and double-struck
        // alphabets have no italic form, and the double-struck and monospace ones have no bold form.
        (MathScript Script, MathStyle Style, string? Alphabet)[] rows =
        [
            (MathScript.Roman, MathStyle.Plain, null),
            (MathScript.Roman, MathStyle.Bold, "BOLD"),
            (MathScript.Roman, MathStyle.Italic, "ITALIC"),
            (MathScript.Roman, MathStyle.BoldItalic, "BOLD ITALIC"),
            (MathScript.Script, MathStyle.Plain, "SCRIPT"),
            (MathScript.Script, MathStyle.Italic, "SCRIPT"),
            (MathScript.Script, MathStyle.Bold, "BOLD SCRIPT"),
            (MathScript.Script, MathStyle.BoldItalic, "BOLD SCRIPT"),
            (MathScript.Fraktur, MathStyle.Plain, "FRAKTUR"),
            (MathScript.Fraktur, MathStyle.Italic, "FRAKTUR"),
            (MathScript.Fraktur, MathStyle.Bold, "BOLD FRAKTUR"),
            (MathScript.Fraktur, MathStyle.BoldItalic, "BOLD FRAKTUR"),
            (MathScript.DoubleStruck, MathStyle.Plain, "DOUBLE-STRUCK"),
            (MathScript.DoubleStruck, MathStyle.Italic, "DOUBLE-STRUCK"),
            (MathScript.DoubleStruck, MathStyle.Bold, "DOUBLE-STRUCK"),
            (MathScript.DoubleStruck, MathStyle.BoldItalic, "DOUBLE-STRUCK"),
            (MathScript.SansSerif, MathStyle.Plain, "SANS-SERIF"),
            (MathScript.SansSerif, MathStyle.Bold, "SANS-SERIF BOLD"),
            (MathScript.SansSerif, MathStyle.Italic, "SANS-SERIF ITALIC"),
            (MathScript.SansSerif, MathStyle.BoldItalic, "SANS-SERIF BOLD ITALIC"),
            (MathScript.Monospace, MathStyle.Plain, "MONOSPACE"),
            (MathScript.Monospace, MathStyle.Italic, "MONOSPACE"),
            (MathScript.Monospace, MathStyle.Bold, "MONOSPACE"),
            (MathScript.Monospace, MathStyle.BoldItalic, "MONOSPACE"),
        ];

        Oracle oracle = s_oracle.Value;
        foreach ((MathScript script, MathStyle style, string? name) in rows)
        {
            MathAlphabet? selected = MathAlphanumerics.Select(script, style);
            Assert.AreEqual(name, selected is null ? null : s_alphabetNames[(int)selected.Value], $"{script} {style}");
            if (name is not null)
            {
                Assert.AreEqual(oracle.Forward[(name, 'a')], MathAlphanumerics.Map('a', script, style), $"{script} {style}");
            }
        }

        // Unknown tokens read as Roman and plain.
        Assert.IsNull(MathAlphanumerics.Select(MathScript.Unknown, MathStyle.Unknown));
        Assert.AreEqual(MathAlphabet.Bold, MathAlphanumerics.Select(MathScript.Unknown, MathStyle.Bold));
        Assert.AreEqual(MathAlphabet.Script, MathAlphanumerics.Select(MathScript.Script, MathStyle.Unknown));

        // GetScriptAndStyle is the way back.
        for (int a = 0; a < 13; a++)
        {
            (MathScript script, MathStyle style) = MathAlphanumerics.GetScriptAndStyle((MathAlphabet)a);
            Assert.AreEqual((MathAlphabet)a, MathAlphanumerics.Select(script, style));
        }

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MathAlphanumerics.GetScriptAndStyle((MathAlphabet)13));
    }

    [TestMethod]
    [Requirement("FR-MTH-184")]
    public void Map_WithoutStyle_FollowsTheItalicConvention()
    {
        // TeX: Latin letters and lower-case Greek letters are italic (U+1D44E is italic a, U+1D6FC italic alpha); capital Greek is upright.
        Assert.AreEqual(0x1D44E, MathAlphanumerics.Map('a', null, null));
        Assert.AreEqual(0x1D434, MathAlphanumerics.Map('A', MathScript.Roman, null));
        Assert.AreEqual(0x1D6FC, MathAlphanumerics.Map(0x03B1, null, null));
        Assert.AreEqual(0x03A9, MathAlphanumerics.Map(0x03A9, null, null, MathItalicConvention.TeX));
        Assert.AreEqual(0x03F4, MathAlphanumerics.Map(0x03F4, null, null));
        Assert.AreEqual(0x210E, MathAlphanumerics.Map('h', null, null));

        // ISO: capital Greek is italic as well (italic capital alpha is U+1D6E2, omega U+1D6FA).
        Assert.AreEqual(0x1D6E2, MathAlphanumerics.Map(0x0391, null, null, MathItalicConvention.Iso));
        Assert.AreEqual(0x1D6FA, MathAlphanumerics.Map(0x03A9, null, null, MathItalicConvention.Iso));
        Assert.AreEqual(0x1D6FC, MathAlphanumerics.Map(0x03B1, null, null, MathItalicConvention.Iso));

        // Digits, operators, nabla and the partial differential are upright; the final sigma, the variant letters and the dotless letters are letters.
        foreach (char c in "0123456789+-=()<>\u2207\u2202\u00E9")
        {
            Assert.AreEqual(c, MathAlphanumerics.Map(c, null, null), $"U+{(int)c:X4}");
            Assert.AreEqual(c, MathAlphanumerics.Map(c, null, null, MathItalicConvention.Iso), $"U+{(int)c:X4}");
        }

        Assert.AreEqual(0x1D70D, MathAlphanumerics.Map(0x03C2, null, null));
        Assert.AreEqual(0x1D716, MathAlphanumerics.Map(0x03F5, null, null));
        Assert.AreEqual(0x1D6A4, MathAlphanumerics.Map(0x0131, null, null));
        Assert.AreEqual(0x1D6A5, MathAlphanumerics.Map(0x0237, null, null));

        // A declared style or alphabet is not the default: plain stays plain, and the other alphabets use their regular form.
        Assert.AreEqual('a', MathAlphanumerics.Map('a', null, MathStyle.Plain));
        Assert.AreEqual(0x03B1, MathAlphanumerics.Map(0x03B1, MathScript.Roman, MathStyle.Plain));
        Assert.AreEqual(0x1D41A, MathAlphanumerics.Map('a', null, MathStyle.Bold));
        Assert.AreEqual(0x1D5BA, MathAlphanumerics.Map('a', MathScript.SansSerif, null));
        Assert.AreEqual(0x1D68A, MathAlphanumerics.Map('a', MathScript.Monospace, null));

        // The nabla and the partial differential have bold forms (U+1D6C1 and U+1D6DB).
        Assert.AreEqual(0x1D6C1, MathAlphanumerics.Map(0x2207, null, MathStyle.Bold));
        Assert.AreEqual(0x1D6DB, MathAlphanumerics.Map(0x2202, null, MathStyle.Bold));
    }

    [TestMethod]
    [Requirement("FR-MTH-184")]
    public void Map_DigitsWithoutAnItalicForm_UseTheUprightForm()
    {
        Assert.AreEqual('7', MathAlphanumerics.Map('7', MathScript.Roman, MathStyle.Italic));
        Assert.AreEqual(0x1D7D5, MathAlphanumerics.Map('7', MathScript.Roman, MathStyle.Bold));
        Assert.AreEqual(0x1D7D5, MathAlphanumerics.Map('7', MathScript.Roman, MathStyle.BoldItalic));
        Assert.AreEqual(0x1D7E9, MathAlphanumerics.Map('7', MathScript.SansSerif, MathStyle.Italic));
        Assert.AreEqual(0x1D7F3, MathAlphanumerics.Map('7', MathScript.SansSerif, MathStyle.BoldItalic));
        Assert.AreEqual('7', MathAlphanumerics.Map('7', MathScript.Script, MathStyle.Bold));
        Assert.AreEqual(0x1D7DF, MathAlphanumerics.Map('7', MathScript.DoubleStruck, null));
        Assert.AreEqual(0x1D7FD, MathAlphanumerics.Map('7', MathScript.Monospace, null));
    }

    [TestMethod]
    [Requirement("FR-MTH-184")]
    [Requirement("FR-MTH-053")]
    public void MapText_StoredAlphanumerics_AreKeptWhateverTheStyle()
    {
        Oracle oracle = s_oracle.Value;
        var stored = new StringBuilder();
        foreach (int codePoint in oracle.Reverse.Keys.Order())
        {
            stored.Append(char.ConvertFromUtf32(codePoint));
        }

        string text = stored.ToString();
        foreach (MathScript? script in s_scripts)
        {
            foreach (MathStyle? style in s_styles)
            {
                foreach (MathItalicConvention convention in s_conventions)
                {
                    // The same instance: nothing was copied.
                    Assert.AreSame(text, MathAlphanumerics.MapText(text, script, style, convention), $"{script} {style}");
                }
            }
        }

        // A run that mixes plain and stored letters changes only the plain ones: plain a and c become bold, the stored italic b stays.
        Assert.AreEqual("\U0001D41A\U0001D44F\U0001D41C", MathAlphanumerics.MapText("a\U0001D44Fc", MathScript.Roman, MathStyle.Bold));
        Assert.AreEqual("\U0001D44E\U0001D41B\U0001D450", MathAlphanumerics.MapText("a\U0001D41Bc", null, null));
        Assert.AreEqual("\u210E", MathAlphanumerics.MapText("\u210E", MathScript.Roman, MathStyle.Bold));
        Assert.AreEqual("\u211D\u211D", MathAlphanumerics.MapText("\u211D\u211D", MathScript.DoubleStruck, null));
    }

    [TestMethod]
    [Requirement("FR-MTH-184")]
    public void MapText_TextWithoutLetters_IsReturnedAsIs_AndLoneSurrogatesAreKept()
    {
        const string Plain = "1 + 2 = 3";
        Assert.AreSame(Plain, MathAlphanumerics.MapText(Plain, null, null));
        Assert.AreSame(string.Empty, MathAlphanumerics.MapText(string.Empty, MathScript.Script, MathStyle.Bold));
        Assert.AreEqual("\uD835", MathAlphanumerics.MapText("\uD835", MathScript.Roman, MathStyle.Bold));
        Assert.AreEqual("\U0001D41A\uD835\U0001D41B", MathAlphanumerics.MapText("a\uD835b", MathScript.Roman, MathStyle.Bold));
        Assert.AreEqual("\U0001D5BA \U0001D7E3", MathAlphanumerics.MapText("a 1", MathScript.SansSerif, MathStyle.Plain));
        Assert.ThrowsExactly<ArgumentNullException>(() => MathAlphanumerics.MapText(null!, null, null));
    }

    private readonly record struct Hole(int Reserved, int Letterlike, string Alphabet, int Base);

    /// <summary>The block as <c>UnicodeData.txt</c> describes it.</summary>
    private sealed class Oracle
    {
        // The words that start the names of the alphabets, longest first (a name starts with MATHEMATICAL and then these).
        private static readonly string[] s_prefixes =
        [
            "SANS-SERIF BOLD ITALIC ",
            "SANS-SERIF BOLD ",
            "SANS-SERIF ITALIC ",
            "SANS-SERIF ",
            "BOLD ITALIC ",
            "BOLD SCRIPT ",
            "BOLD FRAKTUR ",
            "BOLD ",
            "ITALIC ",
            "SCRIPT ",
            "FRAKTUR ",
            "DOUBLE-STRUCK ",
            "MONOSPACE ",
        ];

        private Oracle()
        {
        }

        /// <summary>Gets the assigned code points of the block.</summary>
        public HashSet<int> Assigned { get; } = [];

        /// <summary>Gets the character of an alphabet (by the words of its name) for a base character, the Letterlike Symbols included.</summary>
        public Dictionary<(string Alphabet, int Base), int> Forward { get; } = [];

        /// <summary>Gets the alphabet and base character of every character of the block and of the Letterlike Symbols that stand for its holes.</summary>
        public Dictionary<int, (string Alphabet, int Base)> Reverse { get; } = [];

        /// <summary>Gets the names of the characters of <see cref="Forward"/>.</summary>
        public Dictionary<(string Alphabet, int Base), string> Names { get; } = [];

        /// <summary>Gets the holes.</summary>
        public List<Hole> Holes { get; } = [];

        public static Oracle Load()
        {
            string path = FindUnicodeData();
            var oracle = new Oracle();
            var letterlike = new List<(int CodePoint, string Name, int Base)>();
            foreach (string line in File.ReadLines(path))
            {
                int semicolon = line.IndexOf(';', StringComparison.Ordinal);
                int codePoint = int.Parse(line.AsSpan(0, semicolon), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                if (codePoint is not (>= 0x1D400 and <= 0x1D7FF) and not (>= 0x2100 and <= 0x214F))
                {
                    continue;
                }

                if (codePoint >= 0x1D400)
                {
                    _ = oracle.Assigned.Add(codePoint);
                }

                string[] fields = line.Split(';');
                string name = fields[1];
                string decomposition = fields[5];
                if (!decomposition.StartsWith("<font> ", StringComparison.Ordinal))
                {
                    continue;
                }

                int baseCodePoint = int.Parse(decomposition.AsSpan(7), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                if (codePoint >= 0x1D400)
                {
                    oracle.AddBlock(codePoint, name, baseCodePoint);
                }
                else
                {
                    letterlike.Add((codePoint, name, baseCodePoint));
                }
            }

            oracle.AddLetterlike(letterlike);
            return oracle;
        }

        // The character an alphabet has for a base character after the rules of the Mathematical Alphanumeric Symbols are applied
        // (chapter 19 section 6.6.3): the answer of Map worked out from the database.
        public int Expected(int baseCodePoint, MathScript? script, MathStyle? style, MathItalicConvention convention)
        {
            MathScript effectiveScript = script is null or MathScript.Unknown ? MathScript.Roman : script.Value;
            MathStyle? declared = style is null or MathStyle.Unknown ? null : style;
            string? row;
            if (declared is null && effectiveScript == MathScript.Roman)
            {
                row = IsItalicByDefault(baseCodePoint, convention) ? "ITALIC" : null;
            }
            else
            {
                row = RowOf(effectiveScript, declared ?? MathStyle.Plain);
            }

            if (row is null)
            {
                return baseCodePoint;
            }

            if (Forward.TryGetValue((row, baseCodePoint), out int mapped))
            {
                return mapped;
            }

            // There are no italic digits: bold italic uses bold, sans-serif italic sans-serif, sans-serif bold italic sans-serif bold.
            string? digits = row switch
            {
                "BOLD ITALIC" => "BOLD",
                "SANS-SERIF ITALIC" => "SANS-SERIF",
                "SANS-SERIF BOLD ITALIC" => "SANS-SERIF BOLD",
                _ => null,
            };
            return baseCodePoint is >= '0' and <= '9' && digits is not null && Forward.TryGetValue((digits, baseCodePoint), out mapped) ? mapped : baseCodePoint;
        }

        private static string? RowOf(MathScript script, MathStyle style)
        {
            bool bold = style is MathStyle.Bold or MathStyle.BoldItalic;
            bool italic = style is MathStyle.Italic or MathStyle.BoldItalic;
            return script switch
            {
                MathScript.Script => bold ? "BOLD SCRIPT" : "SCRIPT",
                MathScript.Fraktur => bold ? "BOLD FRAKTUR" : "FRAKTUR",
                MathScript.DoubleStruck => "DOUBLE-STRUCK",
                MathScript.Monospace => "MONOSPACE",
                MathScript.SansSerif => (bold, italic) switch
                {
                    (true, true) => "SANS-SERIF BOLD ITALIC",
                    (true, false) => "SANS-SERIF BOLD",
                    (false, true) => "SANS-SERIF ITALIC",
                    _ => "SANS-SERIF",
                },
                _ => (bold, italic) switch
                {
                    (true, true) => "BOLD ITALIC",
                    (true, false) => "BOLD",
                    (false, true) => "ITALIC",
                    _ => null,
                },
            };
        }

        // Without m:sty a letter is italic when the italic alphabet has it and its name calls it a small letter or a symbol letter; a capital
        // is italic when it is Latin, or Greek under ISO. Digits, the nabla and the partial differential are not letters.
        private bool IsItalicByDefault(int baseCodePoint, MathItalicConvention convention)
        {
            if (!Names.TryGetValue(("ITALIC", baseCodePoint), out string? name))
            {
                return false;
            }

            if (name.Contains(" DIGIT", StringComparison.Ordinal) || name.Contains("NABLA", StringComparison.Ordinal) || name.Contains("PARTIAL DIFFERENTIAL", StringComparison.Ordinal))
            {
                return false;
            }

            return !name.Contains("CAPITAL ", StringComparison.Ordinal) || baseCodePoint < 0x80 || convention == MathItalicConvention.Iso;
        }

        private static string FindUnicodeData()
        {
            for (string? directory = AppContext.BaseDirectory; directory is not null; directory = Path.GetDirectoryName(directory))
            {
                string unicode = Path.Combine(directory, "eng", "unicode");
                if (Directory.Exists(unicode))
                {
                    string[] files = Directory.GetFiles(unicode, "UnicodeData.txt", SearchOption.AllDirectories);
                    if (files.Length > 0)
                    {
                        return files.Order(StringComparer.Ordinal).Last();
                    }
                }
            }

            Assert.Inconclusive("eng/unicode/<version>/UnicodeData.txt of the repository was not found above the test directory.");
            return string.Empty;
        }

        private static string GetAlphabet(string name)
        {
            const string Mathematical = "MATHEMATICAL ";
            Assert.IsTrue(name.StartsWith(Mathematical, StringComparison.Ordinal), name);
            string rest = name[Mathematical.Length..];
            foreach (string prefix in s_prefixes)
            {
                if (rest.StartsWith(prefix, StringComparison.Ordinal))
                {
                    return prefix.TrimEnd();
                }
            }

            Assert.Fail("The alphabet of " + name + " is not known.");
            return string.Empty;
        }

        private void AddBlock(int codePoint, string name, int baseCodePoint)
        {
            string alphabet = GetAlphabet(name);
            Forward.Add((alphabet, baseCodePoint), codePoint);
            Names.Add((alphabet, baseCodePoint), name);
            Reverse.Add(codePoint, (alphabet, baseCodePoint));
        }

        // A Letterlike Symbol that is the script, black-letter, double-struck or Planck form of an ASCII letter stands for the reserved
        // code point of that letter in its alphabet; the ones whose code point in the block is assigned are duplicates, which do not map.
        private void AddLetterlike(List<(int CodePoint, string Name, int Base)> characters)
        {
            foreach ((int codePoint, string name, int baseCodePoint) in characters)
            {
                if (baseCodePoint is not (>= 'A' and <= 'Z') and not (>= 'a' and <= 'z'))
                {
                    continue;
                }

                string? alphabet = name switch
                {
                    "PLANCK CONSTANT" => "ITALIC",
                    _ when name.StartsWith("SCRIPT ", StringComparison.Ordinal) => "SCRIPT",
                    _ when name.StartsWith("BLACK-LETTER ", StringComparison.Ordinal) => "FRAKTUR",
                    _ when name.StartsWith("DOUBLE-STRUCK ", StringComparison.Ordinal) => "DOUBLE-STRUCK",
                    _ => null,
                };
                if (alphabet is null)
                {
                    continue;
                }

                // The place of the letter in its alphabet: the alphabet starts at its capital A, which no hole takes.
                int first = Forward[(alphabet, 'A')];
                int reserved = first + (baseCodePoint <= 'Z' ? baseCodePoint - 'A' : 26 + (baseCodePoint - 'a'));
                if (Assigned.Contains(reserved))
                {
                    continue;
                }

                Holes.Add(new Hole(reserved, codePoint, alphabet, baseCodePoint));
                Forward.Add((alphabet, baseCodePoint), codePoint);
                Names.Add((alphabet, baseCodePoint), name);
                Reverse.Add(codePoint, (alphabet, baseCodePoint));
            }
        }
    }
}
