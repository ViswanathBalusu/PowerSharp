// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace PowerSharp.Text.Unicode;

/// <summary>
/// Finds the words of Thai, Lao, Khmer and Myanmar text, which has no spaces between words, so that the line breaking algorithm
/// (UAX #14, <see cref="LineBreakEnumerator"/>) can offer a break between two words (chapter 12 section 6.9.1, FR-LYT-116).
/// </summary>
/// <remarks>
/// <para>
/// A run is a sequence of characters of the line break class SA (complex context) from the block of one script, with the joiners and
/// non-joiners that occur inside words. The words of a run are found from its start, one after the other, by longest match against a
/// <see cref="WordList"/>: among the dictionary words that start at the current position and end at a cluster boundary the
/// segmenter takes the longest one after which the run ends or another word starts; if every candidate leaves text that no word starts
/// with, it takes the longest candidate. Where no word starts, the text breaks after one grapheme cluster, which a few rules keep
/// whole: a cluster that ends in a prefixed vowel (Thai U+0E40 to U+0E44, Lao U+0EC0 to U+0EC4) or a subscript marker (Khmer
/// U+17D2, Myanmar U+1039) joins the cluster after it, and a repetition mark (U+0E46, U+0EC6, U+17D7) joins the cluster before it.
/// </para>
/// <para>
/// <see cref="Default"/> has the word lists of ICU 79.1 for the four scripts, embedded in the assembly and loaded the first time a
/// run of the script is segmented. Text of the other SA scripts (Tai Tham, Tai Le, Cham and more) has no dictionary and gets no
/// boundary from the segmenter; it breaks only where UAX #14 says it may. A segmenter is immutable and thread-safe.
/// </para>
/// </remarks>
public sealed class DictionarySegmenter
{
    private const string ResourcePrefix = "PowerSharp.Text.Unicode.LineBreaking.Data.";

    private static readonly DictionarySegmenter s_default = new(embedded: true);

    private readonly WordList?[] _lists = new WordList?[SegmentationScripts.Count];
    private readonly bool _embedded;

    /// <summary>Initializes a segmenter that uses the given word lists and no others.</summary>
    /// <param name="lists">The word lists, at most one per script.</param>
    /// <exception cref="ArgumentNullException"><paramref name="lists"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An entry is <see langword="null"/>, or two lists are for the same script.</exception>
    public DictionarySegmenter(IEnumerable<WordList> lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        foreach (WordList list in lists)
        {
            if (list is null)
            {
                throw new ArgumentException("A word list is null.", nameof(lists));
            }

            if (_lists[(int)list.Script] is not null)
            {
                throw new ArgumentException("Two word lists are for the script " + list.Script + ".", nameof(lists));
            }

            _lists[(int)list.Script] = list;
        }
    }

    private DictionarySegmenter(bool embedded)
    {
        _embedded = embedded;
    }

    /// <summary>Gets the segmenter with the embedded word lists of Thai, Lao, Khmer and Myanmar.</summary>
    public static DictionarySegmenter Default => s_default;

    /// <summary>Gets the word list that the segmenter uses for a script.</summary>
    /// <param name="script">The script.</param>
    /// <returns>The word list, or <see langword="null"/> when the segmenter has none for the script.</returns>
    /// <exception cref="InvalidOperationException">An embedded word list is missing from the assembly or is damaged.</exception>
    public WordList? GetWordList(SegmentationScript script)
    {
        if ((int)script >= SegmentationScripts.Count)
        {
            return null;
        }

        WordList? list = Volatile.Read(ref _lists[(int)script]);
        if (list is null && _embedded)
        {
            WordList loaded = LoadEmbedded(script);
            list = Interlocked.CompareExchange(ref _lists[(int)script], loaded, null) ?? loaded;
        }

        return list;
    }

    /// <summary>Finds the script of a code point that the segmenter segments.</summary>
    /// <param name="codePoint">The code point.</param>
    /// <param name="script">Receives the script.</param>
    /// <returns><see langword="true"/> when the code point is in the block of Thai, Lao, Khmer or Myanmar and has the line break class SA.</returns>
    public static bool TryGetScript(int codePoint, out SegmentationScript script)
    {
        if (SegmentationScripts.TryGetScript(codePoint, out script) && UnicodeTables.GetLineBreak(codePoint) == UcdLineBreak.ComplexContext)
        {
            return true;
        }

        script = default;
        return false;
    }

    /// <summary>Finds the word boundaries in the SA runs of some text.</summary>
    /// <param name="text">The text, UTF-16.</param>
    /// <returns>
    /// The UTF-16 indices, ascending, at which a word of a run ends, which includes the end of each run and excludes the start of the
    /// text and of each run. Runs of a script that the segmenter has no dictionary for have none.
    /// </returns>
    public IReadOnlyList<int> GetBoundaries(ReadOnlySpan<char> text)
    {
        List<int> boundaries = [];
        int index = 0;
        while (index < text.Length)
        {
            if (TryStartRun(text, index, out int runEnd, out SegmentationScript script))
            {
                int position = index;
                while (position < runEnd)
                {
                    position = NextWordEnd(text, position, runEnd, script);
                    boundaries.Add(position);
                }

                index = runEnd;
            }
            else
            {
                LineBreakRules.ReadCodePoint(text, index, out int length);
                index += length;
            }
        }

        return boundaries;
    }

