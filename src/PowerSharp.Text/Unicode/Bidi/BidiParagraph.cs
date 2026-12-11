// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Text;

namespace PowerSharp.Text.Unicode;

/// <summary>A range of UTF-16 code units of a paragraph that is treated as if enclosed in RLE and PDF (FR-LYT-105).</summary>
/// <param name="Start">The UTF-16 index of the first code unit of the range.</param>
/// <param name="Length">The number of UTF-16 code units of the range; an empty range adds nothing.</param>
internal readonly record struct BidiEmbeddingRun(int Start, int Length)
{
    /// <summary>Gets the UTF-16 index after the last code unit of the range.</summary>
    public int End => Start + Length;
}

/// <summary>
/// The bidirectional embedding levels of one paragraph by the Unicode Bidirectional Algorithm, UAX #9 (chapter 12 sections 3.4
/// and 6.8, FR-LYT-102, FR-LYT-103).
/// </summary>
/// <remarks>
/// <para>
/// The text is one paragraph: rule P1 is the caller's job (the layout passes one DrawingML paragraph, with line breaks as
/// U+2028). A paragraph separator inside the text still ends every embedding, override and isolate (rule X8) and takes the
/// paragraph level. The paragraph level comes from the given direction, or from rules P2 and P3 for
/// <see cref="BidiDirection.Auto"/>. Explicit embeddings, overrides and isolates are resolved by rules X1 to X8 with the maximum
/// depth of 125; deeper ones are ignored as the overflow counters of UAX #9 say. Rule X10 forms the isolating run sequences, and
/// in each of them the weak types (W1 to W7), the paired brackets (BD16 and N0, with canonical equivalents), the neutral and
/// isolate types (N1, N2) and the implicit levels (I1, I2) are resolved.
/// </para>
/// <para>
/// A code point that is not valid UTF-16 (an unpaired surrogate) is treated as U+FFFD. Both code units of a surrogate pair get
/// the level of their code point. The characters that rule X9 removes (embedding and override initiators, PDF and BN) take the
/// resolved level of the character before them, or the paragraph level at the start, so that they never split a run of one level.
/// </para>
/// </remarks>
public sealed class BidiParagraph
{
    private readonly byte[] _levels;
    private readonly BidiLineKind[] _kinds;

    private BidiParagraph(byte[] levels, BidiLineKind[] kinds, byte paragraphLevel, bool embeddingOverflow)
    {
        _levels = levels;
        _kinds = kinds;
        ParagraphLevel = paragraphLevel;
        EmbeddingOverflow = embeddingOverflow;
    }

    /// <summary>Gets the resolved embedding level of every UTF-16 code unit of the text.</summary>
    /// <remarks>
    /// These are the levels after rules I1 and I2, from 0 to 126, before the per-line rules: rule L1, which resets trailing white
    /// space, segment and paragraph separators and isolate formatting characters to the paragraph level, applies to each line
    /// after line breaking, together with the reordering of rule L2, in <see cref="ReorderLine"/>.
    /// </remarks>
    public ReadOnlySpan<byte> Levels => _levels;

    /// <summary>Gets the paragraph embedding level: 0 for left to right, 1 for right to left.</summary>
    internal byte ParagraphLevel { get; }

    /// <summary>Gets whether an embedding, override or isolate was ignored because it would exceed the depth of 125 (diagnostic PS1212).</summary>
    internal bool EmbeddingOverflow { get; }

    /// <summary>Resolves the levels of a paragraph.</summary>
    /// <param name="text">The text of the paragraph, UTF-16.</param>
    /// <param name="baseDirection">The paragraph direction, or <see cref="BidiDirection.Auto"/> for rules P2 and P3.</param>
    /// <returns>The paragraph.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="baseDirection"/> is not a defined value.</exception>
    public static BidiParagraph Create(ReadOnlySpan<char> text, BidiDirection baseDirection)
    {
        return Create(text, baseDirection, []);
    }

