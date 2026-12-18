// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Testing;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Tests.Unicode.LineBreaking;

/// <summary>
/// The dictionary-based word segmentation of Thai, Lao, Khmer and Myanmar text (T12.08.08, FR-LYT-116): word boundaries of sample
/// sentences with the embedded ICU word lists, the longest match with a look at the next word, the grapheme fallback where no word is
/// known, and the break opportunities that <see cref="LineBreakEnumerator"/> takes from the segmenter.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-116")]
public sealed class DictionarySegmenterTests
{
    // A sentence is the words that a reader of the language sees: the text is their concatenation and the expected boundaries are the
    // running sum of their lengths, so the expected values do not come from the segmenter. Every word is also a word of the pinned ICU
    // list, which the test reads from the source file (compounds such as ประเทศไทย, Thailand, are single entries of the lists).
    private static readonly string[][] s_thai =
    [
        ["ฉัน", "กิน", "ข้าว", "ที่", "บ้าน"],
        ["ประเทศไทย", "มี", "อาหาร", "อร่อย"],
        ["วัน", "นี้", "อากาศ", "ดี", "มาก"],
        ["ภาษา", "ไทย", "เป็น", "ภาษา", "ราชการ"],
    ];

    private static readonly string[][] s_lao =
    [
        ["ຂ້ອຍ", "ກິນເຂົ້າ"],
        ["ພາສາ", "ລາວ"],
        ["ປະເທດ", "ລາວ", "ສວຍງາມ"],
    ];

    private static readonly string[][] s_khmer =
    [
        ["ខ្ញុំ", "ស្រលាញ់", "ប្រទេស", "កម្ពុជា"],
        ["ខ្ញុំ", "ញ៉ាំបាយ"],
        ["ភាសាខ្មែរ"],
    ];

    private static readonly string[][] s_myanmar =
    [
        ["ကျွန်တော်", "ထမင်းစား", "တယ်"],
        ["မြန်မာ", "စာ"],
        ["မြန်မာနိုင်ငံ"],
    ];

    private static readonly int[] s_mixedBoundaries = [3, 6, 10, 19, 26];

    [TestMethod]
    public void Thai_SampleSentences_BreakAtWordBoundaries()
    {
        AssertSentences(s_thai, "thaidict.txt");
    }

    [TestMethod]
    public void Lao_SampleSentences_BreakAtWordBoundaries()
    {
        AssertSentences(s_lao, "laodict.txt");
    }

    [TestMethod]
    public void Khmer_SampleSentences_BreakAtWordBoundaries()
    {
        AssertSentences(s_khmer, "khmerdict.txt");
    }

    [TestMethod]
    public void Myanmar_SampleSentences_BreakAtWordBoundaries()
    {
        AssertSentences(s_myanmar, "burmesedict.txt");
    }

    [TestMethod]
    public void LineBreakEnumerator_WithTheSegmenter_OffersABreakBetweenWords()
    {
        foreach (string[] sentence in s_thai.Concat(s_lao).Concat(s_khmer).Concat(s_myanmar))
        {
            string text = string.Concat(sentence);
            CollectionAssert.AreEqual(new[] { text.Length }, Breaks(text, null), "UAX #14 alone has no break inside " + text);
            CollectionAssert.AreEqual(Ends(sentence), Breaks(text, LineBreakTailoring.PowerPointWithWordSegmentation), text);
        }
    }

    [TestMethod]
    public void LineBreakEnumerator_AddsWordBoundariesToTheOpportunitiesOfTheRules()
    {
        // Latin text, spaces, a Thai sentence (ฉัน กิน ข้าว), a number, an ideograph and a Khmer sentence (ខ្ញុំ ញ៉ាំបាយ).
        const string Text = "Hello ฉันกินข้าว 12 日本 ខ្ញុំញ៉ាំបាយ ok";
        int[] without = Breaks(Text, LineBreakTailoring.PowerPoint);
        int[] with = Breaks(Text, LineBreakTailoring.PowerPointWithWordSegmentation);

        int thai = Text.IndexOf('ฉ');
        int khmer = Text.IndexOf('ខ');
        int[] added = [thai + 3, thai + 6, khmer + 5];
        CollectionAssert.AreEqual(without.Concat(added).Order().ToArray(), with);
        Assert.IsTrue(added.All(index => !without.Contains(index)));
    }

