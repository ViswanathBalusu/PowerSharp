// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Testing;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Tests.Unicode.LineBreaking;

/// <summary>
/// The word lists of the dictionary-based segmenter (T12.08.08, FR-LYT-116): the embedded tries hold exactly the words of the pinned ICU
/// 79.1 dictionaries of <c>eng/dictionaries</c>, which this test reads again on its own; the format rejects damaged data; and custom lists
/// can be built.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-116")]
public sealed class WordListTests
{
    private static readonly string[] s_files = ["thaidict.txt", "laodict.txt", "khmerdict.txt", "burmesedict.txt"];

    private static readonly byte[] s_small = WordListBuilder.Build(0, ["กิน", "กา", "ข้าว", "กินข้าว", "ที่"]);

    [TestMethod]
    [DataRow(SegmentationScript.Thai, 0, 26383)]
    [DataRow(SegmentationScript.Lao, 1, 30550)]
    [DataRow(SegmentationScript.Khmer, 2, 81028)]
    [DataRow(SegmentationScript.Myanmar, 3, 41120)]
    public void EmbeddedList_HoldsExactlyTheWordsOfTheSourceFile(SegmentationScript script, int fileIndex, int expectedCount)
    {
        HashSet<string> words = ReadWords(s_files[fileIndex]);
        WordList list = DictionarySegmenter.Default.GetWordList(script)!;

        Assert.AreEqual(expectedCount, words.Count, "The pinned source file changed; update the expected count with the manifest.");
        Assert.AreEqual(script, list.Script);
        Assert.AreEqual(words.Count, list.WordCount);
        int missing = words.Count(word => !list.Contains(word));
        Assert.AreEqual(0, missing, "words of the source file that the list lacks");

        // Everything that is not a word is not found: every proper prefix and a one-character extension of each tenth word.
        int wrong = 0;
        int index = 0;
        foreach (string word in words)
        {
            if (index++ % 10 != 0)
            {
                continue;
            }

            for (int length = 1; length < word.Length; length++)
            {
                wrong += list.Contains(word.AsSpan(0, length)) == words.Contains(word[..length]) ? 0 : 1;
            }

            string extended = word + word[0];
            wrong += list.Contains(extended) == words.Contains(extended) ? 0 : 1;
        }

        Assert.AreEqual(0, wrong, "membership that differs from the source file");
        Assert.IsFalse(list.Contains(string.Empty));
        Assert.IsFalse(list.Contains("abc"));
    }

    [TestMethod]
    [DataRow(SegmentationScript.Thai, 0)]
    [DataRow(SegmentationScript.Lao, 1)]
    [DataRow(SegmentationScript.Khmer, 2)]
    [DataRow(SegmentationScript.Myanmar, 3)]
    public void LongestPrefixLength_MatchesABruteForceSearch(SegmentationScript script, int fileIndex)
    {
        List<string> words = [.. ReadWords(s_files[fileIndex]).OrderBy(static word => word, StringComparer.Ordinal)];
        HashSet<string> set = [.. words];
        WordList list = DictionarySegmenter.Default.GetWordList(script)!;

        int mismatches = 0;
        for (int index = 0; index + 1 < words.Count; index += 7)
        {
            string text = words[index] + words[index + 1];
            int expected = 0;
            for (int length = 1; length <= text.Length; length++)
            {
                if (set.Contains(text[..length]))
                {
                    expected = length;
                }
            }

            mismatches += list.LongestPrefixLength(text) == expected ? 0 : 1;
        }

        Assert.AreEqual(0, mismatches);
        Assert.AreEqual(0, list.LongestPrefixLength("abc"));
        Assert.AreEqual(0, list.LongestPrefixLength(ReadOnlySpan<char>.Empty));
    }

    [TestMethod]
    public void SourceWords_AreInNormalizationFormC()
    {
        // The generator uses the words as they are, so the lists match text in the form that editors produce.
        foreach (string file in s_files)
        {
            string? notNormalized = ReadWords(file).FirstOrDefault(static word => !Normalizer.IsNormalized(word, UnicodeNormalizationForm.Nfc));
            Assert.IsNull(notNormalized, file + " has a word that is not in form C");
        }
    }

