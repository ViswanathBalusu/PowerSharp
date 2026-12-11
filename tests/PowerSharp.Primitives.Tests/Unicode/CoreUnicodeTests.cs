// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Unicode;

/// <summary>
/// Tests of the core Unicode subset (T12.07.03, FR-LYT-100, FR-LYT-101): 1,000 sampled code points against the expected values
/// that tools/UnicodeGen reads from the parsed UCD (CoreUnicodeSample.g.cs; regenerate it with
/// <c>dotnet run tools/UnicodeGen/UnicodeGen.cs -- generate</c>), the font slot classifier of chapter 12 section 6.4.2 and the
/// argument checks. The compiled tries are compared with the UCD for every code point by tests/PowerSharp.Tools.Tests
/// (TrieBuilderTests).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CoreUnicodeTests
{
    private const FontSlot Latin = FontSlot.Latin;
    private const FontSlot EastAsian = FontSlot.EastAsian;
    private const FontSlot Complex = FontSlot.ComplexScript;

    [TestMethod]
    [Requirement("FR-LYT-101")]
    public void UnicodeVersion_IsTheVersionOfThePinnedUcd()
    {
        Assert.AreEqual(new Version(17, 0, 0), CoreUnicode.UnicodeVersion);
        Assert.AreEqual(CoreUnicodeSample.UnicodeVersion, CoreUnicode.UnicodeVersion.ToString(3));
    }

    [TestMethod]
    [Requirement("FR-LYT-100")]
    public void Sample_Has1000DistinctAscendingCodePoints()
    {
        Assert.HasCount(1000, CoreUnicodeSample.Rows);
        for (int i = 1; i < CoreUnicodeSample.Rows.Count; i++)
        {
            Assert.IsGreaterThan(CoreUnicodeSample.Rows[i - 1].CodePoint, CoreUnicodeSample.Rows[i].CodePoint);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    public void GetGeneralCategory_SampledCodePoints_MatchTheUcd()
    {
        List<string> mismatches = [.. CoreUnicodeSample.Rows
            .Where(r => CoreUnicode.GetGeneralCategory(r.CodePoint).ToString() != r.GeneralCategory)
            .Select(r => Describe(r.CodePoint, CoreUnicode.GetGeneralCategory(r.CodePoint).ToString(), r.GeneralCategory))];

        Assert.IsEmpty(mismatches, string.Join("; ", mismatches.Take(10)));
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    public void GetScript_SampledCodePoints_MatchTheUcd()
    {
        List<string> mismatches = [.. CoreUnicodeSample.Rows
            .Where(r => CoreUnicode.GetScript(r.CodePoint).ToString() != r.Script)
            .Select(r => Describe(r.CodePoint, CoreUnicode.GetScript(r.CodePoint).ToString(), r.Script))];

        Assert.IsEmpty(mismatches, string.Join("; ", mismatches.Take(10)));
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    public void GetEastAsianWidth_SampledCodePoints_MatchTheUcd()
    {
        List<string> mismatches = [.. CoreUnicodeSample.Rows
            .Where(r => CoreUnicode.GetEastAsianWidth(r.CodePoint).ToString() != r.EastAsianWidth)
            .Select(r => Describe(r.CodePoint, CoreUnicode.GetEastAsianWidth(r.CodePoint).ToString(), r.EastAsianWidth))];

        Assert.IsEmpty(mismatches, string.Join("; ", mismatches.Take(10)));
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    public void IsDefaultIgnorableCodePoint_SampledCodePoints_MatchTheUcd()
    {
        List<string> mismatches = [.. CoreUnicodeSample.Rows
            .Where(r => CoreUnicode.IsDefaultIgnorableCodePoint(r.CodePoint) != r.DefaultIgnorable)
            .Select(r => Describe(r.CodePoint, CoreUnicode.IsDefaultIgnorableCodePoint(r.CodePoint).ToString(), r.DefaultIgnorable.ToString()))];

        Assert.IsEmpty(mismatches, string.Join("; ", mismatches.Take(10)));
        Assert.IsTrue(CoreUnicodeSample.Rows.Any(r => r.DefaultIgnorable), "the sample has default ignorable code points");
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    public void GetStrongFontSlot_SampledCodePoints_MatchTheDerivedSlotClass()
    {
        List<string> mismatches = [];
        foreach (CoreUnicodeSampleRow row in CoreUnicodeSample.Rows)
        {
            string actual = CoreUnicode.GetStrongFontSlot(row.CodePoint)?.ToString() ?? "Neutral";
            if (actual != row.FontSlotClass)
            {
                mismatches.Add(Describe(row.CodePoint, actual, row.FontSlotClass));
            }
        }

        Assert.IsEmpty(mismatches, string.Join("; ", mismatches.Take(10)));
        Assert.AreEqual(4, CoreUnicodeSample.Rows.Select(r => r.FontSlotClass).Distinct().Count(), "the sample has every slot class");
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    public void Lookups_KnownCodePoints_HaveTheirProperties()
    {
        Assert.AreEqual(UnicodeGeneralCategory.UppercaseLetter, CoreUnicode.GetGeneralCategory('A'));
        Assert.AreEqual(UnicodeScript.Latin, CoreUnicode.GetScript('A'));
        Assert.AreEqual(UnicodeEastAsianWidth.Narrow, CoreUnicode.GetEastAsianWidth('A'));
        Assert.AreEqual(UnicodeScript.Han, CoreUnicode.GetScript(0x4E00));
        Assert.AreEqual(UnicodeEastAsianWidth.Wide, CoreUnicode.GetEastAsianWidth(0x4E00));
        Assert.AreEqual(UnicodeScript.Hebrew, CoreUnicode.GetScript(0x05D0));
        Assert.AreEqual(UnicodeGeneralCategory.DecimalNumber, CoreUnicode.GetGeneralCategory('7'));
        Assert.AreEqual(UnicodeScript.Common, CoreUnicode.GetScript('7'));
        Assert.AreEqual(UnicodeScript.Inherited, CoreUnicode.GetScript(0x0301));
        Assert.AreEqual(UnicodeGeneralCategory.NonspacingMark, CoreUnicode.GetGeneralCategory(0x0301));
        Assert.AreEqual(UnicodeEastAsianWidth.Ambiguous, CoreUnicode.GetEastAsianWidth(0x201C));
        Assert.AreEqual(UnicodeEastAsianWidth.Fullwidth, CoreUnicode.GetEastAsianWidth(0xFF01));
        Assert.AreEqual(UnicodeEastAsianWidth.Halfwidth, CoreUnicode.GetEastAsianWidth(0xFF71));
        Assert.AreEqual(UnicodeGeneralCategory.Unassigned, CoreUnicode.GetGeneralCategory(0x50000));
        Assert.AreEqual(UnicodeScript.Unknown, CoreUnicode.GetScript(0x50000));
        Assert.AreEqual(UnicodeGeneralCategory.Surrogate, CoreUnicode.GetGeneralCategory(0xD800));
        Assert.AreEqual(UnicodeGeneralCategory.PrivateUse, CoreUnicode.GetGeneralCategory(0xF020));
        Assert.IsTrue(CoreUnicode.IsDefaultIgnorableCodePoint(0x200B));
        Assert.IsTrue(CoreUnicode.IsDefaultIgnorableCodePoint(0xFE0F));
        Assert.IsTrue(CoreUnicode.IsDefaultIgnorableCodePoint(0x00AD));
        Assert.IsFalse(CoreUnicode.IsDefaultIgnorableCodePoint('A'));
        Assert.IsFalse(CoreUnicode.IsDefaultIgnorableCodePoint(0x0020));
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    [DataRow(-1)]
    [DataRow(0x110000)]
    [DataRow(int.MaxValue)]
    [DataRow(int.MinValue)]
    public void Lookups_NotACodePoint_Throw(int codePoint)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CoreUnicode.GetGeneralCategory(codePoint));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CoreUnicode.GetScript(codePoint));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CoreUnicode.GetEastAsianWidth(codePoint));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CoreUnicode.IsDefaultIgnorableCodePoint(codePoint));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CoreUnicode.GetStrongFontSlot(codePoint));
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    public void Lookups_FirstAndLastCodePoint_Work()
    {
        Assert.AreEqual(UnicodeGeneralCategory.Control, CoreUnicode.GetGeneralCategory(0));
        Assert.AreEqual(UnicodeGeneralCategory.Unassigned, CoreUnicode.GetGeneralCategory(0x10FFFF));
        Assert.AreEqual(UnicodeScript.Unknown, CoreUnicode.GetScript(0x10FFFF));
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    [DataRow("ja", EastAsian)]
    [DataRow("ja-JP", EastAsian)]
    [DataRow("JA-jp", EastAsian)]
    [DataRow("zh-Hant-TW", EastAsian)]
    [DataRow("zh_CN", EastAsian)]
    [DataRow("ko", EastAsian)]
    [DataRow("ar-SA", Complex)]
    [DataRow("he-IL", Complex)]
    [DataRow("fa", Complex)]
    [DataRow("ur", Complex)]
    [DataRow("ps", Complex)]
    [DataRow("yi", Complex)]
    [DataRow("syr", Complex)]
    [DataRow("dv", Complex)]
    [DataRow("th-TH", Complex)]
    [DataRow("lo", Complex)]
    [DataRow("km", Complex)]
    [DataRow("my", Complex)]
    [DataRow("bo", Complex)]
    [DataRow("hi-IN", Complex)]
    [DataRow("mr", Complex)]
    [DataRow("ne", Complex)]
    [DataRow("sa", Complex)]
    [DataRow("bn", Complex)]
    [DataRow("as", Complex)]
    [DataRow("pa", Complex)]
    [DataRow("gu", Complex)]
    [DataRow("or", Complex)]
    [DataRow("ta", Complex)]
    [DataRow("te", Complex)]
    [DataRow("kn", Complex)]
    [DataRow("ml", Complex)]
    [DataRow("si", Complex)]
    [DataRow("en-US", Latin)]
    [DataRow("de", Latin)]
    [DataRow("vi", Latin)]
    [DataRow("fil", Latin)]
    [DataRow("x", Latin)]
    [DataRow("jav", Latin)]
    [DataRow("", Latin)]
    [DataRow(null, Latin)]
    public void GetLanguageFontSlot_UsesThePrimaryLanguageSubtag(string? tag, FontSlot expected)
    {
        Assert.AreEqual(expected, CoreUnicode.GetLanguageFontSlot(tag));
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    public void ClassifyFontSlots_PrivateUseSymbolRange_IsSymbolOnlyWithASymbolFont()
    {
        Assert.AreEqual("SSS", Classify("", hasSymbolFont: true));
        Assert.AreEqual("LLL", Classify("", hasSymbolFont: false));
        Assert.AreEqual("LL", Classify("", hasSymbolFont: true), "outside U+F000..U+F0FF a private-use character has no script and follows the run");
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    public void ClassifyFontSlots_SymbolCharacters_DoNotDecideTheSlotOfTheirNeighbours()
    {
        // The space follows the Arabic letter, not the symbol character.
        Assert.AreEqual("CSC", Classify("ا ", hasSymbolFont: true));

        // Without a symbol font U+F020 is a Latin character by rule 1; the space before the Arabic letter takes the Arabic slot.
        Assert.AreEqual("LCC", Classify(" ا", hasSymbolFont: false));
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    public void ClassifyFontSlots_EastAsianScripts_UseTheEastAsianSlot()
    {
        // Han, Hiragana, Katakana, Hangul, Bopomofo, Yi.
        Assert.AreEqual("EEEEEE", Classify("一あア가ㄅꀀ"));
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    public void ClassifyFontSlots_CommonCharactersOfTheCjkBlocks_UseTheEastAsianSlotNextToLatinText()
    {
        // U+3001 CJK Symbols and Punctuation, U+FF01 Halfwidth and Fullwidth Forms, U+3220 Enclosed CJK Letters and Months,
        // U+3358 CJK Compatibility, U+FE30 CJK Compatibility Forms, U+FE10 Vertical Forms, U+FE50 Small Form Variants,
        // U+3190 Kanbun, U+31C0 CJK Strokes, U+2FF0 Ideographic Description Characters, U+1F210 Enclosed Ideographic Supplement.
        // (the block Ideographic Symbols and Punctuation has no Common character in Unicode 17.0.)
        foreach (int codePoint in new[] { 0x3001, 0xFF01, 0x3220, 0x3358, 0xFE30, 0xFE10, 0xFE50, 0x3190, 0x31C0, 0x2FF0, 0x1F210 })
        {
            string text = "a" + char.ConvertFromUtf32(codePoint) + "b";
            string expected = codePoint > 0xFFFF ? "LEEL" : "LEL";
            Assert.AreEqual(UnicodeScript.Common, CoreUnicode.GetScript(codePoint), $"U+{codePoint:X4} is a Common character of rule 2");
            Assert.AreEqual(FontSlot.EastAsian, CoreUnicode.GetStrongFontSlot(codePoint), $"U+{codePoint:X4}");
            Assert.AreEqual(expected, Classify(text), $"U+{codePoint:X4}");
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    public void GetStrongFontSlot_CommonCharactersOutsideTheCjkBlocks_AreNeutral()
    {
        Assert.IsNull(CoreUnicode.GetStrongFontSlot(0x0020));
        Assert.IsNull(CoreUnicode.GetStrongFontSlot('7'));
        Assert.IsNull(CoreUnicode.GetStrongFontSlot(0x201C));
        Assert.IsNull(CoreUnicode.GetStrongFontSlot(0x0301));
        Assert.IsNull(CoreUnicode.GetStrongFontSlot(0x50000));
        Assert.IsNull(CoreUnicode.GetStrongFontSlot(0x1F600));
        Assert.IsNull(CoreUnicode.GetStrongFontSlot(0x30FC), "U+30FC is in the Katakana block but is a Common character, and the block is not one of the rule 2 blocks");
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    public void ClassifyFontSlots_ComplexScripts_UseTheComplexScriptSlot()
    {
        // Arabic, Hebrew, Syriac, Thaana, N'Ko, Samaritan, Mandaic, Devanagari, Bengali, Gurmukhi, Gujarati, Oriya, Tamil, Telugu,
        // Kannada, Malayalam, Sinhala, Thai, Lao, Tibetan, Myanmar, Khmer.
        int[] letters =
        [
            0x0627, 0x05D0, 0x0710, 0x0780, 0x07CA, 0x0800, 0x0840, 0x0915, 0x0995, 0x0A15, 0x0A95, 0x0B15, 0x0B95, 0x0C15,
            0x0C95, 0x0D15, 0x0D9A, 0x0E01, 0x0E81, 0x0F40, 0x1000, 0x1780,
        ];
        foreach (int codePoint in letters)
        {
            Assert.AreEqual(FontSlot.ComplexScript, CoreUnicode.GetStrongFontSlot(codePoint), $"U+{codePoint:X4} {CoreUnicode.GetScript(codePoint)}");
        }

        Assert.AreEqual("CCCCC", Classify("مرحبا"));
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    public void ClassifyFontSlots_OtherScripts_UseTheLatinSlot()
    {
        // Latin, Cyrillic, Greek, Armenian, Georgian, Ethiopic, Cherokee.
        Assert.AreEqual("LLLLLLL", Classify("aБαաაሀᎠ"));
        Assert.AreEqual(FontSlot.Latin, CoreUnicode.GetStrongFontSlot('a'));
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    public void ClassifyFontSlots_NeutralCharacters_TakeTheNearestPrecedingStrongSlot()
    {
        Assert.AreEqual("LLLLLL", Classify("abc 12"));
        Assert.AreEqual("CCCCCC", Classify("مر ح 1"));
        Assert.AreEqual("CCCLLLL", Classify("مر abc1"));
        Assert.AreEqual("EELL", Classify("日本ab"));
        Assert.AreEqual("EEEE", Classify("日本.語"));
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    public void ClassifyFontSlots_InheritedMarks_FollowTheirBase()
    {
        Assert.AreEqual("CC", Classify("اً"));
        Assert.AreEqual("LL", Classify("é"));
        Assert.AreEqual("LL", Classify("a️"));
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    public void ClassifyFontSlots_NeutralCharactersBeforeTheFirstStrongOne_TakeTheFollowingStrongSlot()
    {
        Assert.AreEqual("CCC", Classify(" 1ا"));
        Assert.AreEqual("EE", Classify("(日"));
        Assert.AreEqual("LL", Classify("1a"));
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    public void ClassifyFontSlots_RunWithoutStrongCharacters_FollowsTheRunLanguage()
    {
        Assert.AreEqual("LLL", Classify("123"));
        Assert.AreEqual("LLL", Classify("123", language: "en-US"));
        Assert.AreEqual("EEE", Classify("123", language: "ja-JP"));
        Assert.AreEqual("EEE", Classify("123", language: "zh-Hans"));
        Assert.AreEqual("EEE", Classify("123", language: "ko"));
        Assert.AreEqual("CCC", Classify("123", language: "ar-SA"), "digits in an Arabic run");
        Assert.AreEqual("CCC", Classify("1 2", language: "hi"));
        Assert.AreEqual("LLL", Classify("1 2", language: "de"));
        Assert.AreEqual(string.Empty, Classify(string.Empty, language: "ja"));
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    public void ClassifyFontSlots_DigitsNextToStrongCharacters_IgnoreTheRunLanguage()
    {
        Assert.AreEqual("LLLL", Classify("abc1", language: "ar"));
        Assert.AreEqual("CCC", Classify("اب" + "1", language: "en"));
        Assert.AreEqual("LLLL", Classify("ab 1", language: "ja"), "a space and a digit are Narrow: rule 6 does not apply");
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    public void ClassifyFontSlots_AmbiguousAndWideCommonCharactersInEastAsianRuns_UseTheEastAsianSlot()
    {
        // U+201C LEFT DOUBLE QUOTATION MARK: Common, East_Asian_Width Ambiguous.
        Assert.AreEqual("LLL", Classify("a“b"));
        Assert.AreEqual("LEL", Classify("a“b", language: "ja"));
        Assert.AreEqual("LEL", Classify("a“b", language: "zh-CN"));
        Assert.AreEqual("LEL", Classify("a“b", language: "ko-KR"));
        Assert.AreEqual("LEL", Classify("a“b", alternateLanguage: "ja-JP"), "the alternate language counts too");
        Assert.AreEqual("LLL", Classify("a“b", language: "ar"));
        Assert.AreEqual("LLL", Classify("a“b", language: "en-US", alternateLanguage: "de"));
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    public void ClassifyFontSlots_NarrowCommonCharactersInEastAsianRuns_KeepTheNeighbourSlot()
    {
        Assert.AreEqual("LLL", Classify("a b", language: "ja"));
        Assert.AreEqual("EEE", Classify("日 1", language: "ja"));
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    public void ClassifyFontSlots_InheritedAmbiguousCharacters_DoNotUseRule6()
    {
        // U+0301 is Inherited with East_Asian_Width Ambiguous: it stays with its Latin base.
        Assert.AreEqual(UnicodeEastAsianWidth.Ambiguous, CoreUnicode.GetEastAsianWidth(0x0301));
        Assert.AreEqual("LL", Classify("é", language: "ja"));
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    public void ClassifyFontSlots_SurrogatePairs_GetOneSlotForBothUnits()
    {
        // U+20000 is a Han character of plane 2; U+1F600 is an emoji: Common, East_Asian_Width Wide.
        Assert.AreEqual("EEL", Classify("\U00020000a"));
        Assert.AreEqual("LLL", Classify("a\U0001F600"), "an emoji without an East Asian language follows the preceding character");
        Assert.AreEqual("LEE", Classify("a\U0001F600", language: "ja"), "an emoji is a wide Common character: rule 6");
        Assert.AreEqual("LL", Classify("a\uD800"), "a lone high surrogate is one neutral character");
        Assert.AreEqual("LL", Classify("\uDC00a"), "a lone low surrogate before a strong character takes its slot");
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    public void ClassifyFontSlots_MixedRun_ClassifiesEachCharacter()
    {
        // "Hello, " + three Japanese characters + "! " + an Arabic word + " 42"
        Assert.AreEqual("LLLLLLLEEEEECCCCCCCC", Classify("Hello, 日本語! مرحبا 42"));
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    public void ClassifyFontSlots_SlotsSpanLongerThanText_OnlyWritesTheText()
    {
        FontSlot[] slots = [FontSlot.Symbol, FontSlot.Symbol, FontSlot.Symbol, FontSlot.Symbol];

        CoreUnicode.ClassifyFontSlots("ab", slots);

        CollectionAssert.AreEqual(new[] { Latin, Latin, FontSlot.Symbol, FontSlot.Symbol }, slots);
    }

    [TestMethod]
    [Requirement("FR-LYT-101")]
    public void ClassifyFontSlots_SlotsSpanTooShort_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => CoreUnicode.ClassifyFontSlots("abc", new FontSlot[2]));
    }

    private static string Classify(string text, string? language = null, string? alternateLanguage = null, bool hasSymbolFont = false)
    {
        var slots = new FontSlot[text.Length];
        CoreUnicode.ClassifyFontSlots(text, slots, language, alternateLanguage, hasSymbolFont);
        return string.Concat(slots.Select(s => s switch
        {
            FontSlot.Latin => 'L',
            FontSlot.EastAsian => 'E',
            FontSlot.ComplexScript => 'C',
            _ => 'S',
        }));
    }

    private static string Describe(int codePoint, string actual, string expected)
    {
        return string.Create(CultureInfo.InvariantCulture, $"U+{codePoint:X4} is {actual}, not {expected}");
    }
}
