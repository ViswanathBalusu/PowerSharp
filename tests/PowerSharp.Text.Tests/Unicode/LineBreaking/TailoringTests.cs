// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Testing;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Tests.Unicode.LineBreaking;

/// <summary>
/// The PowerPoint line-breaking tailorings of chapter 12 section 6.9 (T12.03.05, FR-LYT-107) with Japanese, Chinese, Korean and
/// Latin samples: the CJ mode, the kinsoku sets (CL and OP by language, with a custom entry), <c>eaLnBrk</c>, <c>latinLnBrk</c>,
/// the hanging-punctuation candidates and the special characters of section 6.9.5; and that a tailoring that changes nothing
/// still passes <c>LineBreakTest.txt</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-107")]
public sealed class TailoringTests
{
    private static readonly LineBreakTailoring s_eastAsianOffLatinOn = new(false, true, null, ConditionalJapaneseStarter.Normal);

    public TestContext TestContext { get; set; } = null!;

    // The CJ mode (section 6.9.1).
    [TestMethod]
    [DataRow("あぁ", new[] { 2 }, new[] { 2 }, new[] { 1, 2 }, DisplayName = "hiragana A and small A")]
    [DataRow("カー", new[] { 2 }, new[] { 2 }, new[] { 1, 2 }, DisplayName = "katakana KA and the prolonged sound mark")]
    [DataRow("ッッ", new[] { 2 }, new[] { 2 }, new[] { 1, 2 }, DisplayName = "small tsu twice")]
    public void CjMode_ResolvesConditionalJapaneseStarters(string text, int[] untailored, int[] strict, int[] normal)
    {
        CollectionAssert.AreEqual(untailored, Breaks(text, null));
        CollectionAssert.AreEqual(strict, Breaks(text, Tailoring(true, false, null, ConditionalJapaneseStarter.Strict)));
        CollectionAssert.AreEqual(normal, Breaks(text, Tailoring(true, false, null, ConditionalJapaneseStarter.Normal)));
        CollectionAssert.AreEqual(normal, Breaks(text, LineBreakTailoring.PowerPoint));
    }

    [TestMethod]
    public void PowerPoint_IsTheDocumentedDefault()
    {
        Assert.AreEqual(Tailoring(true, false, null, ConditionalJapaneseStarter.Normal), LineBreakTailoring.PowerPoint);
        Assert.IsTrue(LineBreakTailoring.PowerPoint.EastAsianLineBreak);
        Assert.IsFalse(LineBreakTailoring.PowerPoint.LatinLineBreak);
        Assert.IsNull(LineBreakTailoring.PowerPoint.Kinsoku);
    }

    // eaLnBrk (section 6.9.3).
    [TestMethod]
    [DataRow("日本語のテキスト", new[] { 1, 2, 3, 4, 5, 6, 7, 8 }, new[] { 8 }, DisplayName = "Japanese")]
    [DataRow("日本語abc日本", new[] { 1, 2, 3, 6, 7, 8 }, new[] { 8 }, DisplayName = "Japanese between Latin letters")]
    [DataRow("日本2024年", new[] { 1, 2, 6, 7 }, new[] { 7 }, DisplayName = "Japanese and a number")]
    [DataRow("日本 語 abc", new[] { 1, 3, 5, 8 }, new[] { 3, 5, 8 }, DisplayName = "spaces stay opportunities")]
    [DataRow("你好，世界", new[] { 1, 3, 4, 5 }, new[] { 3, 5 }, DisplayName = "Chinese keeps the break after the comma")]
    [DataRow("안녕하세요 세계", new[] { 1, 2, 3, 4, 6, 7, 8 }, new[] { 1, 2, 3, 4, 6, 7, 8 }, DisplayName = "Korean syllables are not ideographs")]
    [DataRow("abc def", new[] { 4, 7 }, new[] { 4, 7 }, DisplayName = "Latin is not changed")]
    public void EastAsianLineBreak_False_RemovesBreaksBetweenIdeographsAndWords(string text, int[] on, int[] off)
    {
        CollectionAssert.AreEqual(on, Breaks(text, LineBreakTailoring.PowerPoint));
        CollectionAssert.AreEqual(off, Breaks(text, Tailoring(false, false, null, ConditionalJapaneseStarter.Normal)));
    }

