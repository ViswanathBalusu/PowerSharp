// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;

namespace PowerSharp.Text.Unicode;

/// <summary>
/// Unicode normalization (UAX #15, chapter 12 section 6.3, FR-LYT-112 and FR-LYT-117): NFC, NFD, NFKC and NFKD, with the
/// Hangul syllables decomposed and composed by algorithm (Unicode Standard section 3.12).
/// </summary>
/// <remarks>
/// <para>
/// The data are the tables generated from the pinned Unicode Character Database, not <see cref="string.Normalize()"/>: that
/// depends on ICU or NLS, so its result differs between platforms and Unicode versions and fails in invariant-globalization mode.
/// The result of this class depends only on <see cref="UnicodeData.UnicodeVersion"/>.
/// </para>
/// <para>
/// Normalization is for the shaping normalization stage (NFC and NFD) and for text extraction and importers (NFKC and NFKD).
/// The document model never changes its text: do not normalize model text. Text that is already normalized is returned as it is
/// (the same string instance), and ASCII and, for NFC, text below U+0300 is recognized without any table lookup. A surrogate that
/// is not part of a pair is kept unchanged. The work and the memory are linear in the length of the text: runs of combining
/// marks are sorted by combining class with a stable counting sort, so hostile text cannot make normalization quadratic.
/// </para>
/// </remarks>
public static class Normalizer
{
    private const int HangulSyllableBase = 0xAC00;
    private const int HangulLeadBase = 0x1100;
    private const int HangulVowelBase = 0x1161;
    private const int HangulTrailBase = 0x11A7;
    private const int HangulLeadCount = 19;
    private const int HangulVowelCount = 21;
    private const int HangulTrailCount = 28;
    private const int HangulVowelTrailCount = HangulVowelCount * HangulTrailCount;
    private const int HangulSyllableCount = HangulLeadCount * HangulVowelTrailCount;

    /// <summary>The first code point with a non-zero canonical combining class (U+0300 COMBINING GRAVE ACCENT).</summary>
    private const int FirstCombiningMark = 0x0300;

    /// <summary>Runs of combining marks up to this length are sorted by insertion, longer ones by counting.</summary>
    private const int InsertionSortLimit = 32;

    /// <summary>Normalizes text.</summary>
    /// <param name="text">The text, UTF-16.</param>
    /// <param name="form">The normalization form.</param>
    /// <returns>The normalized text; <paramref name="text"/> itself when it is normalized already.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="form"/> is not a defined form.</exception>
    public static string Normalize(string text, UnicodeNormalizationForm form)
    {
        ArgumentNullException.ThrowIfNull(text);
        CheckForm(form);
        if (IsStableByRange(text, form))
        {
            return text;
        }

        PooledBuffer<int> buffer = new(text.Length);
        try
        {
            Process(text, form, ref buffer);
            if (EqualsText(text, buffer.Span))
            {
                return text;
            }

            return string.Create(EncodedLength(buffer.Span), (buffer.Items, buffer.Count), static (chars, state) => Encode(state.Items.AsSpan(0, state.Count), chars));
        }
        finally
        {
            buffer.Dispose();
        }
    }

    /// <summary>Gets whether text is in a normalization form.</summary>
    /// <param name="text">The text, UTF-16.</param>
    /// <param name="form">The normalization form.</param>
    /// <returns><see langword="true"/> when normalizing the text changes nothing.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="form"/> is not a defined form.</exception>
    public static bool IsNormalized(ReadOnlySpan<char> text, UnicodeNormalizationForm form)
    {
        CheckForm(form);
        if (IsStableByRange(text, form))
        {
            return true;
        }

        PooledBuffer<int> buffer = new(text.Length);
        try
        {
            Process(text, form, ref buffer);
            return EqualsText(text, buffer.Span);
        }
        finally
        {
            buffer.Dispose();
        }
    }