    /// <summary>Resolves the levels of a paragraph whose runs with an effective right-to-left flag enter as RLE embeddings (FR-LYT-105).</summary>
    /// <param name="text">The text of the paragraph, UTF-16.</param>
    /// <param name="baseDirection">The paragraph direction, or <see cref="BidiDirection.Auto"/> for rules P2 and P3.</param>
    /// <param name="rightToLeftRuns">
    /// The ranges of the runs with <c>a:rtl</c>, in text order and not overlapping; each is resolved as if enclosed in RLE and PDF.
    /// Adjacent runs are separate embeddings. A boundary inside a surrogate pair moves to the end of the pair.
    /// </param>
    /// <returns>The paragraph.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="baseDirection"/> is not a defined value.</exception>
    /// <exception cref="ArgumentException">A run is outside the text, overlaps the run before it or comes before it.</exception>
    internal static BidiParagraph Create(ReadOnlySpan<char> text, BidiDirection baseDirection, ReadOnlySpan<BidiEmbeddingRun> rightToLeftRuns)
    {
        if ((uint)baseDirection > (uint)BidiDirection.Auto)
        {
            throw new ArgumentOutOfRangeException(nameof(baseDirection), baseDirection, "The direction is LeftToRight, RightToLeft or Auto.");
        }

        if (!AreValidRuns(rightToLeftRuns, text.Length))
        {
            throw new ArgumentException("The right-to-left runs must be inside the text, in text order and not overlapping.", nameof(rightToLeftRuns));
        }

        if (text.IsEmpty)
        {
            return new BidiParagraph([], [], baseDirection == BidiDirection.RightToLeft ? (byte)1 : (byte)0, false);
        }

        // One entry per code point, plus a virtual RLE and PDF per right-to-left run.
        int capacity = text.Length + (2 * rightToLeftRuns.Length);
        UcdBidiClass[] classBuffer = ArrayPool<UcdBidiClass>.Shared.Rent(2 * capacity);
        int[] indexBuffer = ArrayPool<int>.Shared.Rent(3 * capacity);
        byte[] levelBuffer = ArrayPool<byte>.Shared.Rent(capacity);
        try
        {
            int count = Classify(text, rightToLeftRuns, classBuffer.AsSpan(0, capacity), indexBuffer.AsSpan(0, capacity), indexBuffer.AsSpan(2 * capacity, capacity), out bool hasBrackets);
            ReadOnlySpan<UcdBidiClass> classes = classBuffer.AsSpan(0, count);
            ReadOnlySpan<int> offsets = indexBuffer.AsSpan(0, count);
            Span<int> matches = indexBuffer.AsSpan(capacity, count);
            ReadOnlySpan<int> brackets = hasBrackets ? indexBuffer.AsSpan(2 * capacity, count) : [];
            Span<UcdBidiClass> types = classBuffer.AsSpan(capacity, count);
            Span<byte> levels = levelBuffer.AsSpan(0, count);

            ExplicitLevels.MatchIsolates(classes, matches);
            byte paragraphLevel = baseDirection switch
            {
                BidiDirection.LeftToRight => 0,
                BidiDirection.RightToLeft => 1,
                _ => ExplicitLevels.GetFirstStrongLevel(classes, matches, 0, count),
            };
            bool overflow = ExplicitLevels.ResolveLevels(classes, matches, paragraphLevel, types, levels);
            ImplicitLevels.Resolve(classes, brackets, matches, paragraphLevel, types, levels);

            byte[] result = new byte[text.Length];
            var kinds = new BidiLineKind[text.Length];
            for (int i = 0; i < count; i++)
            {
                int offset = offsets[i];
                if (offset < 0)
                {
                    continue;
                }

                BidiLineKind kind = LineReordering.GetKind(classes[i]);
                result[offset] = levels[i];
                kinds[offset] = kind;
                if (char.IsHighSurrogate(text[offset]) && offset + 1 < text.Length && char.IsLowSurrogate(text[offset + 1]))
                {
                    result[offset + 1] = levels[i];
                    kinds[offset + 1] = kind | BidiLineKind.LowSurrogate;
                }
            }

            return new BidiParagraph(result, kinds, paragraphLevel, overflow);
        }
        finally
        {
            ArrayPool<UcdBidiClass>.Shared.Return(classBuffer);
            ArrayPool<int>.Shared.Return(indexBuffer);
            ArrayPool<byte>.Shared.Return(levelBuffer);
        }
    }