    [TestMethod]
    public void EastAsianLineBreak_False_KeepsMandatoryBreaksAndTheEnd()
    {
        (int, bool)[] expected = [(3, true), (4, false)];

        CollectionAssert.AreEqual(expected, Collect("日本\n語", Tailoring(false, false, null, ConditionalJapaneseStarter.Normal)));
    }

    // latinLnBrk (section 6.9.3).
    [TestMethod]
    [DataRow("abc", new[] { 3 }, new[] { 1, 2, 3 }, DisplayName = "a word")]
    [DataRow("ab12 cd", new[] { 5, 7 }, new[] { 1, 2, 3, 5, 6, 7 }, DisplayName = "letters, digits and a space")]
    [DataRow("café", new[] { 5 }, new[] { 1, 2, 3, 5 }, DisplayName = "no break before a combining mark")]
    [DataRow("אבג", new[] { 3 }, new[] { 1, 2, 3 }, DisplayName = "Hebrew letters")]
    [DataRow("a‍b", new[] { 3 }, new[] { 3 }, DisplayName = "no break after a joiner")]
    [DataRow("\U0001F469‍\U0001F469", new[] { 5 }, new[] { 5 }, DisplayName = "an emoji sequence")]
    [DataRow("1️⃣", new[] { 3 }, new[] { 3 }, DisplayName = "a keycap sequence")]
    [DataRow("a؀b", new[] { 3 }, new[] { 1, 3 }, DisplayName = "no break after a prepended character")]
    [DataRow("กำ", new[] { 2 }, new[] { 2 }, DisplayName = "no break before a spacing mark")]
    [DataRow("กข", new[] { 2 }, new[] { 1, 2 }, DisplayName = "Thai letters fall back to clusters")]
    [DataRow("日本", new[] { 1, 2 }, new[] { 1, 2 }, DisplayName = "ideographs are not letters")]
    public void LatinLineBreak_True_AddsBreaksBetweenClusters(string text, int[] off, int[] on)
    {
        CollectionAssert.AreEqual(off, Breaks(text, LineBreakTailoring.PowerPoint));
        CollectionAssert.AreEqual(on, Breaks(text, Tailoring(true, true, null, ConditionalJapaneseStarter.Normal)));
    }

    [TestMethod]
    public void LatinAndEastAsian_Together_AreIndependent()
    {
        // eaLnBrk off and latinLnBrk on: the ideographs stick to the word, the word breaks between its letters.
        AssertBreaks("日本abc", LineBreakTailoring.PowerPoint, 1, 2, 5);
        AssertBreaks("日本abc", s_eastAsianOffLatinOn, 3, 4, 5);
    }

    // Kinsoku (section 6.9.2).
    [TestMethod]
    [DataRow("日本語", "ja-JP", "本", "", new[] { 2, 3 }, DisplayName = "Japanese: not at line start is CL")]
    [DataRow("日本語", "ja", "", "本", new[] { 1, 3 }, DisplayName = "Japanese: not at line end is OP")]
    [DataRow("日本語", "ja", "本", "本", new[] { 3 }, DisplayName = "Japanese: in both lists, no break on either side")]
    [DataRow("你好世界", "zh-Hans", "好", "", new[] { 2, 3, 4 }, DisplayName = "Chinese")]
    [DataRow("안녕하세요", "ko-KR", "하", "", new[] { 1, 3, 4, 5 }, DisplayName = "Korean")]
    [DataRow("ab cd", "en", "", "b", new[] { 5 }, DisplayName = "Latin: OP holds the line start after spaces")]
    [DataRow("a b c", "ja", "  ", "  ", new[] { 2, 5 }, DisplayName = "spaces and glue keep their rules")]
    [DataRow("日\U00020000語", "ja", "\U00020000", "", new[] { 3, 4 }, DisplayName = "a character outside the BMP")]
    [DataRow("日本語", "ja", "", "", new[] { 1, 2, 3 }, DisplayName = "an empty set changes nothing")]
    public void Kinsoku_ReclassesTheListedCharacters(string text, string language, string notAtStart, string notAtEnd, int[] expected)
    {
        LineBreakTailoring tailoring = LineBreakTailoring.PowerPoint with { Kinsoku = new KinsokuSet(language, notAtStart, notAtEnd) };

        CollectionAssert.AreEqual(expected, Breaks(text, tailoring));
    }