    /// <summary>Normalizes text into a buffer.</summary>
    /// <param name="text">The text, UTF-16.</param>
    /// <param name="form">The normalization form.</param>
    /// <param name="destination">Receives the normalized text; it does not overlap <paramref name="text"/>.</param>
    /// <param name="charsWritten">The number of characters written; 0 when the result is <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the normalized text fits <paramref name="destination"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="form"/> is not a defined form.</exception>
    public static bool TryNormalize(ReadOnlySpan<char> text, UnicodeNormalizationForm form, Span<char> destination, out int charsWritten)
    {
        CheckForm(form);
        if (IsStableByRange(text, form))
        {
            charsWritten = 0;
            if (text.Length > destination.Length)
            {
                return false;
            }

            text.CopyTo(destination);
            charsWritten = text.Length;
            return true;
        }

        PooledBuffer<int> buffer = new(text.Length);
        try
        {
            Process(text, form, ref buffer);
            int length = EncodedLength(buffer.Span);
            if (length > destination.Length)
            {
                charsWritten = 0;
                return false;
            }

            Encode(buffer.Span, destination);
            charsWritten = length;
            return true;
        }
        finally
        {
            buffer.Dispose();
        }
    }

    /// <summary>Composes two code points into their primary composite: the canonical composition of UAX #15 including the Hangul syllables.</summary>
    /// <param name="first">The starter.</param>
    /// <param name="second">The code point that follows it.</param>
    /// <param name="composite">The primary composite.</param>
    /// <returns><see langword="true"/> when the two combine.</returns>
    internal static bool TryCompose(int first, int second, out int composite)
    {
        // Hangul: leading consonant + vowel, then LV syllable + trailing consonant.
        int lead = first - HangulLeadBase;
        if ((uint)lead < HangulLeadCount)
        {
            int vowel = second - HangulVowelBase;
            if ((uint)vowel < HangulVowelCount)
            {
                composite = HangulSyllableBase + (((lead * HangulVowelCount) + vowel) * HangulTrailCount);
                return true;
            }

            composite = 0;
            return false;
        }

        int syllable = first - HangulSyllableBase;
        if ((uint)syllable < HangulSyllableCount)
        {
            int trail = second - HangulTrailBase;
            if (syllable % HangulTrailCount == 0 && trail is > 0 and < HangulTrailCount)
            {
                composite = first + trail;
                return true;
            }

            composite = 0;
            return false;
        }

        if (second < FirstCombiningMark)
        {
            composite = 0;
            return false;
        }

        return CompositionPairs.TryGet(first, second, out composite);
    }

    /// <summary>Appends the full decomposition of a code point: canonical, or canonical and compatibility; the code point itself when it has none. The marks are not reordered.</summary>
    /// <param name="codePoint">The code point.</param>
    /// <param name="compatibility"><see langword="true"/> to apply the compatibility mappings too.</param>
    /// <param name="output">Receives the code points.</param>
    internal static void AppendDecomposition(int codePoint, bool compatibility, List<int> output)
    {
        PooledBuffer<int> buffer = new(8);
        try
        {
            AppendDecomposed(codePoint, compatibility, ref buffer);
            foreach (int part in buffer.Span)
            {
                output.Add(part);
            }
        }
        finally
        {
            buffer.Dispose();
        }
    }

    private static void CheckForm(UnicodeNormalizationForm form)
    {
        if ((uint)form > (uint)UnicodeNormalizationForm.Nfkd)
        {
            throw new ArgumentOutOfRangeException(nameof(form), "The normalization form is not defined.");
        }
    }

    /// <summary>Gets whether every character lies in the range that no form changes: below U+0300 for NFC, below U+00C0 for NFD, below U+00A0 for the compatibility forms.</summary>
    private static bool IsStableByRange(ReadOnlySpan<char> text, UnicodeNormalizationForm form)
    {
        char limit = form switch
        {
            UnicodeNormalizationForm.Nfc => (char)FirstCombiningMark,
            UnicodeNormalizationForm.Nfd => (char)0x00C0,
            _ => (char)0x00A0,
        };

        return text.IndexOfAnyExceptInRange((char)0, (char)(limit - 1)) < 0;
    }