    [TestMethod]
    public void LineBreakEnumerator_KeepsTheOtherTailoringsOfPowerPoint()
    {
        // The segmenter adds to the tailoring: CJ still resolves to ID and ideographs still break.
        LineBreakTailoring segmented = LineBreakTailoring.PowerPointWithWordSegmentation;
        Assert.AreEqual(LineBreakTailoring.PowerPoint, segmented with { WordSegmenter = null });
        Assert.AreSame(DictionarySegmenter.Default, segmented.WordSegmenter);
        CollectionAssert.AreEqual(Breaks("あぁ日本", LineBreakTailoring.PowerPoint), Breaks("あぁ日本", segmented));
    }

    [TestMethod]
    public void LineBreakEnumerator_WithoutASegmenter_StillTreatsThaiAsLetters()
    {
        const string Text = "ฉันกินข้าว";

        CollectionAssert.AreEqual(new[] { Text.Length }, Breaks(Text, LineBreakTailoring.PowerPoint));
        CollectionAssert.AreEqual(new[] { Text.Length }, Breaks(Text, null));
    }

    [TestMethod]
    public void GetBoundaries_ListsTheEndOfEveryWordIncludingTheEndOfEachRun()
    {
        const string Text = "ฉันกินข้าว ok ខ្ញុំញ៉ាំបាយ";

        CollectionAssert.AreEqual(s_mixedBoundaries, DictionarySegmenter.Default.GetBoundaries(Text).ToArray());
        Assert.AreEqual(0, DictionarySegmenter.Default.GetBoundaries(string.Empty).Count);
        Assert.AreEqual(0, DictionarySegmenter.Default.GetBoundaries("plain text 日本語").Count);
    }

    [TestMethod]
    public void LongestMatch_TakesTheLongerWordWhenTheTextAfterItIsAWord()
    {
        // กินข้าว is a word, and so are กิน and ข้าว: the longest match that leaves a word wins.
        var segmenter = new DictionarySegmenter([WordList.FromWords(SegmentationScript.Thai, ["กิน", "ข้าว", "กินข้าว", "ที่"])]);

        AssertBoundaries(segmenter, "กินข้าวที่", 7, 10);
        AssertBoundaries(segmenter, "กินข้าว", 7);
    }

    [TestMethod]
    public void LongestMatch_TakesAShorterWordWhenTheLongerOneLeavesNothingUsable()
    {
        // ตาก is longer than ตา, but ลม after it is no word; กลม after ตา is one.
        var segmenter = new DictionarySegmenter([WordList.FromWords(SegmentationScript.Thai, ["ตา", "ตาก", "กลม"])]);

        AssertBoundaries(segmenter, "ตากลม", 2, 5);
    }

    [TestMethod]
    public void LongestMatch_TakesTheLongestWordWhenNoCandidateLeavesAWord()
    {
        var segmenter = new DictionarySegmenter([WordList.FromWords(SegmentationScript.Thai, ["ตา", "ตาก"])]);

        // After ตาก (or ตา) comes ล, which no word starts with: the longest candidate wins, and ลม falls back to clusters.
        AssertBoundaries(segmenter, "ตากลม", 3, 4, 5);
    }

    [TestMethod]
    public void Fallback_BreaksAfterEachGraphemeClusterWhereNoWordIsKnown()
    {
        var segmenter = new DictionarySegmenter([WordList.FromWords(SegmentationScript.Thai, ["กิน"])]);

        // กิน is a word; ก and ข are single clusters; the vowel sign on a consonant stays with it (ขี is one cluster).
        AssertBoundaries(segmenter, "กินกขกิน", 3, 4, 5, 8);
        AssertBoundaries(segmenter, "กินขีก", 3, 5, 6);
    }

    [TestMethod]
    public void Fallback_KeepsAPrefixedVowelWithItsConsonant()
    {
        var segmenter = new DictionarySegmenter([WordList.FromWords(SegmentationScript.Thai, ["กิน"])]);

        // เกม is unknown: the vowel เ is written before ก but belongs to it, so the break comes after เก, never between เ and ก.
        AssertBoundaries(segmenter, "กินเกม", 3, 5, 6);
        AssertBoundaries(segmenter, "เเก", 3);
    }

