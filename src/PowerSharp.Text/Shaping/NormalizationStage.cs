// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Shaping;

/// <summary>
/// The normalization stage of shaping (chapter 12 section 6.10.1, step 1; FR-LYT-141): splits the item into grapheme clusters
/// (UAX #29), decomposes each cluster canonically (UAX #15) and recomposes it as far as the face has glyphs for the composites, so
/// that precomposed or decomposed glyphs are used as the font provides them. It fills the buffer with one entry per resulting
/// character, each with the cluster of the grapheme it belongs to (FR-LYT-149).
/// </summary>
/// <remarks>
/// <para>For each grapheme cluster the stage chooses among three canonically equivalent sequences:</para>
/// <list type="number">
/// <item><description>
/// The font-aware recomposition: the canonical decomposition of the cluster in canonical order, then the composition algorithm of
/// UAX #15 that only accepts a primary composite the face maps. A character whose canonical decomposition is a singleton (CJK
/// compatibility ideographs, U+212B ANGSTROM SIGN, U+2126 OHM SIGN and others) is not decomposed when the face maps it: composition
/// never restores a singleton, and a font that encodes one means its own glyph.
/// </description></item>
/// <item><description>The NFC form of the cluster, for a font that maps a composite but not the intermediate composite that step 1 needs.</description></item>
/// <item><description>The cluster as written.</description></item>
/// </list>
/// <para>
/// The first sequence with the fewest characters the face does not map wins; default-ignorable characters (variation selectors,
/// joiners) are not counted, since they never need a glyph. A cluster of one character without a canonical decomposition, the
/// common case, is taken as it is. A surrogate code unit that is not part of a pair becomes U+FFFD. The work is linear in the length
/// of the item: canonical reordering sorts long runs of marks by counting.
/// </para>
/// <para>
/// Other normalization modes of the complex-script shapers (chapter 12 section 6.10.1 calls the stage shaper-dependent) are added
/// with those shapers.
/// </para>
/// </remarks>
internal static class NormalizationStage
{
    private const int HangulSyllableFirst = 0xAC00;
    private const int HangulSyllableLast = 0xD7A3;