    [TestMethod]
    public void Kinsoku_WithoutASet_IsUax14()
    {
        const string Text = "日本語。、";

        CollectionAssert.AreEqual(Breaks(Text, null), Breaks(Text, Tailoring(true, false, null, ConditionalJapaneseStarter.Strict)));
    }

    [TestMethod]
    [DataRow("ja-JP", "ja", true)]
    [DataRow("ja", "ja-JP", true)]
    [DataRow("JA_jp", "ja", true)]
    [DataRow(" ja ", "ja", true)]
    [DataRow("zh-Hans", "zh-Hant", true)]
    [DataRow("zh-Hans", "ja", false)]
    [DataRow("ko", "kok", false)]
    [DataRow("ja", "", false)]
    [DataRow("ja", null, false)]
    [DataRow("", "", false)]
    public void KinsokuSet_AppliesToTheLanguageByItsPrimarySubtag(string setLanguage, string? textLanguage, bool expected)
    {
        Assert.AreEqual(expected, new KinsokuSet(setLanguage, "a", "b").AppliesTo(textLanguage));
    }

    [TestMethod]
    public void KinsokuSet_ComparesByContent_AndIgnoresUnpairedSurrogates()
    {
        var first = new KinsokuSet("ja-JP", "、。", "「");
        var same = new KinsokuSet("JA-jp", "。、、", "「");
        var other = new KinsokuSet("ja-JP", "、", "「");
        var withLoneSurrogate = new KinsokuSet("ja-JP", "\uD800", "");
        var empty = new KinsokuSet("ja-JP", "", "");

        Assert.AreEqual(first, same);
        Assert.AreEqual(first.GetHashCode(), same.GetHashCode());
        Assert.AreNotEqual(first, other);
        Assert.AreEqual(empty, withLoneSurrogate);
        Assert.ThrowsExactly<ArgumentNullException>(() => new KinsokuSet(null!, "", ""));
        Assert.ThrowsExactly<ArgumentNullException>(() => new KinsokuSet("ja", null!, ""));
        Assert.ThrowsExactly<ArgumentNullException>(() => new KinsokuSet("ja", "", null!));
        Assert.AreEqual(LineBreakTailoring.PowerPoint with { Kinsoku = first }, LineBreakTailoring.PowerPoint with { Kinsoku = same });
    }

    // Hanging punctuation (section 6.9.4).
    [TestMethod]
    [DataRow(0x3001)]
    [DataRow(0x3002)]
    [DataRow(0xFF0C)]
    [DataRow(0xFF0E)]
    [DataRow(0x002C)]
    [DataRow(0x002E)]
    public void HangingPunctuation_Candidates_NeverStartALine(int codePoint)
    {
        string text = "日" + char.ConvertFromUtf32(codePoint) + "日";

        Assert.IsTrue(LineBreakTailoring.IsHangingPunctuation(codePoint));
        AssertBreaks(text, LineBreakTailoring.PowerPoint, 2, 3);
    }

    [TestMethod]
    [DataRow(0x3003)]
    [DataRow(0x0021)]
    [DataRow(0xFF01)]
    [DataRow(0x0061)]
    [DataRow(0x300D)]
    [DataRow(0xFF0D)]
    [DataRow(0x10FFFF)]
    public void HangingPunctuation_OtherCharacters_AreNotCandidates(int codePoint)
    {
        Assert.IsFalse(LineBreakTailoring.IsHangingPunctuation(codePoint));
    }

    // The special characters (section 6.9.5) under every tailoring.
    [TestMethod]
    [DataRow("a­b", new[] { 2, 3 }, DisplayName = "soft hyphen breaks after itself")]
    [DataRow("a b", new[] { 3 }, DisplayName = "no-break space")]
    [DataRow("a‑b", new[] { 3 }, DisplayName = "non-breaking hyphen")]
    [DataRow("a b", new[] { 3 }, DisplayName = "narrow no-break space")]
    [DataRow("a⁠b", new[] { 3 }, DisplayName = "word joiner")]
    [DataRow("a​b", new[] { 2, 3 }, DisplayName = "zero width space breaks after itself")]
    [DataRow("a\tb", new[] { 2, 3 }, DisplayName = "tab is followed by an opportunity")]
    [DataRow("日 本", new[] { 3 }, DisplayName = "no-break space between ideographs")]
    [DataRow("日​本", new[] { 2, 3 }, DisplayName = "zero width space between ideographs")]
    [DataRow("日­本", new[] { 2, 3 }, DisplayName = "soft hyphen between ideographs")]
    public void SpecialCharacters_KeepTheirOpportunities_UnderEveryTailoring(string text, int[] expected)
    {
        var kinsoku = new KinsokuSet("ja", " ‑ ⁠​­\t", " ‑ ⁠​­\t");
        LineBreakTailoring[] tailorings =
        [
            LineBreakTailoring.PowerPoint,
            Tailoring(false, false, null, ConditionalJapaneseStarter.Strict),
            Tailoring(true, true, null, ConditionalJapaneseStarter.Normal),
            Tailoring(false, true, null, ConditionalJapaneseStarter.Normal),
            Tailoring(false, true, kinsoku, ConditionalJapaneseStarter.Normal),
        ];

        foreach (LineBreakTailoring tailoring in tailorings)
        {
            CollectionAssert.AreEqual(expected, Breaks(text, tailoring), tailoring.ToString());
        }
    }