    [TestMethod]
    public void Fallback_KeepsAKhmerSubscriptConsonantWithTheConsonantBeforeIt()
    {
        var segmenter = new DictionarySegmenter([WordList.FromWords(SegmentationScript.Khmer, ["ក"])]);

        // ខ + COENG + គ is one orthographic syllable: no break between the COENG and the subscript consonant, nor before the COENG.
        AssertBoundaries(segmenter, "កខ្គក", 1, 4, 5);
    }

    [TestMethod]
    public void Fallback_KeepsAMyanmarVirama_WithTheFollowingConsonant()
    {
        var segmenter = new DictionarySegmenter([WordList.FromWords(SegmentationScript.Myanmar, ["က"])]);

        // ဗ + virama + ဒ (stacked letters) do not separate.
        AssertBoundaries(segmenter, "ကဗ္ဒက", 1, 4, 5);
    }

    [TestMethod]
    public void RepetitionMark_StaysWithTheWordBeforeIt()
    {
        var segmenter = new DictionarySegmenter([WordList.FromWords(SegmentationScript.Thai, ["กิน", "นอน"])]);

        // ๆ (U+0E46) repeats the word before it and cannot start a line.
        AssertBoundaries(segmenter, "กินๆนอน", 4, 7);
        AssertBoundaries(segmenter, "กินนอนๆ", 3, 7);
        AssertBoundaries(segmenter, "ขๆ", 2);
    }

    [TestMethod]
    public void Joiners_InsideAKhmerWord_DoNotEndTheRun()
    {
        // The ICU list of Khmer has words with U+200C; text that has one inside a word is segmented as one run.
        var segmenter = new DictionarySegmenter([WordList.FromWords(SegmentationScript.Khmer, ["កា\u200Cក", "ខ"])]);

        AssertBoundaries(segmenter, "កា\u200Cកខ", 4, 5);
    }

    [TestMethod]
    public void Runs_OfAScriptWithoutAListAreLeftToTheRules()
    {
        var thaiOnly = new DictionarySegmenter([WordList.FromWords(SegmentationScript.Thai, ["กิน"])]);
        LineBreakTailoring tailoring = LineBreakTailoring.PowerPoint with { WordSegmenter = thaiOnly };

        Assert.IsNull(thaiOnly.GetWordList(SegmentationScript.Lao));
        Assert.AreEqual(0, thaiOnly.GetBoundaries("ຂ້ອຍກິນເຂົ້າ").Count);
        CollectionAssert.AreEqual(Breaks("ຂ້ອຍກິນເຂົ້າ", LineBreakTailoring.PowerPoint), Breaks("ຂ້ອຍກິນເຂົ້າ", tailoring));
    }

    [TestMethod]
    public void OtherSaScripts_HaveNoWordList_AndBreakAsBefore()
    {
        // Tai Tham (U+1A20..) is SA but has no list: no opportunity is added.
        const string TaiTham = "\u1A20\u1A21\u1A22\u1A23";

        Assert.IsFalse(DictionarySegmenter.TryGetScript(0x1A20, out _));
        CollectionAssert.AreEqual(Breaks(TaiTham, LineBreakTailoring.PowerPoint), Breaks(TaiTham, LineBreakTailoring.PowerPointWithWordSegmentation));
    }

    [TestMethod]
    public void TryGetScript_ReportsTheFourScriptsOfLineBreakClassSa()
    {
        Assert.IsTrue(DictionarySegmenter.TryGetScript('ก', out SegmentationScript thai));
        Assert.AreEqual(SegmentationScript.Thai, thai);
        Assert.IsTrue(DictionarySegmenter.TryGetScript('ກ', out SegmentationScript lao));
        Assert.AreEqual(SegmentationScript.Lao, lao);
        Assert.IsTrue(DictionarySegmenter.TryGetScript('ក', out SegmentationScript khmer));
        Assert.AreEqual(SegmentationScript.Khmer, khmer);
        Assert.IsTrue(DictionarySegmenter.TryGetScript('က', out SegmentationScript myanmar));
        Assert.AreEqual(SegmentationScript.Myanmar, myanmar);

        Assert.IsFalse(DictionarySegmenter.TryGetScript('a', out _));
        Assert.IsFalse(DictionarySegmenter.TryGetScript(0x0E50, out _), "Thai digits are numbers (NU), not SA");
        Assert.IsFalse(DictionarySegmenter.TryGetScript(0x1040, out _), "Myanmar digits are NU");
        Assert.IsFalse(DictionarySegmenter.TryGetScript(0x0E3F, out _), "the baht sign is PR");
    }