    /// <summary>Fills the buffer with the normalized characters of an item.</summary>
    /// <param name="buffer">The empty buffer.</param>
    /// <param name="face">The face whose character map decides the recomposition.</param>
    /// <param name="item">The text of the item.</param>
    /// <param name="itemStart">The UTF-16 index of the item in the context text, which cluster values count from.</param>
    /// <returns><see langword="false"/> when the buffer reached <see cref="ShapingBuffer.MaxLength"/>; the characters that fit were added.</returns>
    public static bool Run(ShapingBuffer buffer, FontFace face, ReadOnlySpan<char> item, int itemStart)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(face);
        var work = new Work(face);
        try
        {
            int position = 0;
            while (position < item.Length)
            {
                int end = GraphemeEnumerator.NextBoundary(item, position);
                if (!AddCluster(buffer, work, item[position..end], itemStart + position))
                {
                    return false;
                }

                position = end;
            }

            return true;
        }
        finally
        {
            work.Dispose();
        }
    }

    private static bool AddCluster(ShapingBuffer buffer, Work work, ReadOnlySpan<char> cluster, int clusterIndex)
    {
        // The cluster as written, with unpaired surrogates as U+FFFD.
        work.Original.Truncate(0);
        for (int i = 0; i < cluster.Length;)
        {
            work.Original.Add(GraphemeEnumerator.Decode(cluster, i, out int length));
            i += length;
        }

        if (work.Original.Count == 1 && !HasCanonicalDecomposition(work.Original.Span[0]))
        {
            return buffer.TryAdd(work.Original.Span[0], clusterIndex);
        }

        // 1. The font-aware recomposition.
        work.Recomposed.Truncate(0);
        foreach (int codePoint in work.Original.Span)
        {
            if (!HasCanonicalDecomposition(codePoint) || (IsSingleton(codePoint) && work.Face.TryGetGlyph(codePoint, out _)))
            {
                work.Recomposed.Add(codePoint);
                continue;
            }

            work.Decomposition.Clear();
            Normalizer.AppendDecomposition(codePoint, compatibility: false, work.Decomposition);
            foreach (int part in work.Decomposition)
            {
                work.Recomposed.Add(part);
            }
        }

        Normalizer.Reorder(work.Recomposed.Span);
        work.Recomposed.Truncate(ComposeForFace(work.Recomposed.Span, work.Face));
        int missing = CountMissing(work.Recomposed.Span, work.Face);
        if (missing == 0)
        {
            return Add(buffer, work.Recomposed.Span, clusterIndex);
        }

        // 2. NFC; 3. the cluster as written. Ties keep the earlier candidate.
        ReadOnlySpan<int> best = work.Recomposed.Span;
        if (TryComposeNfc(cluster, work))
        {
            int nfcMissing = CountMissing(work.Nfc.Span, work.Face);
            if (nfcMissing < missing)
            {
                best = work.Nfc.Span;
                missing = nfcMissing;
            }
        }

        if (CountMissing(work.Original.Span, work.Face) < missing)
        {
            best = work.Original.Span;
        }

        return Add(buffer, best, clusterIndex);
    }

    private static bool Add(ShapingBuffer buffer, ReadOnlySpan<int> codePoints, int clusterIndex)
    {
        foreach (int codePoint in codePoints)
        {
            if (!buffer.TryAdd(codePoint, clusterIndex))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gets whether a code point has a canonical decomposition (including the algorithmic one of Hangul syllables).</summary>
    private static bool HasCanonicalDecomposition(int codePoint)
    {
        // No code point below U+00C0 has a canonical decomposition.
        return codePoint >= 0x00C0
            && ((codePoint is >= HangulSyllableFirst and <= HangulSyllableLast) || UnicodeTables.GetDecompositionType(codePoint) == UcdDecompositionType.Canonical);
    }

    /// <summary>Gets whether the canonical decomposition mapping of a code point is a single code point.</summary>
    private static bool IsSingleton(int codePoint)
    {
        return UnicodeTables.GetDecompositionType(codePoint) == UcdDecompositionType.Canonical
            && UnicodeTables.TryGetDecomposition(codePoint, out ReadOnlySpan<int> mapping)
            && mapping.Length == 1;
    }

    /// <summary>
    /// Composes canonically ordered, decomposed characters in place by the composition algorithm of UAX #15, accepting a primary
    /// composite only when the face maps it.
    /// </summary>
    /// <returns>The new length.</returns>
    private static int ComposeForFace(Span<int> codePoints, FontFace face)
    {
        int starter = -1;
        int length = 0;
        for (int read = 0; read < codePoints.Length; read++)
        {
            int codePoint = codePoints[read];
            int combiningClass = UnicodeTables.GetCanonicalCombiningClass(codePoint);
            if (starter >= 0)
            {
                // Adjacent to the starter nothing blocks; otherwise a character of class 0 or of a class not lower than this one does.
                bool blocked = length - 1 != starter && (combiningClass == 0 || UnicodeTables.GetCanonicalCombiningClass(codePoints[length - 1]) >= combiningClass);
                if (!blocked && Normalizer.TryCompose(codePoints[starter], codePoint, out int composite) && face.TryGetGlyph(composite, out _))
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

    private static bool TryComposeNfc(ReadOnlySpan<char> cluster, Work work)
    {
        // NFC expands UTF-16 text at most three times (UAX #15, "Design goals": maximum expansion factors); TryNormalize says when it does not fit.
        int capacity = (cluster.Length * 4) + 4;
        char[] chars = ArrayPool<char>.Shared.Rent(capacity);
        try
        {
            if (!Normalizer.TryNormalize(cluster, UnicodeNormalizationForm.Nfc, chars, out int written))
            {
                return false;
            }

            work.Nfc.Truncate(0);
            ReadOnlySpan<char> normalized = chars.AsSpan(0, written);
            for (int i = 0; i < normalized.Length;)
            {
                work.Nfc.Add(GraphemeEnumerator.Decode(normalized, i, out int length));
                i += length;
            }

            return true;
        }
        finally
        {
            ArrayPool<char>.Shared.Return(chars);
        }
    }

    /// <summary>Counts the characters the face has no glyph for, not counting default-ignorable ones.</summary>
    private static int CountMissing(ReadOnlySpan<int> codePoints, FontFace face)
    {
        int missing = 0;
        foreach (int codePoint in codePoints)
        {
            if (!UnicodeTables.IsDefaultIgnorableCodePoint(codePoint) && !face.TryGetGlyph(codePoint, out _))
            {
                missing++;
            }
        }

        return missing;
    }

    /// <summary>The scratch space of one run of the stage.</summary>
    private sealed class Work : IDisposable
    {
        public Work(FontFace face)
        {
            Face = face;
            Original = new PooledBuffer<int>(16);
            Recomposed = new PooledBuffer<int>(16);
            Nfc = new PooledBuffer<int>(16);
        }

        public FontFace Face { get; }

        // Fields, not properties: the buffers are mutable structs that must be changed in place.
        public PooledBuffer<int> Original;

        public PooledBuffer<int> Recomposed;

        public PooledBuffer<int> Nfc;

        public List<int> Decomposition { get; } = [];

        public void Dispose()
        {
            Original.Dispose();
            Recomposed.Dispose();
            Nfc.Dispose();
        }
    }
}