    /// <summary>Gets the visual order of one line of the paragraph by rules L1 and L2 (FR-LYT-102).</summary>
    /// <param name="start">The UTF-16 index of the first code unit of the line.</param>
    /// <param name="length">The number of UTF-16 code units of the line; the line is the text that line breaking put on one line.</param>
    /// <param name="visualToLogical">
    /// Receives, for each visual position from left to right, the UTF-16 index in the paragraph of the code unit shown there; the
    /// first <paramref name="length"/> entries are written. The two code units of a surrogate pair stay in logical order, whatever
    /// the direction of the run.
    /// </param>
    /// <remarks>
    /// <para>
    /// Rule L1 resets segment separators and paragraph separators, and the white space and isolate formatting characters before
    /// them or at the end of the line, to the paragraph level, then rule L2 reverses every sequence at each level from the highest
    /// down to the lowest odd one. The characters that rule X9 removes are in the result like all others. The work is linear in the
    /// length of the line and does not allocate for lines of up to 128 code units.
    /// </para>
    /// <para>
    /// Rule L4: a character that the result places in a run of an odd level and that has a Bidi_Mirroring_Glyph is shown as that
    /// glyph, or by the font's <c>rtlm</c> feature when it has one.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The line is not inside the text.</exception>
    /// <exception cref="ArgumentException"><paramref name="visualToLogical"/> is shorter than <paramref name="length"/>.</exception>
    public void ReorderLine(int start, int length, Span<int> visualToLogical)
    {
        ValidateLine(start, length);
        if (visualToLogical.Length < length)
        {
            throw new ArgumentException("The destination must hold one index per code unit of the line.", nameof(visualToLogical));
        }

        if (length == 0)
        {
            return;
        }

        byte[]? rented = null;
        Span<byte> levels = length <= 256 ? stackalloc byte[length] : (rented = ArrayPool<byte>.Shared.Rent(length)).AsSpan(0, length);
        try
        {
            GetLineLevels(start, length, levels);
            LineReordering.Reorder(levels, _kinds.AsSpan(start, length), start, visualToLogical);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Gets the levels of one line after rule L1.</summary>
    /// <param name="start">The UTF-16 index of the first code unit of the line.</param>
    /// <param name="length">The number of UTF-16 code units of the line.</param>
    /// <param name="levels">Receives the levels; at least <paramref name="length"/> entries.</param>
    /// <exception cref="ArgumentOutOfRangeException">The line is not inside the text.</exception>
    internal void GetLineLevels(int start, int length, Span<byte> levels)
    {
        ValidateLine(start, length);
        Span<byte> line = levels[..length];
        _levels.AsSpan(start, length).CopyTo(line);
        LineReordering.ApplyL1(_kinds.AsSpan(start, length), ParagraphLevel, line);
    }

    private void ValidateLine(int start, int length)
    {
        if (start < 0 || start > _levels.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(start), start, "The line must start inside the text.");
        }

        if (length < 0 || length > _levels.Length - start)
        {
            throw new ArgumentOutOfRangeException(nameof(length), length, "The line must end inside the text.");
        }
    }

    /// <summary>
    /// Gets the Bidi_Class and the bracket value (<see cref="PairedBrackets.GetBracket"/>) of every code point, with a virtual RLE
    /// before and PDF after every right-to-left run.
    /// </summary>
    /// <returns>The number of entries; <paramref name="offsets"/> holds the UTF-16 index of each, -1 for the virtual ones.</returns>
    private static int Classify(ReadOnlySpan<char> text, ReadOnlySpan<BidiEmbeddingRun> runs, Span<UcdBidiClass> classes, Span<int> offsets, Span<int> brackets, out bool hasBrackets)
    {
        int count = 0;
        int run = 0;
        int runEnd = -1;
        int i = 0;
        hasBrackets = false;
        while (i < text.Length)
        {
            if (runEnd >= 0 && i >= runEnd)
            {
                classes[count] = UcdBidiClass.PopDirectionalFormat;
                brackets[count] = 0;
                offsets[count++] = -1;
                runEnd = -1;
            }

            while (runEnd < 0 && run < runs.Length && runs[run].Start <= i)
            {
                BidiEmbeddingRun next = runs[run++];
                if (next.End > i)
                {
                    classes[count] = UcdBidiClass.RightToLeftEmbedding;
                    brackets[count] = 0;
                    offsets[count++] = -1;
                    runEnd = next.End;
                }
            }

            int codePoint = text[i];
            int consumed = 1;
            if (char.IsSurrogate(text[i]))
            {
                Rune.DecodeFromUtf16(text[i..], out Rune rune, out consumed);
                codePoint = rune.Value;
            }

            UcdBidiClass bidiClass = UnicodeTables.GetBidiClass(codePoint);
            int bracket = bidiClass == UcdBidiClass.OtherNeutral ? PairedBrackets.GetBracket(codePoint) : 0;
            hasBrackets |= bracket != 0;
            classes[count] = bidiClass;
            brackets[count] = bracket;
            offsets[count++] = i;
            i += consumed;
        }

        if (runEnd >= 0)
        {
            classes[count] = UcdBidiClass.PopDirectionalFormat;
            brackets[count] = 0;
            offsets[count++] = -1;
        }

        return count;
    }

    private static bool AreValidRuns(ReadOnlySpan<BidiEmbeddingRun> runs, int textLength)
    {
        int previousEnd = 0;
        foreach (BidiEmbeddingRun run in runs)
        {
            if (run.Start < previousEnd || run.Length < 0 || run.Start > textLength - run.Length)
            {
                return false;
            }

            previousEnd = run.End;
        }

        return true;
    }
}