    // Conformance and cost.
    [TestMethod]
    [Requirement("FR-LYT-106")]
    public void LineBreakTest_WithATailoringThatChangesNothing_StillPasses()
    {
        string path = Path.Combine(LineBreakConformanceTests.RepositoryRoot(), "eng", "unicode", "17.0.0", "LineBreakTest.txt");
        LineBreakTailoring neutral = Tailoring(true, false, null, ConditionalJapaneseStarter.Strict);
        LineBreakTailoring emptyKinsoku = neutral with { Kinsoku = new KinsokuSet("ja", "", "") };
        int total = 0;
        int passed = 0;
        List<string> failures = [];
        foreach (string line in File.ReadLines(path, Encoding.UTF8))
        {
            int hash = line.IndexOf('#', StringComparison.Ordinal);
            string data = (hash >= 0 ? line[..hash] : line).Trim();
            if (data.Length == 0)
            {
                continue;
            }

            total++;
            (string text, List<int> expected) = LineBreakConformanceTests.ParseCase(data);
            if (Breaks(text, neutral).SequenceEqual(expected) && Breaks(text, emptyKinsoku).SequenceEqual(expected))
            {
                passed++;
            }
            else if (failures.Count < 20)
            {
                failures.Add(line);
            }
        }

        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"LineBreakTest-17.0.0 with a neutral tailoring: {passed} of {total} cases pass."));
        Assert.IsGreaterThan(19000, total);
        Assert.AreEqual(total, passed, string.Join(Environment.NewLine, failures));
    }

    [TestMethod]
    public void Enumeration_WithAFullTailoring_DoesNotAllocate()
    {
        const string Text = "日本語 abc。、 1,234 กำ 你好，世界\r\nxyz­q";
        var kinsoku = new KinsokuSet("ja", "本語", "好");
        LineBreakTailoring tailoring = Tailoring(false, true, kinsoku, ConditionalJapaneseStarter.Normal);
        int count = CountBreaks(Text, tailoring);

        long before = GC.GetAllocatedBytesForCurrentThread();
        int again = CountBreaks(Text, tailoring);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(count, again);
        Assert.AreEqual(0L, allocated);
    }

    private static LineBreakTailoring Tailoring(bool eastAsian, bool latin, KinsokuSet? kinsoku, ConditionalJapaneseStarter mode)
    {
        return new LineBreakTailoring(eastAsian, latin, kinsoku, mode);
    }

    private static void AssertBreaks(string text, LineBreakTailoring? tailoring, params int[] expected)
    {
        CollectionAssert.AreEqual(expected, Breaks(text, tailoring));
    }

    private static int CountBreaks(string text, LineBreakTailoring? tailoring)
    {
        int count = 0;
        var breaks = new LineBreakEnumerator(text, tailoring);
        while (breaks.MoveNext())
        {
            count++;
        }

        return count;
    }

    private static int[] Breaks(string text, LineBreakTailoring? tailoring)
    {
        return [.. Collect(text, tailoring).Select(item => item.Position)];
    }

    private static (int Position, bool Mandatory)[] Collect(string text, LineBreakTailoring? tailoring)
    {
        List<(int, bool)> result = [];
        var breaks = new LineBreakEnumerator(text, tailoring);
        while (breaks.MoveNext())
        {
            result.Add((breaks.Current, breaks.IsMandatory));
        }

        return [.. result];
    }
}
