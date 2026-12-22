// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace PowerSharp.Diffing;

/// <summary>
/// The content similarity of diff matching (spec 40 section 6, FR-ENH-002): a weighted score from 0 to 1 of the text Jaccard similarity on
/// word 3-shingles (weight 0.5), the geometry overlap IoU (0.3) and the kind and style equality (0.2) of two elements.
/// </summary>
/// <remarks>
/// <para>
/// An element is described by its <see cref="Features"/>, built once with a <see cref="FeatureBuilder"/>: the distinct hashes of its word
/// shingles, the multiset of its kind and style tokens and an occupancy grid of its geometry. Every part is a set or a bit field, so the
/// score of a pair needs no allocation and depends only on the two feature values, never on hash or enumeration order.
/// </para>
/// <para>
/// The parts are: the Jaccard index |A ∩ B| / |A ∪ B| of the shingle sets; the intersection over union of the occupancy grids (the cells
/// that both elements cover over the cells that either covers); and the multiset Jaccard index (sum of the smaller counts over the sum of the
/// larger counts) of the kind and style tokens, which is 1 when the elements have the same tokens and, for elements with one token each, is
/// exactly the equality of the two tokens. Two empty sets are equal, so each part is 1 when both elements have nothing of that part.
/// </para>
/// <para>
/// The arithmetic is IEEE double on integer counts, which gives the same bits on every platform. A score within
/// <see cref="Tolerance"/> below the threshold counts as at it (<see cref="MeetsThreshold(double, double)"/>), so a pair whose exact score
/// is the threshold is accepted even when the decimal weights round the sum down.
/// </para>
/// </remarks>
internal static class Similarity
{
    /// <summary>The weight of the text part.</summary>
    internal const double TextWeight = 0.5;

    /// <summary>The weight of the geometry part.</summary>
    internal const double GeometryWeight = 0.3;

    /// <summary>The weight of the kind and style part.</summary>
    internal const double KindWeight = 0.2;

    /// <summary>How far below the threshold a score may be and still meet it: the rounding of the weighted sum, never a real difference.</summary>
    internal const double Tolerance = 1e-9;

    /// <summary>The number of words in a shingle.</summary>
    internal const int ShingleLength = 3;

    /// <summary>The number of cells on each side of the occupancy grid.</summary>
    internal const int GridSize = 32;

    // The grid has GridSize rows of GridSize bits, two rows to a word.
    private const int GridWords = GridSize * GridSize / 64;

    private const ulong FnvOffset = 0xCBF29CE484222325;
    private const ulong FnvPrime = 0x00000100000001B3;
    private const ulong MixMultiplier = 0x9E3779B97F4A7C15;

    /// <summary>Computes the weighted similarity of two elements.</summary>
    /// <param name="a">The features of the first element.</param>
    /// <param name="b">The features of the second element.</param>
    /// <returns>The score from 0 to 1; 1 for elements with equal features.</returns>
    internal static double Score(Features a, Features b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        return Combine(Jaccard(a.Shingles, b.Shingles), GridIoU(a.Grid, b.Grid), MultisetJaccard(a.KindTokens, b.KindTokens));
    }

    /// <summary>
    /// Computes the similarity of two elements when it can meet a threshold, and skips the text comparison when even identical text could not
    /// lift the score to it (the size filter: the Jaccard index of sets of sizes <i>m</i> ≤ <i>n</i> is at most <i>m</i> / <i>n</i>).
    /// </summary>
    /// <param name="a">The features of the first element.</param>
    /// <param name="b">The features of the second element.</param>
    /// <param name="threshold">The least score that is accepted.</param>
    /// <param name="score">The score when it meets the threshold, otherwise 0.</param>
    /// <returns><see langword="true"/> when the score meets the threshold (<see cref="MeetsThreshold(double, double)"/>).</returns>
    internal static bool TryScore(Features a, Features b, double threshold, out double score)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        double geometry = GridIoU(a.Grid, b.Grid);
        double kind = MultisetJaccard(a.KindTokens, b.KindTokens);
        if (!MeetsThreshold(Combine(JaccardBound(a.Shingles.Length, b.Shingles.Length), geometry, kind), threshold))
        {
            score = 0;
            return false;
        }

        score = Combine(Jaccard(a.Shingles, b.Shingles), geometry, kind);
        if (MeetsThreshold(score, threshold))
        {
            return true;
        }