    /// <summary>Decomposes, orders and, for NFC and NFKC, composes the text into code points.</summary>
    private static void Process(ReadOnlySpan<char> text, UnicodeNormalizationForm form, ref PooledBuffer<int> buffer)
    {
        bool compatibility = form is UnicodeNormalizationForm.Nfkc or UnicodeNormalizationForm.Nfkd;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            int codePoint = c;
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                codePoint = char.ConvertToUtf32(c, text[i + 1]);
                i++;
            }

            AppendDecomposed(codePoint, compatibility, ref buffer);
        }

        Reorder(buffer.Span);
        if (form is UnicodeNormalizationForm.Nfc or UnicodeNormalizationForm.Nfkc)
        {
            buffer.Truncate(Compose(buffer.Span));
        }
    }

    private static void AppendDecomposed(int codePoint, bool compatibility, ref PooledBuffer<int> buffer)
    {
        // No code point below U+00C0 has a canonical decomposition; below U+00A0 none has a compatibility one either.
        if (codePoint < 0x00A0 || (!compatibility && codePoint < 0x00C0))
        {
            buffer.Add(codePoint);
            return;
        }

        int syllable = codePoint - HangulSyllableBase;
        if ((uint)syllable < HangulSyllableCount)
        {
            buffer.Add(HangulLeadBase + (syllable / HangulVowelTrailCount));
            buffer.Add(HangulVowelBase + ((syllable % HangulVowelTrailCount) / HangulTrailCount));
            int trail = syllable % HangulTrailCount;
            if (trail != 0)
            {
                buffer.Add(HangulTrailBase + trail);
            }

            return;
        }

        UcdDecompositionType type = UnicodeTables.GetDecompositionType(codePoint);
        if (type != UcdDecompositionType.None && (compatibility || type == UcdDecompositionType.Canonical) && UnicodeTables.TryGetDecomposition(codePoint, out ReadOnlySpan<int> mapping))
        {
            foreach (int part in mapping)
            {
                AppendDecomposed(part, compatibility, ref buffer);
            }

            return;
        }

        buffer.Add(codePoint);
    }

    private static int CombiningClass(int codePoint)
    {
        return codePoint < FirstCombiningMark ? 0 : UnicodeTables.GetCanonicalCombiningClass(codePoint);
    }

    /// <summary>Puts every run of characters with a non-zero combining class into canonical order (UAX #15 section 3.11, D109): a stable sort by combining class.</summary>
    internal static void Reorder(Span<int> codePoints)
    {
        int i = 0;
        while (i < codePoints.Length)
        {
            if (CombiningClass(codePoints[i]) == 0)
            {
                i++;
                continue;
            }

            int end = i + 1;
            while (end < codePoints.Length && CombiningClass(codePoints[end]) != 0)
            {
                end++;
            }

            if (end - i > 1)
            {
                SortRun(codePoints[i..end]);
            }

            i = end;
        }
    }

    private static void SortRun(Span<int> run)
    {
        if (run.Length <= InsertionSortLimit)
        {
            for (int i = 1; i < run.Length; i++)
            {
                int value = run[i];
                int valueClass = CombiningClass(value);
                int j = i - 1;
                while (j >= 0 && CombiningClass(run[j]) > valueClass)
                {
                    run[j + 1] = run[j];
                    j--;
                }

                run[j + 1] = value;
            }

            return;
        }

        byte[] classes = ArrayPool<byte>.Shared.Rent(run.Length);
        int[] sorted = ArrayPool<int>.Shared.Rent(run.Length);
        try
        {
            Span<int> starts = stackalloc int[257];
            for (int i = 0; i < run.Length; i++)
            {
                classes[i] = (byte)CombiningClass(run[i]);
                starts[classes[i] + 1]++;
            }

            for (int c = 1; c < starts.Length; c++)
            {
                starts[c] += starts[c - 1];
            }

            for (int i = 0; i < run.Length; i++)
            {
                sorted[starts[classes[i]]++] = run[i];
            }

            sorted.AsSpan(0, run.Length).CopyTo(run);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(classes);
            ArrayPool<int>.Shared.Return(sorted);
        }
    }

    /// <summary>Composes canonically ordered, decomposed text in place (UAX #15 section 3.11, D117 and the composition algorithm).</summary>
    /// <returns>The new length.</returns>
    private static int Compose(Span<int> codePoints)
    {
        int starter = -1;
        int length = 0;
        for (int read = 0; read < codePoints.Length; read++)
        {
            int codePoint = codePoints[read];
            int combiningClass = CombiningClass(codePoint);
            if (starter >= 0)
            {
                // Nothing between the starter and the character blocks it when they are adjacent; otherwise only a non-starter of a lower class does.
                bool blocked = length - 1 != starter && (combiningClass == 0 || CombiningClass(codePoints[length - 1]) >= combiningClass);
                if (!blocked && TryCompose(codePoints[starter], codePoint, out int composite))
                {
                    codePoints[starter] = composite;
                    continue;
                }
            }

            codePoints[length++] = codePoint;
            if (combiningClass == 0)
            {
                starter = length - 1;
            }
        }

        return length;
    }

    private static int EncodedLength(ReadOnlySpan<int> codePoints)
    {
        int length = codePoints.Length;
        foreach (int codePoint in codePoints)
        {
            if (codePoint >= 0x10000)
            {
                length++;
            }
        }

        return length;
    }

    private static void Encode(ReadOnlySpan<int> codePoints, Span<char> destination)
    {
        int index = 0;
        foreach (int codePoint in codePoints)
        {
            if (codePoint >= 0x10000)
            {
                int offset = codePoint - 0x10000;
                destination[index++] = (char)(0xD800 + (offset >> 10));
                destination[index++] = (char)(0xDC00 + (offset & 0x3FF));
            }
            else
            {
                destination[index++] = (char)codePoint;
            }
        }
    }

    private static bool EqualsText(ReadOnlySpan<char> text, ReadOnlySpan<int> codePoints)
    {
        int index = 0;
        foreach (int codePoint in codePoints)
        {
            if (codePoint >= 0x10000)
            {
                int offset = codePoint - 0x10000;
                if (index + 1 >= text.Length || text[index] != (char)(0xD800 + (offset >> 10)) || text[index + 1] != (char)(0xDC00 + (offset & 0x3FF)))
                {
                    return false;
                }

                index += 2;
            }
            else
            {
                if (index >= text.Length || text[index] != (char)codePoint)
                {
                    return false;
                }

                index++;
            }
        }

        return index == text.Length;
    }

    /// <summary>The primary composites: the canonical decompositions of two code points of the generated tables that are not excluded from composition.</summary>
    private static class CompositionPairs
    {
        private static readonly Lazy<Dictionary<long, int>> s_pairs = new(Build);

        public static bool TryGet(int first, int second, out int composite)
        {
            return s_pairs.Value.TryGetValue(((long)first << 21) | (uint)second, out composite);
        }

        private static Dictionary<long, int> Build()
        {
            Dictionary<long, int> pairs = [];
            for (int index = 0; index < UnicodeTables.DecompositionCount; index++)
            {
                int codePoint = UnicodeTables.GetDecompositionAt(index, out ReadOnlySpan<int> mapping);
                if (mapping.Length == 2 && UnicodeTables.GetDecompositionType(codePoint) == UcdDecompositionType.Canonical && !UnicodeTables.IsFullCompositionExclusion(codePoint))
                {
                    pairs.Add(((long)mapping[0] << 21) | (uint)mapping[1], codePoint);
                }
            }

            return pairs;
        }
    }
}