    [TestMethod]
    public void Constructor_RejectsTwoListsForOneScriptAndNull()
    {
        var thai = WordList.FromWords(SegmentationScript.Thai, ["กิน"]);

        Assert.ThrowsExactly<ArgumentNullException>(() => new DictionarySegmenter(null!));
        Assert.ThrowsExactly<ArgumentException>(() => new DictionarySegmenter([thai, thai]));
        Assert.ThrowsExactly<ArgumentException>(() => new DictionarySegmenter([null!]));
        Assert.IsNull(new DictionarySegmenter([]).GetWordList(SegmentationScript.Thai));
        Assert.IsNull(DictionarySegmenter.Default.GetWordList((SegmentationScript)7));
    }

    [TestMethod]
    public void Default_LoadsEveryScript_AndSharesTheList()
    {
        foreach (SegmentationScript script in Enum.GetValues<SegmentationScript>())
        {
            WordList list = DictionarySegmenter.Default.GetWordList(script)!;
            Assert.AreEqual(script, list.Script);
            Assert.AreSame(list, DictionarySegmenter.Default.GetWordList(script));
        }
    }

    [TestMethod]
    public void RunsOfWordsOfTheLists_PartitionIntoWholeGraphemeClusters()
    {
        // Pairs and triples of neighbouring words of every list: whatever the segmenter chooses, the boundaries ascend to the end of the
        // text and fall between grapheme clusters, and a prefixed vowel never ends a piece.
        foreach ((SegmentationScript script, string file) in new[] { (SegmentationScript.Thai, "thaidict.txt"), (SegmentationScript.Lao, "laodict.txt"), (SegmentationScript.Khmer, "khmerdict.txt"), (SegmentationScript.Myanmar, "burmesedict.txt") })
        {
            string[] words = ReadWords(file);
            int checkedTexts = 0;
            for (int index = 0; index + 2 < words.Length; index += 13)
            {
                string text = words[index] + words[index + 1] + words[index + 2];
                if (!text.All(character => character is '\u200C' or '\u200D' || DictionarySegmenter.TryGetScript(character, out _)))
                {
                    continue; // a word with a letter of another class (a symbol, a digit) ends the run
                }

                IReadOnlyList<int> boundaries = DictionarySegmenter.Default.GetBoundaries(text);
                Assert.IsNotEmpty(boundaries, text);
                Assert.AreEqual(text.Length, boundaries[^1], text);

                HashSet<int> clusterEnds = [];
                var clusters = new GraphemeEnumerator(text);
                while (clusters.MoveNext())
                {
                    clusterEnds.Add(clusters.End);
                }

                int previous = 0;
                foreach (int boundary in boundaries)
                {
                    Assert.IsGreaterThan(previous, boundary, text);
                    Assert.Contains(boundary, clusterEnds, script + ": " + text + " is split inside a cluster at " + boundary);
                    char last = text[boundary - 1];
                    bool endsWithPrefixedVowel = last is (>= '\u0E40' and <= '\u0E44') or (>= '\u0EC0' and <= '\u0EC4');
                    Assert.IsFalse(endsWithPrefixedVowel && boundary < text.Length, script + ": " + text + " ends a piece with a prefixed vowel at " + boundary);
                    previous = boundary;
                }

                checkedTexts++;
            }

            Assert.IsGreaterThan(100, checkedTexts, script.ToString());
        }
    }

