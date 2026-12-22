// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Unicode;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Tests.Fonts;

/// <summary>
/// Font slot classification and the theme script map (T12.02.06, FR-LYT-060, FR-LYT-061, FR-LYT-062, chapter 12 sections 6.4.2 and
/// 6.4.3). The expected slots and codes are worked out from the rules of the chapter and from the scripts of the code points, which the
/// tests name as escapes: U+0628 (Arabic), U+05D0 (Hebrew), U+0905 (Devanagari), U+0E01 (Thai), U+6F22 (Han), U+3042 (Hiragana),
/// U+30AB (Katakana), U+D55C (Hangul), U+3105 (Bopomofo), U+A000 (Yi), U+3001 (ideographic comma, Common, in the block CJK Symbols and
/// Punctuation), U+2018 (left single quotation mark, Common, East_Asian_Width Ambiguous), U+231A (watch, Common, East_Asian_Width Wide).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FontSlotTests
{
    private const FontSlot L = FontSlot.Latin;
    private const FontSlot E = FontSlot.EastAsian;
    private const FontSlot C = FontSlot.ComplexScript;
    private const FontSlot S = FontSlot.Symbol;

    // ------------------------------------------------------------------ rule 1: the symbol range

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Rule1_PrivateUseF000ToF0FF_IsSymbolOnlyWithASymbolTypeface()
    {
        AssertSlots("A\uF0A7B", [L, S, L], hasSymbolFont: true);
        AssertSlots("A\uF0A7B", [L, L, L], hasSymbolFont: false);
        AssertSlots("\uF000\uF0FF", [S, S], hasSymbolFont: true);
        AssertSlots("\uF000\uF0FF", [L, L], hasSymbolFont: false);
        // U+F100 is private use too, but outside the range: a neutral character that takes the slot of its neighbour.
        AssertSlots("\u05D0\uF100", [C, C], hasSymbolFont: true);
    }

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Rule1_ASymbolCharacter_DoesNotBecomeAStrongCharacterForItsNeighbours()
    {
        // The digit after the symbol takes the slot of the preceding strong character (the Arabic letter), not the symbol slot.
        AssertSlots("\u0628\uF0A7" + "1", [C, S, C], hasSymbolFont: true);
    }

    // ------------------------------------------------------------------ rule 2: East Asian

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Rule2_TheEastAsianScripts_AreEastAsian()
    {
        // Han, Hiragana, Katakana, Hangul, Bopomofo and Yi, each between Latin letters.
        foreach ((string character, string name) in new[]
        {
            ("\u6F22", "Han"),
            ("\u3042", "Hiragana"),
            ("\u30AB", "Katakana"),
            ("\uD55C", "Hangul"),
            ("\u3105", "Bopomofo"),
            ("\uA000", "Yi"),
        })
        {
            AssertSlots("a" + character + "b", [L, E, L], message: name);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Rule2_CommonCharactersOfTheCjkBlocks_AreEastAsianWithoutALanguage()
    {
        // U+3001 (CJK Symbols and Punctuation), U+FF01 (Halfwidth and Fullwidth Forms), U+3220 (Enclosed CJK Letters and Months),
        // U+3300 (CJK Compatibility), U+FE30 (CJK Compatibility Forms), U+FE10 (Vertical Forms), U+FE50 (Small Form Variants),
        // U+3190 (Kanbun), U+31C0 (CJK Strokes), U+2FF0 (Ideographic Description Characters), U+1F200 (Enclosed Ideographic Supplement).
        foreach (int codePoint in new[] { 0x3001, 0xFF01, 0x3220, 0x3300, 0xFE30, 0xFE10, 0xFE50, 0x3190, 0x31C0, 0x2FF0, 0x1F200 })
        {
            string text = "a" + char.ConvertFromUtf32(codePoint) + "b";
            FontSlot[] slots = Classify(text);
            Assert.AreEqual(E, slots[1], $"U+{codePoint:X4}");
            Assert.AreEqual(L, slots[0]);
            Assert.AreEqual(L, slots[^1]);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Rule2_AFullwidthLetterOfTheLatinScript_IsNotCommon_SoItIsLatin()
    {
        // U+FF21 FULLWIDTH LATIN CAPITAL LETTER A has the script Latin (rule 4), unlike the fullwidth punctuation of rule 2.
        AssertSlots("\u6F22\uFF21", [E, L]);
    }

    // ------------------------------------------------------------------ rule 3: complex script

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Rule3_TheComplexScripts_AreComplexScript()
    {
        // Arabic, Hebrew, Syriac, Thaana, N'Ko, Samaritan, Mandaic, Devanagari, Bengali, Gurmukhi, Gujarati, Oriya, Tamil, Telugu,
        // Kannada, Malayalam, Sinhala, Thai, Lao, Tibetan, Myanmar, Khmer: one letter of each.
        int[] letters =
        [
            0x0628, 0x05D0, 0x0710, 0x0780, 0x07CA, 0x0800, 0x0840, 0x0905, 0x0985, 0x0A05, 0x0A85, 0x0B05, 0x0B85, 0x0C05,
            0x0C85, 0x0D05, 0x0D85, 0x0E01, 0x0E81, 0x0F40, 0x1000, 0x1780,
        ];
        foreach (int codePoint in letters)
        {
            FontSlot[] slots = Classify("a" + char.ConvertFromUtf32(codePoint) + "b");
            Assert.AreEqual(C, slots[1], $"U+{codePoint:X4}");
            Assert.AreEqual(L, slots[2], $"U+{codePoint:X4}");
        }
    }

    // ------------------------------------------------------------------ rule 4: every other script is Latin

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Rule4_OtherStrongScripts_AreLatin()
    {
        // Latin, Greek, Cyrillic, Armenian, Georgian, Ethiopic and Cherokee letters between Arabic letters.
        foreach (int codePoint in new[] { 0x0061, 0x03B1, 0x0436, 0x0531, 0x10D0, 0x1200, 0x13A0 })
        {
            FontSlot[] slots = Classify("\u0628" + char.ConvertFromUtf32(codePoint) + "\u0628");
            Assert.AreEqual(L, slots[1], $"U+{codePoint:X4}");
        }
    }

    // ------------------------------------------------------------------ rule 5: neutral characters

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Rule5_NeutralCharacters_TakeTheSlotOfTheNearestPrecedingStrongCharacter()
    {
        // Digits, spaces, punctuation and a combining mark follow the character before them.
        AssertSlots("\u0628 12\u0301" + "!", [C, C, C, C, C, C]);
        AssertSlots("a 12 \u6F22 3", [L, L, L, L, L, E, E, E]);
        AssertSlots("\u6F22. a. \u0628, ", [E, E, E, L, L, L, C, C, C]);
    }

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Rule5_NeutralCharactersBeforeTheFirstStrongCharacter_TakeTheFollowingOne()
    {
        AssertSlots("12 \u0628", [C, C, C, C]);
        AssertSlots("  \u6F22a", [E, E, E, L]);
    }

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Rule5_DigitsInAnArabicRun_AreComplexScript()
    {
        // Arabic letters with Western digits, and digits alone in a run whose language is Arabic.
        AssertSlots("\u0628 123 \u0628", [C, C, C, C, C, C, C]);
        AssertSlots("123", [C, C, C], language: "ar");
        AssertSlots("123", [C, C, C], language: "ar-EG");
        AssertSlots("123", [L, L, L], language: "en");
    }

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Rule5_ARunWithoutStrongCharacters_FollowsTheRunLanguage()
    {
        string[] eastAsian = ["ja", "zh", "ko", "ja-JP", "zh-Hant-TW", "KO_kr"];
        string[] complex =
        [
            "ar", "fa", "ur", "ps", "he", "yi", "syr", "dv", "th", "lo", "km", "my", "bo", "hi", "mr", "ne", "sa", "bn", "as", "pa", "gu", "or",
            "ta", "te", "kn", "ml", "si", "AR-SA",
        ];
        string[] latin = ["en", "de-AT", "vi", "tr", "ru", "el", "id", "x", "japanese", "", "a-ja"];
        foreach (string language in eastAsian)
        {
            AssertSlots("(1)", [E, E, E], language: language, message: language);
        }

        foreach (string language in complex)
        {
            AssertSlots("(1)", [C, C, C], language: language, message: language);
        }

        foreach (string language in latin)
        {
            AssertSlots("(1)", [L, L, L], language: language, message: language);
        }

        AssertSlots("(1)", [L, L, L]);
    }

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Rule5_ALoneSurrogate_IsAReplacementCharacterThatTakesOneSlot()
    {
        // U+FFFD is Common, East_Asian_Width Ambiguous: it follows its neighbour and, in a Japanese run, takes the East Asian slot.
        AssertSlots("\u0628\uD800", [C, C]);
        AssertSlots("a\uDC00b", [L, E, L], language: "ja");
    }

    // ------------------------------------------------------------------ rule 6: ambiguous and wide characters in CJK runs

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Rule6_AmbiguousWidthPunctuation_IsEastAsianInAJapaneseChineseOrKoreanRun()
    {
        const string Text = "abc\u2018def";
        foreach (string language in new[] { "ja", "zh-CN", "ko-KR", "zh-Hant" })
        {
            FontSlot[] slots = Classify(Text, language);
            Assert.AreEqual(E, slots[3], language);
            Assert.AreEqual(L, slots[2], language);
            Assert.AreEqual(L, slots[4], language);
        }

        Assert.AreEqual(L, Classify(Text, "en")[3], "Without a CJK language the quotation mark follows the Latin text.");
        Assert.AreEqual(L, Classify(Text)[3]);
    }

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Rule6_TheAlternateLanguage_Counts_AsWellAsTheRunLanguage()
    {
        const string Text = "abc\u2018def";
        Assert.AreEqual(E, Classify(Text, "en-US", "ja")[3]);
        Assert.AreEqual(E, Classify(Text, null, "zh")[3]);
        Assert.AreEqual(L, Classify(Text, "en-US", "de")[3]);
    }

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Rule6_WideCommonCharacters_AreEastAsianInACjkRun()
    {
        // U+231A has East_Asian_Width Wide.
        AssertSlots("a\u231Ab", [L, E, L], language: "ko");
        AssertSlots("a\u231Ab", [L, L, L], language: "en");
        // The ideographic comma is East Asian by rule 2 whatever the language.
        AssertSlots("a\u3001b", [L, E, L], language: "en");
    }

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Rule6_NarrowAndNeutralCharacters_StayWithTheirNeighbours()
    {
        // Digits and ASCII punctuation are East_Asian_Width Narrow or Neutral: Latin next to Latin text even in a Japanese run.
        AssertSlots("a1,b", [L, L, L, L], language: "ja");
    }

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Rule6_ACharacterOfTheRule_TakesItsSlotWithoutBecomingStrongForItsNeighbours()
    {
        // The quotation mark is East Asian (rule 6); the space and the digit after it still follow the letter before it.
        AssertSlots("a\u2018 5", [L, E, L, L], language: "en", alternateLanguage: "ja");
    }

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Classify_SurrogatePairs_GetOneSlotForBothUnits()
    {
        // U+20000 is a Han ideograph (East Asian); U+1F600 is Common and follows the Latin letter before it.
        AssertSlots("a\uD840\uDC00b", [L, E, E, L]);
        AssertSlots("a\uD83D\uDE00", [L, L, L]);
    }

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Classify_ASlotsSpanThatIsTooShort_IsRejected()
    {
        Assert.ThrowsExactly<ArgumentException>(() => FontSlotClassifier.Classify("abc", new FontSlot[2]));
    }

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Classify_EmptyText_NeedsNothing()
    {
        FontSlotClassifier.Classify(string.Empty, []);
    }

    // ------------------------------------------------------------------ itemization by slot and script

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Itemize_CutsAtEverySlotAndScriptChange_AndPartitionsTheText()
    {
        // "Ab " Latin, the two ideographs and the space after them Han, the two Arabic letters, a space and the digits Arabic.
        IReadOnlyList<FontSlotRun> runs = FontSlotClassifier.Itemize("Ab \u6F22\u5B57 \u0639\u0628 12");

        FontSlotRun[] expected =
        [
            new(0, 3, L, UnicodeScript.Latin),
            new(3, 3, E, UnicodeScript.Han),
            new(6, 5, C, UnicodeScript.Arabic),
        ];
        CollectionAssert.AreEqual(expected, runs.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Itemize_ScriptsOfOneSlot_AreSeparateRuns()
    {
        // Han then Hiragana (both East Asian), Latin then Greek then Cyrillic (all Latin slot), Arabic then Hebrew (complex).
        IReadOnlyList<FontSlotRun> runs = FontSlotClassifier.Itemize("\u6F22\u3042" + "a\u03B1\u0436" + "\u0628\u05D0");

        FontSlotRun[] expected =
        [
            new(0, 1, E, UnicodeScript.Han),
            new(1, 1, E, UnicodeScript.Hiragana),
            new(2, 1, L, UnicodeScript.Latin),
            new(3, 1, L, UnicodeScript.Greek),
            new(4, 1, L, UnicodeScript.Cyrillic),
            new(5, 1, C, UnicodeScript.Arabic),
            new(6, 1, C, UnicodeScript.Hebrew),
        ];
        CollectionAssert.AreEqual(expected, runs.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Itemize_NeutralCharactersBeforeTheFirstScript_JoinTheFirstRun()
    {
        CollectionAssert.AreEqual(new FontSlotRun[] { new(0, 6, C, UnicodeScript.Arabic) }, FontSlotClassifier.Itemize("  12 \u0628").ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Itemize_ACharacterMovedByRule6_KeepsTheScriptOfItsNeighbours()
    {
        FontSlotRun[] expected =
        [
            new(0, 1, L, UnicodeScript.Latin),
            new(1, 1, E, UnicodeScript.Latin),
            new(2, 1, L, UnicodeScript.Latin),
        ];
        CollectionAssert.AreEqual(expected, FontSlotClassifier.Itemize("a\u2018b", "ja").ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Itemize_TextWithoutAScript_IsOneCommonRunOfTheLanguageSlot()
    {
        CollectionAssert.AreEqual(new FontSlotRun[] { new(0, 3, C, UnicodeScript.Common) }, FontSlotClassifier.Itemize("1 2", "ar").ToArray());
        CollectionAssert.AreEqual(new FontSlotRun[] { new(0, 3, L, UnicodeScript.Common) }, FontSlotClassifier.Itemize("1 2").ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Itemize_TheSymbolRange_IsASymbolRun_OnlyWithASymbolTypeface()
    {
        FontSlotRun[] withSymbol = [new(0, 1, L, UnicodeScript.Latin), new(1, 1, S, UnicodeScript.Latin), new(2, 1, L, UnicodeScript.Latin)];
        CollectionAssert.AreEqual(withSymbol, FontSlotClassifier.Itemize("a\uF0A7b", hasSymbolFont: true).ToArray());
        CollectionAssert.AreEqual(new FontSlotRun[] { new(0, 3, L, UnicodeScript.Latin) }, FontSlotClassifier.Itemize("a\uF0A7b").ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Itemize_SurrogatePairs_AreNeverCut()
    {
        // U+20000 (Han) between Latin letters: the pair is one run of two units.
        FontSlotRun[] expected = [new(0, 1, L, UnicodeScript.Latin), new(1, 2, E, UnicodeScript.Han), new(3, 1, L, UnicodeScript.Latin)];
        CollectionAssert.AreEqual(expected, FontSlotClassifier.Itemize("a\uD840\uDC00b").ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Itemize_LongText_GivesTheSameRunsAsShortText()
    {
        // 300 units is past the stack buffer of the classifier.
        string text = new string('a', 300) + new string('\u0628', 300) + "\uD840\uDC00";

        FontSlotRun[] expected =
        [
            new(0, 300, L, UnicodeScript.Latin),
            new(300, 300, C, UnicodeScript.Arabic),
            new(600, 2, E, UnicodeScript.Han),
        ];
        CollectionAssert.AreEqual(expected, FontSlotClassifier.Itemize(text).ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-060")]
    public void Itemize_EmptyText_HasNoRuns_AndTheListIsCleared()
    {
        List<FontSlotRun> runs = [new(0, 1, L, UnicodeScript.Latin)];

        FontSlotClassifier.Itemize(string.Empty, runs);

        Assert.IsEmpty(runs);
        Assert.IsEmpty(FontSlotClassifier.Itemize(string.Empty));
        Assert.ThrowsExactly<ArgumentNullException>(() => FontSlotClassifier.Itemize("a", (List<FontSlotRun>)null!));
    }

    // ------------------------------------------------------------------ the theme script map: construction

    [TestMethod]
    [Requirement("FR-LYT-062")]
    public void Map_KeysAreCodesComparedIgnoringCase_AndTheFirstEntryOfACodeWins()
    {
        ThemeScriptMap map = MapOf(("Jpan", "Yu Gothic"), ("jpan", "Second"), (" Arab ", "Arial"), ("Viet", "Times New Roman"));

        Assert.AreEqual(3, map.Count);
        Assert.IsTrue(map.TryGetTypeface("JPAN", out string? typeface));
        Assert.AreEqual("Yu Gothic", typeface);
        Assert.IsTrue(map.TryGetTypeface("arab", out typeface));
        Assert.AreEqual("Arial", typeface);
        Assert.IsTrue(map.TryGetTypeface("viet", out typeface));
        Assert.AreEqual("Times New Roman", typeface);
        Assert.IsFalse(map.TryGetTypeface("Hans", out typeface));
        Assert.IsNull(typeface);
        Assert.IsFalse(map.TryGetTypeface(null, out _));
    }

    [TestMethod]
    [Requirement("FR-LYT-062")]
    public void Map_EntriesThatCannotBeLookedUp_AreLeftOut()
    {
        // Not four ASCII letters, or no typeface.
        ThemeScriptMap map = MapOf(("Jp", "A"), ("Jpan1", "B"), ("Jp1n", "C"), ("", "D"), ("Hans", ""), ("Hant", "  "), ("Hang", "Malgun Gothic"));

        Assert.AreEqual(1, map.Count);
        Assert.IsTrue(map.TryGetTypeface("Hang", out string? typeface));
        Assert.AreEqual("Malgun Gothic", typeface);
        Assert.AreEqual(0, ThemeScriptMap.Empty.Count);
        Assert.ThrowsExactly<ArgumentNullException>(() => new ThemeScriptMap(null!));
    }

    // ------------------------------------------------------------------ the East Asian slot

    [TestMethod]
    [Requirement("FR-LYT-061")]
    public void EastAsian_TheRunLanguageDecidesTheScript()
    {
        foreach ((string language, string expected) in new[]
        {
            ("ja", "Jpan"), ("ja-JP", "Jpan"), ("JA", "Jpan"), ("ko", "Hang"), ("ko-KR", "Hang"),
            ("zh", "Hans"), ("zh-CN", "Hans"), ("zh-SG", "Hans"), ("zh-Hans", "Hans"), ("zh-Hans-CN", "Hans"),
            ("zh-Hant", "Hant"), ("zh-Hant-TW", "Hant"), ("zh-TW", "Hant"), ("zh-HK", "Hant"), ("zh-MO", "Hant"), ("ZH-tw", "Hant"),
            ("zh_TW", "Hant"), ("zh-cmn-Hant", "Hant"), ("zh-yue-HK", "Hant"),
        })
        {
            Assert.AreEqual(expected, ThemeScriptMap.GetEastAsianCode(UnicodeScript.Han, language, null, "Hans"), language);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-061")]
    public void EastAsian_AnExplicitScriptSubtag_WinsOverTheRegion_AndAnExtensionEndsTheTag()
    {
        Assert.AreEqual("Hans", ThemeScriptMap.GetEastAsianCode(null, "zh-Hans-TW", null, "Hant"));
        Assert.AreEqual("Hant", ThemeScriptMap.GetEastAsianCode(null, "zh-Hant-CN", null, "Hans"));
        // After the singleton x nothing counts: the private use subtags "tw" are no region.
        Assert.AreEqual("Hans", ThemeScriptMap.GetEastAsianCode(null, "zh-x-tw", null, "Hant"));
        Assert.AreEqual("Hans", ThemeScriptMap.GetEastAsianCode(null, "zh-u-tw", null, "Hant"));
    }

    [TestMethod]
    [Requirement("FR-LYT-061")]
    public void EastAsian_WithoutACjkRunLanguage_TheAlternateLanguageDecides()
    {
        Assert.AreEqual("Jpan", ThemeScriptMap.GetEastAsianCode(UnicodeScript.Han, "en-US", "ja", "Hans"));
        Assert.AreEqual("Hant", ThemeScriptMap.GetEastAsianCode(UnicodeScript.Han, null, "zh-TW", "Hans"));
        Assert.AreEqual("Hang", ThemeScriptMap.GetEastAsianCode(UnicodeScript.Han, "", "ko", "Hans"));
        // The run language comes first.
        Assert.AreEqual("Jpan", ThemeScriptMap.GetEastAsianCode(UnicodeScript.Han, "ja", "ko", "Hans"));
        // A language that is not CJK is no answer: the alternate language is read, then the script.
        Assert.AreEqual("Hans", ThemeScriptMap.GetEastAsianCode(UnicodeScript.Han, "en", "de", "Hans"));
    }

    [TestMethod]
    [Requirement("FR-LYT-061")]
    public void EastAsian_WithoutALanguage_TheScriptOfTheCharacterDecides()
    {
        Assert.AreEqual("Jpan", ThemeScriptMap.GetEastAsianCode(UnicodeScript.Hiragana, null, null, "Hans"));
        Assert.AreEqual("Jpan", ThemeScriptMap.GetEastAsianCode(UnicodeScript.Katakana, "en", null, "Hans"));
        Assert.AreEqual("Hang", ThemeScriptMap.GetEastAsianCode(UnicodeScript.Hangul, null, null, "Hans"));
        Assert.AreEqual("Hant", ThemeScriptMap.GetEastAsianCode(UnicodeScript.Bopomofo, null, null, "Hans"));
        Assert.AreEqual("Yiii", ThemeScriptMap.GetEastAsianCode(UnicodeScript.Yi, null, null, "Hans"));
        // Han takes the default Han script of the options.
        Assert.AreEqual("Hans", ThemeScriptMap.GetEastAsianCode(UnicodeScript.Han, null, null, "Hans"));
        Assert.AreEqual("Hant", ThemeScriptMap.GetEastAsianCode(UnicodeScript.Han, null, null, "Hant"));
        // Any other script in the East Asian slot (the punctuation of rule 2 or 6 next to Latin text, or no script at all) too.
        Assert.AreEqual("Hant", ThemeScriptMap.GetEastAsianCode(UnicodeScript.Latin, null, null, "Hant"));
        Assert.AreEqual("Hant", ThemeScriptMap.GetEastAsianCode(UnicodeScript.Common, null, null, "Hant"));
        Assert.AreEqual("Hans", ThemeScriptMap.GetEastAsianCode(null, null, null, "Hans"));
    }

    [TestMethod]
    [Requirement("FR-LYT-061")]
    public void EastAsian_ResolveGivesTheEntryOfTheCode_AndNothingWhenThereIsNone()
    {
        ThemeScriptMap map = MapOf(("Jpan", "Jp Font"), ("Hang", "Kr Font"), ("Hans", "Sc Font"), ("Hant", "Tc Font"), ("Yiii", "Yi Font"));

        Assert.AreEqual("Jp Font", map.Resolve(E, UnicodeScript.Han, "ja"));
        Assert.AreEqual("Kr Font", map.Resolve(E, UnicodeScript.Han, "ko-KR"));
        Assert.AreEqual("Tc Font", map.Resolve(E, UnicodeScript.Han, "zh-TW"));
        Assert.AreEqual("Sc Font", map.Resolve(E, UnicodeScript.Han, "zh-CN"));
        Assert.AreEqual("Sc Font", map.Resolve(E, UnicodeScript.Han, null));
        Assert.AreEqual("Tc Font", map.Resolve(E, UnicodeScript.Han, null, defaultHanScript: "Hant"));
        Assert.AreEqual("Jp Font", map.Resolve(E, UnicodeScript.Katakana, "en", alternateLanguage: null));
        Assert.AreEqual("Kr Font", map.Resolve(E, UnicodeScript.Hangul, null));
        Assert.AreEqual("Yi Font", map.Resolve(E, UnicodeScript.Yi, null));
        Assert.AreEqual("Jp Font", map.Resolve(E, UnicodeScript.Han, "en", "ja"));
        Assert.IsNull(ThemeScriptMap.Empty.Resolve(E, UnicodeScript.Han, "ja"));
        Assert.IsNull(MapOf(("Hans", "Sc Font")).Resolve(E, UnicodeScript.Han, "ja"), "The entry for Jpan is missing: the slot default applies.");
    }

    // ------------------------------------------------------------------ the complex-script slot

    [TestMethod]
    [Requirement("FR-LYT-061")]
    public void ComplexScript_TheCodeIsTheIso15924CodeOfTheScript()
    {
        (UnicodeScript Script, string Code)[] scripts =
        [
            (UnicodeScript.Arabic, "Arab"), (UnicodeScript.Hebrew, "Hebr"), (UnicodeScript.Thai, "Thai"), (UnicodeScript.Devanagari, "Deva"),
            (UnicodeScript.Bengali, "Beng"), (UnicodeScript.Gurmukhi, "Guru"), (UnicodeScript.Gujarati, "Gujr"), (UnicodeScript.Oriya, "Orya"),
            (UnicodeScript.Tamil, "Taml"), (UnicodeScript.Telugu, "Telu"), (UnicodeScript.Kannada, "Knda"), (UnicodeScript.Malayalam, "Mlym"),
            (UnicodeScript.Sinhala, "Sinh"), (UnicodeScript.Lao, "Laoo"), (UnicodeScript.Khmer, "Khmr"), (UnicodeScript.Myanmar, "Mymr"),
            (UnicodeScript.Tibetan, "Tibt"), (UnicodeScript.Syriac, "Syrc"), (UnicodeScript.Thaana, "Thaa"), (UnicodeScript.Nko, "Nkoo"),
        ];
        foreach ((UnicodeScript script, string code) in scripts)
        {
            Assert.AreEqual(code, ThemeScriptMap.GetComplexScriptCode(script, "xx"), script.ToString());
            Assert.AreEqual("Cs " + code, MapOf((code, "Cs " + code)).Resolve(C, script, null), script.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-062")]
    public void ComplexScript_UyghurText_UsesTheUighPseudoScript()
    {
        Assert.AreEqual("Uigh", ThemeScriptMap.GetComplexScriptCode(UnicodeScript.Arabic, "ug"));
        Assert.AreEqual("Uigh", ThemeScriptMap.GetComplexScriptCode(UnicodeScript.Arabic, "ug-CN"));
        Assert.AreEqual("Uigh", ThemeScriptMap.GetComplexScriptCode(null, "UG"));
        Assert.AreEqual("Arab", ThemeScriptMap.GetComplexScriptCode(UnicodeScript.Arabic, "ar"));

        ThemeScriptMap map = MapOf(("Arab", "Arab Font"), ("Uigh", "Microsoft Uighur"));
        Assert.AreEqual("Microsoft Uighur", map.Resolve(C, UnicodeScript.Arabic, "ug-CN"));
        Assert.AreEqual("Arab Font", map.Resolve(C, UnicodeScript.Arabic, "ar"));
        Assert.AreEqual("Arab Font", map.Resolve(C, UnicodeScript.Arabic, null));
        Assert.IsNull(MapOf(("Arab", "Arab Font")).Resolve(C, UnicodeScript.Arabic, "ug"), "No Uigh entry: the slot default.");
    }

    [TestMethod]
    [Requirement("FR-LYT-061")]
    public void ComplexScript_WithoutAScriptOfItsOwn_HasNoCode()
    {
        Assert.IsNull(ThemeScriptMap.GetComplexScriptCode(null, "ar"));
        Assert.IsNull(ThemeScriptMap.GetComplexScriptCode(UnicodeScript.Common, "ar"));
        Assert.IsNull(ThemeScriptMap.GetComplexScriptCode(UnicodeScript.Inherited, null));
        Assert.IsNull(ThemeScriptMap.GetComplexScriptCode(UnicodeScript.Unknown, null));
        Assert.IsNull(MapOf(("Arab", "A")).Resolve(C, UnicodeScript.Common, "ar"));
    }

    // ------------------------------------------------------------------ the Latin slot

    [TestMethod]
    [Requirement("FR-LYT-062")]
    public void Latin_VietnameseText_UsesTheVietPseudoScript()
    {
        ThemeScriptMap map = MapOf(("Viet", "Times New Roman"), ("Geor", "Sylfaen"), ("Armn", "Arial Armenian"));

        Assert.AreEqual("Times New Roman", map.Resolve(L, UnicodeScript.Latin, "vi"));
        Assert.AreEqual("Times New Roman", map.Resolve(L, UnicodeScript.Latin, "vi-VN"));
        Assert.AreEqual("Times New Roman", map.Resolve(L, UnicodeScript.Latin, "VI"));
        Assert.AreEqual("Times New Roman", map.Resolve(L, null, "vi"));
        Assert.IsNull(map.Resolve(L, UnicodeScript.Latin, "en"), "No entry for Latn: the Latin typeface of the collection.");
        Assert.IsNull(map.Resolve(L, UnicodeScript.Latin, null));
    }

    [TestMethod]
    [Requirement("FR-LYT-062")]
    public void Latin_OtherScripts_UseTheirOwnEntryWhenThereIsOne()
    {
        ThemeScriptMap map = MapOf(("Geor", "Sylfaen"), ("Armn", "Arial Armenian"), ("Ethi", "Nyala"), ("Cher", "Plantagenet Cherokee"));

        Assert.AreEqual("Sylfaen", map.Resolve(L, UnicodeScript.Georgian, "ka"));
        Assert.AreEqual("Arial Armenian", map.Resolve(L, UnicodeScript.Armenian, null));
        Assert.AreEqual("Nyala", map.Resolve(L, UnicodeScript.Ethiopic, "am"));
        Assert.AreEqual("Plantagenet Cherokee", map.Resolve(L, UnicodeScript.Cherokee, null));
        Assert.IsNull(map.Resolve(L, UnicodeScript.Greek, "el"), "Greek has no entry.");
        Assert.IsNull(map.Resolve(L, UnicodeScript.Common, null));
    }

    [TestMethod]
    [Requirement("FR-LYT-062")]
    public void Latin_VietnameseWithoutAVietEntry_FallsBackToTheEntryOfTheScript()
    {
        // The chapter does not say what a Vietnamese run does when the collection has no Viet entry; the map goes on to the script.
        ThemeScriptMap map = MapOf(("Latn", "Latn Font"));

        Assert.AreEqual("Latn Font", map.Resolve(L, UnicodeScript.Latin, "vi"));
    }

    [TestMethod]
    [Requirement("FR-LYT-061")]
    public void SymbolSlot_HasNoScriptFonts()
    {
        Assert.IsNull(MapOf(("Latn", "A"), ("Hans", "B"), ("Arab", "C")).Resolve(S, UnicodeScript.Latin, "en"));
    }

    // ------------------------------------------------------------------ classification and the map together

    [TestMethod]
    [Requirement("FR-LYT-061")]
    public void Itemize_ThenResolve_GivesEveryRunItsThemeTypeface()
    {
        // A theme with the script fonts of the Office themes (ASCII names stand for the real typeface names).
        ThemeScriptMap map = MapOf(
            ("Jpan", "Yu Gothic"), ("Hang", "Malgun Gothic"), ("Hans", "SimSun"), ("Hant", "PMingLiU"), ("Arab", "Arial"), ("Hebr", "Arial Hebrew"),
            ("Thai", "Tahoma"), ("Viet", "Times New Roman"), ("Uigh", "Microsoft Uighur"));
        const string Text = "Ab \u6F22\u5B57 \u0639\u0628 12 \u05D0 \u0E01";

        string[] typefaces = [.. FontSlotClassifier.Itemize(Text, "ja-JP").Select(r => map.Resolve(r.Slot, r.Script, "ja-JP") ?? "(slot default)")];

        // Five runs: the Latin letters (no entry), the ideographs (Han in a Japanese run is Jpan), the Arabic letters with their space and
        // digits, the Hebrew letter and the Thai letter.
        string[] expected = ["(slot default)", "Yu Gothic", "Arial", "Arial Hebrew", "Tahoma"];
        CollectionAssert.AreEqual(expected, typefaces);

        // The same text in a Traditional Chinese run, and with Vietnamese and Uyghur languages.
        string[] traditional = [.. FontSlotClassifier.Itemize("\u6F22\u5B57", "zh-TW").Select(r => map.Resolve(r.Slot, r.Script, "zh-TW") ?? "(slot default)")];
        string[] expectedTraditional = ["PMingLiU"];
        CollectionAssert.AreEqual(expectedTraditional, traditional);
        Assert.AreEqual("Times New Roman", map.Resolve(L, UnicodeScript.Latin, "vi"));
        Assert.AreEqual("Microsoft Uighur", map.Resolve(C, UnicodeScript.Arabic, "ug"));
    }

    // ------------------------------------------------------------------ helpers

    private static ThemeScriptMap MapOf(params (string Script, string Typeface)[] entries)
    {
        return new ThemeScriptMap(entries.Select(static e => new KeyValuePair<string, string>(e.Script, e.Typeface)));
    }

    private static FontSlot[] Classify(string text, string? language = null, string? alternateLanguage = null, bool hasSymbolFont = false)
    {
        var slots = new FontSlot[text.Length];
        FontSlotClassifier.Classify(text, slots, language, alternateLanguage, hasSymbolFont);
        return slots;
    }

    private static void AssertSlots(
        string text,
        FontSlot[] expected,
        string? language = null,
        string? alternateLanguage = null,
        bool hasSymbolFont = false,
        string message = "")
    {
        CollectionAssert.AreEqual(expected, Classify(text, language, alternateLanguage, hasSymbolFont), message);
    }

    [TestMethod]
    public void ScriptMaps_WithTheSameEntriesAreEqual()
    {
        KeyValuePair<string, string> japanese = new("Jpan", "One");
        KeyValuePair<string, string> korean = new("Hang", "Two");
        var map = new ThemeScriptMap([japanese, korean]);
        var same = new ThemeScriptMap([korean, new("JPAN", "One"), new("Hang", "Later")]);

        Assert.AreEqual(map, same);
        Assert.AreEqual(map.GetHashCode(), same.GetHashCode());
        Assert.AreNotEqual(map, new ThemeScriptMap([japanese]));
        Assert.AreNotEqual(map, new ThemeScriptMap([japanese, new("Hang", "two")]));
    }
}