    [TestMethod]
    public void FromWords_BuildsAListThatFindsExactlyItsWords()
    {
        var list = WordList.FromWords(SegmentationScript.Thai, ["กิน", "กา", "ข้าว", "กิน", string.Empty, "กินข้าว"]);

        Assert.AreEqual(4, list.WordCount);
        Assert.AreEqual(SegmentationScript.Thai, list.Script);
        foreach (string word in new[] { "กิน", "กา", "ข้าว", "กินข้าว" })
        {
            Assert.IsTrue(list.Contains(word), word);
        }

        foreach (string other in new[] { "ก", "กินข", "ข้า", "กินข้าวx", "ที่" })
        {
            Assert.IsFalse(list.Contains(other), other);
        }

        Assert.AreEqual(7, list.LongestPrefixLength("กินข้าวที่"));
        Assert.AreEqual(3, list.LongestPrefixLength("กินที่"));
        Assert.AreEqual(0, list.LongestPrefixLength("ที่"));
    }

    [TestMethod]
    public void FromWords_AcceptsJoinersInKhmerAndMyanmarWords()
    {
        var list = WordList.FromWords(SegmentationScript.Khmer, ["កា\u200Cក", "កក"]);

        Assert.IsTrue(list.Contains("កា\u200Cក"));
        Assert.IsFalse(list.Contains("កាក"));
    }