    /// <summary>Finds the SA run that starts at an index.</summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The index of a code point, less than the length of the text.</param>
    /// <param name="runEnd">Receives the index after the run.</param>
    /// <param name="script">Receives the script of the run.</param>
    /// <returns><see langword="true"/> when a run of a script with a dictionary starts at the index.</returns>
    internal bool TryStartRun(ReadOnlySpan<char> text, int index, out int runEnd, out SegmentationScript script)
    {
        runEnd = index;
        script = default;
        char first = text[index];
        if (!TryGetScript(first, out script) || GetWordList(script) is null)
        {
            return false;
        }

        int end = index + 1;
        while (end < text.Length)
        {
            char next = text[end];
            bool sameScript = TryGetScript(next, out SegmentationScript nextScript) && nextScript == script;
            if (!sameScript && !SegmentationScripts.IsJoinerOrNonJoiner(next))
            {
                break;
            }

            end++;
        }

        runEnd = end;
        return true;
    }

    /// <summary>Finds the end of the word, or of the grapheme cluster where no word starts, that starts at an index of a run.</summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The start of the word: the start of the run or a boundary found before.</param>
    /// <param name="runEnd">The end of the run, greater than <paramref name="start"/>.</param>
    /// <param name="script">The script of the run.</param>
    /// <returns>The end of the word, greater than <paramref name="start"/> and not greater than <paramref name="runEnd"/>.</returns>
    internal int NextWordEnd(ReadOnlySpan<char> text, int start, int runEnd, SegmentationScript script)
    {
        WordList dictionary = GetWordList(script)!;
        Span<int> lengths = stackalloc int[WordListBuilder.MaxWordLength];
        Span<int> candidates = stackalloc int[WordListBuilder.MaxWordLength];
        int found = dictionary.CollectPrefixLengths(text[start..runEnd], lengths);
        int firstUnitEnd = UnitEnd(text, start, runEnd);
        int unitEnd = firstUnitEnd;
        int candidateCount = 0;
        for (int index = 0; index < found; index++)
        {
            int end = start + lengths[index];
            while (unitEnd < end)
            {
                unitEnd = UnitEnd(text, unitEnd, runEnd);
            }

            if (unitEnd == end)
            {
                candidates[candidateCount++] = end;
            }
        }

        if (candidateCount == 0)
        {
            return AbsorbRepetitionMarks(text, firstUnitEnd, runEnd);
        }

        for (int index = candidateCount - 1; index >= 0; index--)
        {
            int end = AbsorbRepetitionMarks(text, candidates[index], runEnd);
            if (end == runEnd || StartsWord(dictionary, text, end, runEnd))
            {
                return end;
            }
        }

        return AbsorbRepetitionMarks(text, candidates[candidateCount - 1], runEnd);
    }

    /// <summary>Gets whether a word of the dictionary starts at an index and ends at a cluster boundary.</summary>
    private static bool StartsWord(WordList dictionary, ReadOnlySpan<char> text, int start, int runEnd)
    {
        Span<int> lengths = stackalloc int[WordListBuilder.MaxWordLength];
        int found = dictionary.CollectPrefixLengths(text[start..runEnd], lengths);
        int unitEnd = UnitEnd(text, start, runEnd);
        for (int index = 0; index < found; index++)
        {
            int end = start + lengths[index];
            while (unitEnd < end)
            {
                unitEnd = UnitEnd(text, unitEnd, runEnd);
            }

            if (unitEnd == end)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Finds the end of the unit of the fallback that starts at an index: a grapheme cluster, joined with the cluster after it where it
    /// ends in a prefixed vowel or a subscript marker.
    /// </summary>
    private static int UnitEnd(ReadOnlySpan<char> text, int start, int runEnd)
    {
        int end = Math.Min(GraphemeEnumerator.NextBoundary(text, start), runEnd);
        while (end < runEnd && JoinsFollowing(text[end - 1]))
        {
            end = Math.Min(GraphemeEnumerator.NextBoundary(text, end), runEnd);
        }

        return end;
    }

    /// <summary>Moves an end past the repetition marks (U+0E46, U+0EC6, U+17D7) that follow it: a mark cannot start a line, so it belongs to the word before it.</summary>
    private static int AbsorbRepetitionMarks(ReadOnlySpan<char> text, int end, int runEnd)
    {
        while (end < runEnd && text[end] is '\u0E46' or '\u0EC6' or '\u17D7')
        {
            end = Math.Min(GraphemeEnumerator.NextBoundary(text, end), runEnd);
        }

        return end;
    }

    /// <summary>Gets whether a cluster that ends with the character cannot end a line: a prefixed vowel, which stands before its consonant, or a subscript marker.</summary>
    private static bool JoinsFollowing(char last)
    {
        return last is (>= '\u0E40' and <= '\u0E44') or (>= '\u0EC0' and <= '\u0EC4') or '\u17D2' or '\u1039';
    }
    private static WordList LoadEmbedded(SegmentationScript script)
    {
        string name = ResourcePrefix + script switch
        {
            SegmentationScript.Thai => "thai",
            SegmentationScript.Lao => "lao",
            SegmentationScript.Khmer => "khmer",
            _ => "myanmar",
        } + ".wlist";

        using Stream stream = typeof(DictionarySegmenter).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException("The word list " + name + " is not embedded in the PowerSharp.Text assembly.");
        byte[] data = new byte[stream.Length];
        stream.ReadExactly(data);
        if (!WordList.TryLoad(data, out WordList? dictionary) || dictionary.Script != script)
        {
            throw new InvalidOperationException("The word list " + name + " is not a valid word dictionary.");
        }

        return dictionary;
    }
}