        score = 0;
        return false;
    }

    /// <summary>Tells whether a score meets a threshold: it is at least the threshold less <see cref="Tolerance"/>.</summary>
    /// <param name="score">The score.</param>
    /// <param name="threshold">The threshold.</param>
    /// <returns><see langword="true"/> when the pair is accepted.</returns>
    internal static bool MeetsThreshold(double score, double threshold)
    {
        return score >= threshold - Tolerance;
    }

    /// <summary>The Jaccard index of two sets given as ascending arrays without duplicates; 1 when both are empty.</summary>
    /// <param name="a">The first set.</param>
    /// <param name="b">The second set.</param>
    /// <returns>|A ∩ B| / |A ∪ B|.</returns>
    internal static double Jaccard(ReadOnlySpan<ulong> a, ReadOnlySpan<ulong> b)
    {
        return SortedJaccard(a, b);
    }

    /// <summary>
    /// The multiset Jaccard index of two multisets given as ascending arrays with repeats: the sum of the smaller counts of each value over the
    /// sum of the larger counts; 1 when both are empty.
    /// </summary>
    /// <param name="a">The first multiset.</param>
    /// <param name="b">The second multiset.</param>
    /// <returns>The index from 0 to 1.</returns>
    internal static double MultisetJaccard(ReadOnlySpan<int> a, ReadOnlySpan<int> b)
    {
        return SortedJaccard(a, b);
    }

    /// <summary>The intersection over union of two occupancy grids; 1 when neither covers a cell.</summary>
    /// <param name="a">The first grid.</param>
    /// <param name="b">The second grid.</param>
    /// <returns>The cells both cover over the cells either covers.</returns>
    internal static double GridIoU(ReadOnlySpan<ulong> a, ReadOnlySpan<ulong> b)
    {
        int both = 0;
        int either = 0;
        for (int k = 0; k < GridWords; k++)
        {
            both += BitOperations.PopCount(a[k] & b[k]);
            either += BitOperations.PopCount(a[k] | b[k]);
        }

        return either == 0 ? 1.0 : (double)both / either;
    }

    /// <summary>Weighs the three parts of a score.</summary>
    /// <param name="text">The text part, from 0 to 1.</param>
    /// <param name="geometry">The geometry part.</param>
    /// <param name="kind">The kind and style part.</param>
    /// <returns>The weighted sum.</returns>
    // The same expression for the bound and the score, so a pair whose bound is its score is never pruned by rounding.
    internal static double Combine(double text, double geometry, double kind)
    {
        return (TextWeight * text) + (GeometryWeight * geometry) + (KindWeight * kind);
    }

    // The merge of two ascending arrays matches equal values one to one, so it counts the common elements of two sets and the smaller count
    // of each value of two multisets alike; every element is in the union once, matched or not.
    private static double SortedJaccard<T>(ReadOnlySpan<T> a, ReadOnlySpan<T> b)
        where T : struct, IComparable<T>
    {
        if (a.Length == 0 && b.Length == 0)
        {
            return 1.0;
        }

        int common = 0;
        int i = 0;
        int j = 0;
        while (i < a.Length && j < b.Length)
        {
            int order = a[i].CompareTo(b[j]);
            if (order == 0)
            {
                common++;
                i++;
                j++;
            }
            else if (order < 0)
            {
                i++;
            }
            else
            {
                j++;
            }
        }

        return (double)common / (a.Length + b.Length - common);
    }

    private static double JaccardBound(int sizeA, int sizeB)
    {
        if (sizeA == 0 && sizeB == 0)
        {
            return 1.0;
        }

        return (double)Math.Min(sizeA, sizeB) / Math.Max(sizeA, sizeB);
    }

    private static ulong Mix(ulong hash, ulong value)
    {
        hash = (hash ^ value) * MixMultiplier;
        return hash ^ (hash >> 29);
    }

    /// <summary>
    /// The features of one element for <see cref="Score(Features, Features)"/>. Immutable; built by <see cref="FeatureBuilder"/>.
    /// </summary>
    internal sealed class Features
    {
        private readonly ulong[] _shingles;
        private readonly int[] _kindTokens;
        private readonly ulong[] _grid;

        internal Features(ulong[] shingles, int[] kindTokens, ulong[] grid)
        {
            _shingles = shingles;
            _kindTokens = kindTokens;
            _grid = grid;
        }

        /// <summary>Gets the distinct hashes of the word shingles, ascending.</summary>
        internal ReadOnlySpan<ulong> Shingles => _shingles;

        /// <summary>Gets the kind and style tokens, ascending, with repeats.</summary>
        internal ReadOnlySpan<int> KindTokens => _kindTokens;

        /// <summary>Gets the occupancy grid: <see cref="GridSize"/> rows of <see cref="GridSize"/> bits, two rows to a word.</summary>
        internal ReadOnlySpan<ulong> Grid => _grid;
    }

    /// <summary>
    /// Collects the text, kind and style tokens and boxes of an element and builds its <see cref="Features"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Text is split into words: a word is a run of letters, digits and combining marks, and each CJK ideograph, Hangul or Kana code point
    /// is a word of its own, since the core has no dictionary segmentation; everything else separates words. A shingle is
    /// <see cref="ShingleLength"/> consecutive words of one <see cref="AddText(string)"/> call, so shingles never join two text bodies; a
    /// text of one or two words gives one shorter shingle, so short titles still count. Words are hashed with 64-bit FNV-1a over their code
    /// points (upper-cased with the invariant rules when the comparison ignores case) and shingles by mixing the word hashes in order.
    /// </para>
    /// <para>
    /// A box covers the grid cells whose centres lie inside it, with the grid laid over the element's area (the slide size for a slide);
    /// the test is exact integer arithmetic on EMU. Parts of a box outside the area cover nothing, and an empty box covers nothing.
    /// </para>
    /// </remarks>
    internal sealed class FeatureBuilder
    {
        private readonly bool _caseSensitive;
        private readonly long _width;
        private readonly long _height;
        private readonly List<ulong> _shingles = [];
        private readonly List<int> _kindTokens = [];
        private readonly ulong[] _grid = new ulong[GridWords];
        private readonly List<ulong> _words = [];

        /// <summary>Creates a builder.</summary>
        /// <param name="caseSensitive">Whether words that differ only in letter case are different.</param>
        /// <param name="width">The width of the area the grid covers, in EMU; boxes are ignored when it is not positive.</param>
        /// <param name="height">The height of the area the grid covers, in EMU; boxes are ignored when it is not positive.</param>
        internal FeatureBuilder(bool caseSensitive, long width, long height)
        {
            _caseSensitive = caseSensitive;
            _width = width;
            _height = height;
        }

        /// <summary>Adds the shingles of one text, for example the agent text of one text body.</summary>
        /// <param name="text">The text.</param>
        internal void AddText(string text)
        {
            ArgumentNullException.ThrowIfNull(text);
            _words.Clear();
            ulong word = FnvOffset;
            bool inWord = false;
            int index = 0;
            while (index < text.Length)
            {
                if (Rune.DecodeFromUtf16(text.AsSpan(index), out Rune rune, out int consumed) != System.Buffers.OperationStatus.Done)
                {
                    rune = Rune.ReplacementChar;
                    consumed = 1;
                }

                index += consumed;
                if (IsSingleWord(rune.Value))
                {
                    if (inWord)
                    {
                        _words.Add(word);
                        inWord = false;
                    }

                    _words.Add(HashCodePoint(FnvOffset, rune));
                    continue;
                }

                if (IsWordPart(rune))
                {
                    word = HashCodePoint(inWord ? word : FnvOffset, rune);
                    inWord = true;
                }
                else if (inWord)
                {
                    _words.Add(word);
                    inWord = false;
                }
            }

            if (inWord)
            {
                _words.Add(word);
            }

            AddShingles();
        }

        /// <summary>Adds one kind or style token, for example a shape kind with its placeholder type.</summary>
        /// <param name="token">The token.</param>
        internal void AddKindToken(int token)
        {
            _kindTokens.Add(token);
        }

        /// <summary>Adds the box of a part of the element, in EMU in the coordinates of the area.</summary>
        /// <param name="x">The left edge.</param>
        /// <param name="y">The top edge.</param>
        /// <param name="width">The width; a box that is not positive in both directions covers nothing.</param>
        /// <param name="height">The height.</param>
        internal void AddBox(long x, long y, long width, long height)
        {
            if (_width <= 0 || _height <= 0 || width <= 0 || height <= 0)
            {
                return;
            }

            uint columns = CoveredCells(x, width, _width);
            if (columns == 0)
            {
                return;
            }

            for (int row = 0; row < GridSize; row++)
            {
                if (IsCentreInside(row, y, height, _height))
                {
                    _grid[row >> 1] |= (ulong)columns << ((row & 1) * GridSize);
                }
            }
        }

        /// <summary>Builds the features of what was added.</summary>
        /// <returns>The features; the builder can still be used, and later additions do not change them.</returns>
        internal Features Build()
        {
            ulong[] shingles = [.. _shingles];
            Array.Sort(shingles);
            int distinct = 0;
            for (int k = 0; k < shingles.Length; k++)
            {
                if (distinct == 0 || shingles[k] != shingles[distinct - 1])
                {
                    shingles[distinct++] = shingles[k];
                }
            }

            Array.Resize(ref shingles, distinct);
            int[] tokens = [.. _kindTokens];
            Array.Sort(tokens);
            return new Features(shingles, tokens, (ulong[])_grid.Clone());
        }

        // Cell k of a side of length "extent" has its centre at (2k + 1) * extent / (2 * GridSize); it is inside [start, start + length)
        // when 2 * GridSize * start <= (2k + 1) * extent < 2 * GridSize * (start + length). Int128 keeps every product exact.
        private static bool IsCentreInside(int cell, long start, long length, long extent)
        {
            Int128 centre = (Int128)((2 * cell) + 1) * extent;
            Int128 low = (Int128)(2 * GridSize) * start;
            Int128 high = (Int128)(2 * GridSize) * ((Int128)start + length);
            return low <= centre && centre < high;
        }

        private static uint CoveredCells(long start, long length, long extent)
        {
            uint mask = 0;
            for (int column = 0; column < GridSize; column++)
            {
                if (IsCentreInside(column, start, length, extent))
                {
                    mask |= 1u << column;
                }
            }

            return mask;
        }

        // CJK ideographs, Hangul and Kana have no spaces between words; each code point is a word (as in the word diff of T40.01.05).
        private static bool IsSingleWord(int c)
        {
            return c is (>= 0x1100 and <= 0x11FF) // Hangul Jamo
                or (>= 0x3040 and <= 0x30FF) // Hiragana, Katakana
                or (>= 0x3130 and <= 0x318F) // Hangul Compatibility Jamo
                or (>= 0x31F0 and <= 0x31FF) // Katakana Phonetic Extensions
                or (>= 0x3400 and <= 0x4DBF) // CJK Unified Ideographs Extension A
                or (>= 0x4E00 and <= 0x9FFF) // CJK Unified Ideographs
                or (>= 0xA960 and <= 0xA97F) // Hangul Jamo Extended-A
                or (>= 0xAC00 and <= 0xD7FF) // Hangul Syllables, Hangul Jamo Extended-B
                or (>= 0xF900 and <= 0xFAFF) // CJK Compatibility Ideographs
                or (>= 0xFF66 and <= 0xFF9F) // Halfwidth Katakana
                or (>= 0x20000 and <= 0x3FFFF); // CJK Unified Ideographs Extensions B and later, Compatibility Supplement
        }

        private static bool IsWordPart(Rune rune)
        {
            if (Rune.IsLetterOrDigit(rune))
            {
                return true;
            }

            UnicodeCategory category = Rune.GetUnicodeCategory(rune);
            return category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;
        }

        private ulong HashCodePoint(ulong hash, Rune rune)
        {
            int value = _caseSensitive ? rune.Value : Rune.ToUpperInvariant(rune).Value;
            return (hash ^ (uint)value) * FnvPrime;
        }

        private void AddShingles()
        {
            int count = _words.Count;
            if (count == 0)
            {
                return;
            }

            if (count < ShingleLength)
            {
                _shingles.Add(HashShingle(0, count));
                return;
            }

            for (int start = 0; start + ShingleLength <= count; start++)
            {
                _shingles.Add(HashShingle(start, ShingleLength));
            }
        }

        // The number of words goes in first, so a shingle of one or two words never equals a longer one by accident of the mixing.
        private ulong HashShingle(int start, int length)
        {
            ulong hash = Mix(FnvOffset, (ulong)length);
            for (int k = 0; k < length; k++)
            {
                hash = Mix(hash, _words[start + k]);
            }

            return hash;
        }
    }
}