    [TestMethod]
    public void EveryWordOfTheLists_OnItsOwn_IsFoundAsOneWord()
    {
        // A word of a list that is only letters and marks of its script is one run. The longest candidate from its start is the whole run,
        // which needs no word after it, so the segmenter returns the word whole whatever shorter words it contains.
        foreach ((SegmentationScript script, string file) in new[] { (SegmentationScript.Thai, "thaidict.txt"), (SegmentationScript.Lao, "laodict.txt"), (SegmentationScript.Khmer, "khmerdict.txt"), (SegmentationScript.Myanmar, "burmesedict.txt") })
        {
            int checkedWords = 0;
            List<string> failures = [];
            foreach (string word in ReadWords(file))
            {
                if (!word.All(character => character is '\u200C' or '\u200D' || DictionarySegmenter.TryGetScript(character, out _)))
                {
                    continue;
                }

                checkedWords++;
                IReadOnlyList<int> boundaries = DictionarySegmenter.Default.GetBoundaries(word);
                if (boundaries.Count != 1 || boundaries[0] != word.Length)
                {
                    failures.Add(word + " -> " + string.Join(",", boundaries));
                }
            }

            Assert.IsEmpty(failures, script + ": " + string.Join("; ", failures.Take(10)));
            Assert.IsGreaterThan(20000, checkedWords, script.ToString());
        }
    }
    [TestMethod]
    public void Enumeration_WithTheSegmenter_DoesNotAllocateOnceTheListsAreLoaded()
    {
        const string Text = "ฉันกินข้าวที่บ้าน ຂ້ອຍກິນເຂົ້າ ខ្ញុំញ៉ាំបាយ ကျွန်တော်ထမင်းစားတယ် abc 日本語\r\n";
        LineBreakTailoring tailoring = LineBreakTailoring.PowerPointWithWordSegmentation;
        int count = CountBreaks(Text, tailoring);

        long before = GC.GetAllocatedBytesForCurrentThread();
        int again = CountBreaks(Text, tailoring);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(count, again);
        Assert.AreEqual(0L, allocated);
    }

    [TestMethod]
    public void Enumeration_OverALongRun_IsLinear()
    {
        // 4,000 sentences in one run of 68,000 characters: a search that starts again from the start of the run for every word would take
        // minutes. The opportunities ascend and end at the end of the text.
        string text = string.Concat(Enumerable.Repeat(string.Concat(s_thai[0]), 4000));
        int[] breaks = Breaks(text, LineBreakTailoring.PowerPointWithWordSegmentation);

        Assert.IsGreaterThan(12000, breaks.Length);
        Assert.AreEqual(text.Length, breaks[^1]);
        CollectionAssert.AreEqual(breaks.Order().Distinct().ToArray(), breaks);
    }

    private static void AssertSentences(string[][] sentences, string file)
    {
        string[] listWords = ReadWords(file);
        foreach (string[] sentence in sentences)
        {
            foreach (string word in sentence)
            {
                Assert.IsGreaterThanOrEqualTo(0, Array.BinarySearch(listWords, word, StringComparer.Ordinal), "the list " + file + " has no entry " + word);
            }

            string text = string.Concat(sentence);
            CollectionAssert.AreEqual(Ends(sentence), DictionarySegmenter.Default.GetBoundaries(text).ToArray(), text);
        }
    }

    private static void AssertBoundaries(DictionarySegmenter segmenter, string text, params int[] expected)
    {
        CollectionAssert.AreEqual(expected, segmenter.GetBoundaries(text).ToArray(), text);
    }

    private static int[] Ends(string[] words)
    {
        int[] ends = new int[words.Length];
        int position = 0;
        for (int index = 0; index < words.Length; index++)
        {
            position += words[index].Length;
            ends[index] = position;
        }

        return ends;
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
        List<int> result = [];
        var breaks = new LineBreakEnumerator(text, tailoring);
        while (breaks.MoveNext())
        {
            result.Add(breaks.Current);
        }

        return [.. result];
    }

    private static string[] ReadWords(string file)
    {
        string path = Path.Combine(LineBreakConformanceTests.RepositoryRoot(), "eng", "dictionaries", "79.1", file);
        SortedSet<string> words = new(StringComparer.Ordinal);
        foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
        {
            string word = line.Trim().TrimStart('\uFEFF').Trim();
            if (word.Length > 0 && word[0] != '#')
            {
                words.Add(word);
            }
        }

        return [.. words];
    }
}
