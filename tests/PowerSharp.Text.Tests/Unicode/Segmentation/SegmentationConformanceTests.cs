// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Testing;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Tests.Unicode.Segmentation;

/// <summary>
/// UAX #29 grapheme clusters and words and UTS #51 emoji sequences (T12.03.07, FR-LYT-109, FR-LYT-111): every sequence of
/// <c>emoji-zwj-sequences.txt</c>, and cases for malformed text and the rules that the conformance files, which <see cref="ConformanceRunner"/> runs, cover thinly.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-109")]
[Requirement("FR-LYT-111")]
public sealed class SegmentationConformanceTests
{
    [TestMethod]
    public void EmojiZwjSequences_EveryListedSequenceIsOneZwjSegment()
    {
        Assert.IsGreaterThan(1000, UnicodeData.EmojiZwjSequenceCount);
        for (int index = 0; index < UnicodeData.EmojiZwjSequenceCount; index++)
        {
            string text = string.Concat(UnicodeData.GetEmojiZwjSequence(index).ToArray().Select(char.ConvertFromUtf32));
            Assert.AreEqual(1, CountClusters(text), $"clusters of sequence {index}");
            EmojiSequenceEnumerator segments = new(text);
            Assert.IsTrue(segments.MoveNext(), $"sequence {index}");
            Assert.AreEqual(text.Length, segments.Length, $"sequence {index}");
            Assert.AreEqual(EmojiSequenceKind.Zwj, segments.Kind, $"sequence {index}");
        }
    }

    [TestMethod]
    public void Graphemes_CrLfIsOneClusterAndControlsStandAlone()
    {
        Assert.AreEqual("0,2,3,4", Join(GraphemeBoundaries("\r\n\n\r")));
        Assert.AreEqual("0,1,2,3", Join(GraphemeBoundaries("a\u0001b")));
    }

    [TestMethod]
    public void Graphemes_IndicConjunctsJoinAcrossLinkers()
    {
        // Devanagari KA, virama, SSA is one cluster (GB9c); KA, virama, a Latin letter is not.
        Assert.AreEqual("0,3", Join(GraphemeBoundaries("\u0915\u094D\u0937")));
        Assert.AreEqual("0,2,3", Join(GraphemeBoundaries("\u0915\u094Da")));
        // A conjunct of three consonants, with a nukta (extender) between: still one cluster.
        Assert.AreEqual("0,6", Join(GraphemeBoundaries("\u0915\u094D\u0937\u094D\u0924\u093C")));
        // Without a linker consonants stay apart.
        Assert.AreEqual("0,1,2", Join(GraphemeBoundaries("\u0915\u0937")));
    }

    [TestMethod]
    public void Graphemes_HangulJamoAndRegionalIndicatorsAndEmojiJoin()
    {
        Assert.AreEqual("0,3", Join(GraphemeBoundaries("\u1100\u1161\u11A8")));
        // Three regional indicators: a pair and a single one.
        Assert.AreEqual("0,4,6", Join(GraphemeBoundaries("\U0001F1EB\U0001F1F7\U0001F1E9")));
        // A man, ZWJ, a rocket joins; ZWJ before a letter does not.
        Assert.AreEqual("0,5", Join(GraphemeBoundaries("\U0001F468\u200D\U0001F680")));
        Assert.AreEqual("0,3,4", Join(GraphemeBoundaries("\U0001F468\u200Da")));
    }

    [TestMethod]
    public void Graphemes_MalformedSurrogatesAreOneUnitClusters()
    {
        Assert.AreEqual("0,1,2,3", Join(GraphemeBoundaries("\uD800a\uDC00")));
        Assert.AreEqual("0,2", Join(GraphemeBoundaries("\U0001F600")));
        Assert.AreEqual("0,1,2", Join(GraphemeBoundaries("\uD83D\uD83D")));
        Assert.IsFalse(new GraphemeEnumerator(string.Empty).MoveNext());
        Assert.IsFalse(new WordBoundaryEnumerator(string.Empty).MoveNext());
        Assert.IsFalse(new EmojiSequenceEnumerator(string.Empty).MoveNext());
    }

    [TestMethod]
    public void Words_SplitTextNumbersAndSpace()
    {
        AssertWords("can't stop", "can't", " ", "stop");
        AssertWords("3.14 is pi", "3.14", " ", "is", " ", "pi");
        AssertWords("a  b", "a", "  ", "b");
        AssertWords("foo_bar", "foo_bar");
        AssertWords("e\u0301te", "e\u0301te");
        AssertWords("a\r\nb", "a", "\r\n", "b");
    }