    [TestMethod]
    public void FromWords_RejectsWhatTheFormatCannotHold()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => WordList.FromWords(SegmentationScript.Thai, null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => WordList.FromWords((SegmentationScript)9, ["ก"]));
        Assert.ThrowsExactly<ArgumentException>(() => WordList.FromWords(SegmentationScript.Thai, []));
        Assert.ThrowsExactly<ArgumentException>(() => WordList.FromWords(SegmentationScript.Thai, [string.Empty]));
        Assert.ThrowsExactly<ArgumentException>(() => WordList.FromWords(SegmentationScript.Thai, ["กa"]));
        Assert.ThrowsExactly<ArgumentException>(() => WordList.FromWords(SegmentationScript.Thai, ["ກ"]), "a Lao letter in a Thai list");
        Assert.ThrowsExactly<ArgumentException>(() => WordList.FromWords(SegmentationScript.Thai, [null!]));
        Assert.ThrowsExactly<ArgumentException>(() => WordList.FromWords(SegmentationScript.Thai, [new string('ก', 256)]));
        Assert.IsTrue(WordList.FromWords(SegmentationScript.Thai, [new string('ก', 255)]).Contains(new string('ก', 255)));
    }

    [TestMethod]
    public void Builder_GivesTheSameBytesForTheSameWordsInAnyOrder()
    {
        string[] words = ["กิน", "กา", "ข้าว", "กินข้าว", "ที่", "บ้าน", "บ้านเมือง"];
        byte[] forward = WordListBuilder.Build(0, words);
        byte[] backward = WordListBuilder.Build(0, [.. words.Reverse(), "กิน", "ที่"]);

        CollectionAssert.AreEqual(forward, backward);
        Assert.IsTrue(WordList.TryLoad(forward, out WordList? list));
        Assert.AreEqual(words.Length, list.WordCount);
    }

    [TestMethod]
    public void Builder_SharesEqualEndings()
    {
        // 300 words that all end in the same 3 letters: the trie stores the ending once, so it is far smaller than the text of the words.
        List<string> words = [];
        for (int first = 0; first < 20; first++)
        {
            for (int second = 0; second < 15; second++)
            {
                words.Add(string.Concat((char)(0x0E01 + first), (char)(0x0E01 + second), "กิน"));
            }
        }

        byte[] data = WordListBuilder.Build(0, words);

        Assert.IsLessThan(words.Sum(static word => word.Length * 2), data.Length);
        Assert.IsTrue(WordList.TryLoad(data, out WordList? list));
        Assert.IsTrue(words.All(word => list.Contains(word)));
    }

    [TestMethod]
    public void TryLoad_AcceptsWhatTheBuilderWrote()
    {
        Assert.IsTrue(WordList.TryLoad(s_small, out WordList? list));
        Assert.AreEqual(5, list.WordCount);
        Assert.IsTrue(list.Contains("กินข้าว"));
    }

    [TestMethod]
    public void TryLoad_RejectsTruncatedAndExtendedData()
    {
        for (int length = 0; length < s_small.Length; length++)
        {
            Assert.IsFalse(WordList.TryLoad(s_small.AsSpan(0, length), out WordList? list), "truncated to " + length);
            Assert.IsNull(list);
        }

        byte[] longer = [.. s_small, 0];
        Assert.IsFalse(WordList.TryLoad(longer, out _));
    }

    [TestMethod]
    public void TryLoad_RejectsAWrongHeader()
    {
        foreach ((int offset, byte value) in new (int, byte)[] { (0, (byte)'X'), (3, (byte)'X'), (4, 2), (4, 0), (5, 4), (5, 255), (7, 0), (12, 0) })
        {
            byte[] damaged = [.. s_small];
            damaged[offset] = value;
            Assert.IsFalse(WordList.TryLoad(damaged, out _), "header byte " + offset + " = " + value);
        }
    }

    [TestMethod]
    public void TryLoad_RejectsAnAlphabetThatIsNotAscendingOrNotOfTheScript()
    {
        byte[] swapped = [.. s_small];
        (swapped[WordListBuilder.HeaderSize], swapped[WordListBuilder.HeaderSize + 2]) = (swapped[WordListBuilder.HeaderSize + 2], swapped[WordListBuilder.HeaderSize]);
        Assert.IsFalse(WordList.TryLoad(swapped, out _));

        byte[] latin = [.. s_small];
        latin[WordListBuilder.HeaderSize] = (byte)'a';
        latin[WordListBuilder.HeaderSize + 1] = 0;
        Assert.IsFalse(WordList.TryLoad(latin, out _));
    }

    [TestMethod]
    public void TryLoad_NeverReadsOutsideTheDataWhateverByteIsDamaged()
    {
        // Every byte of a small list is changed to a handful of values. Data that loads must be searchable without an exception, and
        // data that does not load must be refused: no combination reads past the node bytes or follows an edge to a non-node.
        string[] probes = ["กิน", "กา", "ข้าว", "กินข้าว", "ที่", "ก", "กินข้าวที่"];
        int loaded = 0;
        int refused = 0;
        for (int position = 0; position < s_small.Length; position++)
        {
            foreach (byte value in new byte[] { 0x00, 0x01, 0x7F, 0x80, 0xFF, (byte)(s_small[position] ^ 0x55), (byte)(s_small[position] + 1) })
            {
                byte[] damaged = [.. s_small];
                damaged[position] = value;
                if (!WordList.TryLoad(damaged, out WordList? list))
                {
                    refused++;
                    continue;
                }

                loaded++;
                foreach (string probe in probes)
                {
                    _ = list.Contains(probe);
                    _ = list.LongestPrefixLength(probe);
                }
            }
        }

        Assert.IsGreaterThan(0, refused);
        Assert.IsGreaterThan(0, loaded, "some changes (a different symbol or distance that is still valid) leave a well-formed list");
    }

    [TestMethod]
    public void TryLoad_RejectsAnEdgeToAnythingButTheStartOfAnEarlierNode()
    {
        // Two nodes built by hand: a word end at offset 0 and the root at offset 1 with one edge (symbol 0) back to it.
        byte[] data = new byte[WordListBuilder.HeaderSize + 2 + 4];
        "PSWL"u8.CopyTo(data);
        data[4] = 1;
        data[5] = 0;
        data[6] = 1;
        data[7] = 1;
        data[8] = 1;
        data[12] = 4;
        data[16] = 1;
        data[WordListBuilder.HeaderSize] = 0x01;
        data[WordListBuilder.HeaderSize + 1] = 0x0E;
        int nodes = WordListBuilder.HeaderSize + 2;
        data[nodes] = 0x80;
        data[nodes + 1] = 0x01;
        data[nodes + 2] = 0x00;
        data[nodes + 3] = 0x02;

        // A distance of 2 leads before the first node.
        Assert.IsFalse(WordList.TryLoad(data, out _));
        data[nodes + 3] = 0x01;
        Assert.IsTrue(WordList.TryLoad(data, out WordList? list));
        Assert.IsTrue(list.Contains("ก"));
        Assert.IsFalse(list.Contains("กก"));
    }

    [TestMethod]
    public void TryLoad_Copies_TheData()
    {
        byte[] data = [.. s_small];
        Assert.IsTrue(WordList.TryLoad(data, out WordList? list));
        Array.Clear(data);

        Assert.IsTrue(list.Contains("กิน"));
    }

    private static HashSet<string> ReadWords(string file)
    {
        string path = Path.Combine(LineBreakConformanceTests.RepositoryRoot(), "eng", "dictionaries", "79.1", file);
        HashSet<string> words = new(StringComparer.Ordinal);
        foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
        {
            string word = line.Trim().TrimStart('\uFEFF').Trim();
            if (word.Length > 0 && word[0] != '#')
            {
                words.Add(word);
            }
        }

        return words;
    }
}