    [TestMethod]
    public void Words_EnumeratorProvidesStartLengthAndText()
    {
        WordBoundaryEnumerator words = new("ab cd");
        Assert.IsTrue(words.MoveNext());
        Assert.AreEqual(0, words.Start);
        Assert.AreEqual(2, words.Length);
        Assert.AreEqual(2, words.End);
        Assert.AreEqual("ab", words.Current.ToString());
        Assert.IsTrue(words.MoveNext());
        Assert.AreEqual(" ", words.Current.ToString());
        Assert.IsTrue(words.MoveNext());
        Assert.AreEqual(3, words.Start);
        Assert.IsFalse(words.MoveNext());
    }

    [TestMethod]
    public void Emoji_ClassifiesEachKindWithItsPresentation()
    {
        AssertEmoji("\U0001F600", EmojiSequenceKind.Character, EmojiPresentation.Emoji);
        AssertEmoji("\u00A9", EmojiSequenceKind.Character, EmojiPresentation.Text);
        AssertEmoji("\u00A9\uFE0F", EmojiSequenceKind.Character, EmojiPresentation.Emoji);
        AssertEmoji("\U0001F600\uFE0E", EmojiSequenceKind.Character, EmojiPresentation.Text);
        AssertEmoji("#\uFE0F\u20E3", EmojiSequenceKind.Keycap, EmojiPresentation.Emoji);
        AssertEmoji("1\u20E3", EmojiSequenceKind.Keycap, EmojiPresentation.Emoji);
        AssertEmoji("\U0001F44D\U0001F3FD", EmojiSequenceKind.Modifier, EmojiPresentation.Emoji);
        AssertEmoji("\U0001F1E9\U0001F1EA", EmojiSequenceKind.Flag, EmojiPresentation.Emoji);
        AssertEmoji("\U0001F1E9", EmojiSequenceKind.Character, EmojiPresentation.Emoji);
        AssertEmoji("\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F", EmojiSequenceKind.Tag, EmojiPresentation.Emoji);
        AssertEmoji("\U0001F469\u200D\U0001F4BB", EmojiSequenceKind.Zwj, EmojiPresentation.Emoji);
        AssertEmoji("\U0001F3F3\uFE0F\u200D\U0001F308", EmojiSequenceKind.Zwj, EmojiPresentation.Emoji);
    }

    [TestMethod]
    public void Emoji_TextAndIncompleteSequencesAreNotEmoji()
    {
        AssertEmoji("1", EmojiSequenceKind.None, EmojiPresentation.Text);
        AssertEmoji("#*", EmojiSequenceKind.None, EmojiPresentation.Text);
        AssertEmoji("A\uFE0F", EmojiSequenceKind.None, EmojiPresentation.Text);
        AssertEmoji("\U0001F600\u200D", EmojiSequenceKind.None, EmojiPresentation.Text);
        AssertEmoji("\U0001F3F4\U000E0067\U000E0062", EmojiSequenceKind.None, EmojiPresentation.Text);
        AssertEmoji("\U0001F600\u0301", EmojiSequenceKind.None, EmojiPresentation.Text);
    }

    [TestMethod]
    public void Emoji_SegmentsPartitionMixedText()
    {
        const string MixedText = "Hi \U0001F44D\U0001F3FD!\U0001F1E9\U0001F1EA\U0001F1EB\U0001F1F7 5\uFE0F\u20E3 \u00A9 x";
        List<(int Start, int Length, EmojiSequenceKind Kind, EmojiPresentation Presentation)> segments = [];
        EmojiSequenceEnumerator enumerator = new(MixedText);
        while (enumerator.MoveNext())
        {
            segments.Add((enumerator.Start, enumerator.Length, enumerator.Kind, enumerator.Presentation));
            Assert.AreEqual(MixedText.Substring(enumerator.Start, enumerator.Length), enumerator.Current.ToString());
        }

        EmojiSequenceKind[] kinds = [.. segments.Select(s => s.Kind)];
        EmojiSequenceKind[] expected =
        [
            EmojiSequenceKind.None, EmojiSequenceKind.Modifier, EmojiSequenceKind.None, EmojiSequenceKind.Flag, EmojiSequenceKind.Flag,
            EmojiSequenceKind.None, EmojiSequenceKind.Keycap, EmojiSequenceKind.None, EmojiSequenceKind.Character, EmojiSequenceKind.None,
        ];
        CollectionAssert.AreEqual(expected, kinds);
        Assert.AreEqual(EmojiPresentation.Text, segments[8].Presentation);

        int position = 0;
        foreach ((int start, int length, _, _) in segments)
        {
            Assert.AreEqual(position, start);
            Assert.IsGreaterThan(0, length);
            position += length;
        }

        Assert.AreEqual(MixedText.Length, position);
    }

    [TestMethod]
    public void Enumerators_PartitionArbitraryTextDeterministically()
    {
        var random = new Random(29);
        int[] alphabet =
        [
            'a', 'b', ' ', '.', '\'', '"', ',', '1', '2', '\r', '\n', '_', '\u0301', '\u200D', '\uFE0F', '\u20E3', '\u3042', '\u30A2',
            '\u05D0', '\u0915', '\u094D', '\u0937', '\u1100', '\u1161', '\u11A8', 0x1F468, 0x1F680, 0x1F1E9, 0x1F1EA, 0x1F3FB, 0xE0067, 0xE007F, 0xD800, 0xDC00,
        ];
        for (int round = 0; round < 500; round++)
        {
            StringBuilder builder = new();
            int length = random.Next(0, 24);
            for (int i = 0; i < length; i++)
            {
                int codePoint = alphabet[random.Next(alphabet.Length)];
                if (codePoint is >= 0xD800 and <= 0xDFFF)
                {
                    builder.Append((char)codePoint);
                }
                else
                {
                    builder.Append(char.ConvertFromUtf32(codePoint));
                }
            }

            string text = builder.ToString();
            string graphemes = Join(GraphemeBoundaries(text));
            string words = Join(WordBoundaries(text));
            Assert.AreEqual(graphemes, Join(GraphemeBoundaries(text)));
            Assert.AreEqual(words, Join(WordBoundaries(text)));
            Assert.AreEqual(text.Length, GraphemeBoundaries(text).LastOrDefault());
            Assert.AreEqual(text.Length, WordBoundaries(text).LastOrDefault());

            // Word segments are made of whole clusters when no WB4 corner case splits them, and emoji segments always are.
            HashSet<int> clusterBoundaries = [.. GraphemeBoundaries(text)];
            int end = 0;
            EmojiSequenceEnumerator emoji = new(text);
            while (emoji.MoveNext())
            {
                Assert.AreEqual(end, emoji.Start);
                Assert.IsGreaterThan(0, emoji.Length);
                Assert.Contains(emoji.End, clusterBoundaries);
                end = emoji.End;
            }

            Assert.AreEqual(text.Length, end);
        }
    }

    private static void AssertWords(string text, params string[] expected)
    {
        List<string> words = [];
        WordBoundaryEnumerator enumerator = new(text);
        while (enumerator.MoveNext())
        {
            words.Add(enumerator.Current.ToString());
        }

        CollectionAssert.AreEqual(expected, words, text);
    }

    private static void AssertEmoji(string text, EmojiSequenceKind kind, EmojiPresentation presentation)
    {
        EmojiSequenceEnumerator enumerator = new(text);
        Assert.IsTrue(enumerator.MoveNext());
        Assert.AreEqual(0, enumerator.Start);
        Assert.AreEqual(text.Length, enumerator.Length, "length of " + Escape(text));
        Assert.AreEqual(kind, enumerator.Kind, "kind of " + Escape(text));
        Assert.AreEqual(presentation, enumerator.Presentation, "presentation of " + Escape(text));
        Assert.IsFalse(enumerator.MoveNext());
    }

    private static int CountClusters(string text)
    {
        int count = 0;
        GraphemeEnumerator enumerator = new(text);
        while (enumerator.MoveNext())
        {
            count++;
        }

        return count;
    }

    private static List<int> GraphemeBoundaries(string text)
    {
        List<int> boundaries = [0];
        GraphemeEnumerator enumerator = new(text);
        while (enumerator.MoveNext())
        {
            boundaries.Add(enumerator.End);
        }

        return boundaries;
    }

    private static List<int> WordBoundaries(string text)
    {
        List<int> boundaries = [0];
        WordBoundaryEnumerator enumerator = new(text);
        while (enumerator.MoveNext())
        {
            boundaries.Add(enumerator.End);
        }

        return boundaries;
    }

    private static string Join(IEnumerable<int> values)
    {
        return string.Join(",", values.Select(v => v.ToString(CultureInfo.InvariantCulture)));
    }

    private static string Escape(string text)
    {
        return string.Concat(text.Select(c => string.Create(CultureInfo.InvariantCulture, $"\\u{(int)c:X4}")));
    }
}
