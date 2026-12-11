// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Ccitt;

/// <summary>How decoding one two-dimensionally coded row with <see cref="CcittTwoDimensional.DecodeRow"/> ended.</summary>
internal enum CcittTwoDimensionalResult
{
    /// <summary>The row is complete (a0 reached the end of the row).</summary>
    Complete = 0,

    /// <summary>The data ends inside the row; the reader stands at the end of the data.</summary>
    Truncated = 1,

    /// <summary>The bits are no mode code, or a mode places a1 left of a0 or a run does not fit the row; the reader stands on them.</summary>
    InvalidCode = 2,

    /// <summary>A run reaches past the width of the row; the reader stands on the code of the run.</summary>
    RowTooLong = 3,

    /// <summary>An EOL (or fill bits) comes before the row is complete; the reader stands on it.</summary>
    RowTooShort = 4,

    /// <summary>
    /// The extension prefix of ITU-T T.6 section 2.2.4 was read: the uncompressed mode (<c>0000001111</c>) or a reserved extension. The
    /// reader stands on the first bit of the prefix.
    /// </summary>
    UnsupportedExtension = 5,
}

/// <summary>
/// The changing elements of a row (ITU-T T.4 section 4.2.1): the positions of the pixels whose colour differs from the pixel before them,
/// where the pixel before the first is white. The elements are strictly increasing and below the width of the row; element 0, 2, 4 and so
/// on start a black run, element 1, 3, 5 and so on start a white run, and a black run without a closing element ends at the row end.
/// </summary>
/// <remarks>
/// The storage grows with the elements that are added, never beyond what the data holds, so a huge declared width allocates nothing by
/// itself.
/// </remarks>
internal sealed class CcittChangingElements
{
    private const int InitialCapacity = 32;

    private int[] _items = new int[InitialCapacity];

    private int _count;

    /// <summary>Gets the number of changing elements.</summary>
    internal int Count => _count;

    /// <summary>Gets an element.</summary>
    /// <param name="index">The index, 0 to <see cref="Count"/> − 1.</param>
    internal int this[int index] => _items[index];

    /// <summary>Removes all elements.</summary>
    internal void Clear()
    {
        _count = 0;
    }

    /// <summary>
    /// Adds the position of the next change. A position equal to the last element ends a run of no pixels, so the two cancel and the last
    /// element is removed instead.
    /// </summary>
    /// <param name="position">The position, not below the last element.</param>
    /// <returns>False when the storage cannot grow any more (impossible for any row that fits in memory).</returns>
    internal bool Add(int position)
    {
        if (_count > 0 && _items[_count - 1] == position)
        {
            _count--;
            return true;
        }

        if (_count == _items.Length)
        {
            if (_items.Length >= Array.MaxLength)
            {
                return false;
            }

            Array.Resize(ref _items, (int)Math.Min((long)_items.Length * 2, Array.MaxLength));
        }

        _items[_count++] = position;
        return true;
    }

    /// <summary>Gets an element, or the width of the row for an index past the last element (the end of the reference line).</summary>
    /// <param name="index">The index, not negative.</param>
    /// <param name="columns">The width of the row.</param>
    /// <returns>The element, or <paramref name="columns"/>.</returns>
    internal int GetOrEnd(int index, int columns)
    {
        return index < _count ? _items[index] : columns;
    }
}

/// <summary>
/// Decodes one row of the two-dimensional codings, ITU-T T.4 section 4.2 (Group 3 two-dimensional, READ) and ITU-T T.6 section 2.2
/// (Group 4, MMR), against a reference line of changing elements (FR-IMG-345, FR-IMG-347).
/// </summary>
/// <remarks>
/// <para>
/// The row is decoded from a0, the last changing element or pass-mode position, which starts at an imaginary white pixel before the row
/// (−1). b1 is the first changing element of the reference line right of a0 whose colour is the opposite of a0's, b2 the next one; both are
/// the width of the row when the reference line has none. Pass mode moves a0 to b2; a vertical mode puts the next changing element a1 at b1
/// plus an offset of −3 to +3 and flips the colour; horizontal mode reads two run lengths of alternating colour, the first in a0's colour
/// measured from a0 (from the first pixel at the start of the row), and puts a1 and a2 at their ends.
/// </para>
/// <para>
/// A mode that puts a changing element left of a0, or a run that ends right of the row, is damage. Every mode consumes at least one bit, so
/// the work is linear in the size of the data.
/// </para>
/// </remarks>
internal static class CcittTwoDimensional
{
    // The 3 bits that follow the 7-bit extension prefix (the longest mode code); the prefix is only looked at, never consumed.
    private const int ExtensionBits = 3;

    /// <summary>
    /// Decodes one row. The changing elements of the row are collected in <paramref name="current"/> (cleared first) so that the caller can
    /// draw them with <see cref="Render"/> and use them as the reference line of the next row.
    /// </summary>
    /// <param name="reader">The reader, positioned on the first mode code of the row; moved past the row on <see cref="CcittTwoDimensionalResult.Complete"/>.</param>
    /// <param name="columns">The width of the row in pixels, at least 1.</param>
    /// <param name="reference">The changing elements of the reference line (the previous row; empty for the imaginary white line).</param>
    /// <param name="current">Receives the changing elements of the row.</param>
    /// <param name="decodedPixels">The number of pixels from the left that are decoded: <paramref name="columns"/> for a complete row, else where decoding stopped.</param>
    /// <returns>How the row ended.</returns>
    internal static CcittTwoDimensionalResult DecodeRow(
        ref CcittBitReader reader,
        int columns,
        CcittChangingElements reference,
        CcittChangingElements current,
        out int decodedPixels)
    {
        current.Clear();
        int a0 = -1;
        bool black = false;
        int cursor = 0;
        while (a0 < columns)
        {
            // The first reference element right of a0 is at the cursor (a0 never moves left); b1 is the one of the opposite colour.
            while (cursor < reference.Count && reference[cursor] <= a0)
            {
                cursor++;
            }

            int index = cursor + ((((cursor & 1) == 1) == black) ? 0 : 1);
            int b1 = reference.GetOrEnd(index, columns);
            int b2 = reference.GetOrEnd(index + 1, columns);

            long modeStart = reader.Position;
            CcittCodeStatus status = CcittCodes.TryReadMode(ref reader, out CcittMode mode);
            if (status != CcittCodeStatus.Ok)
            {
                decodedPixels = Math.Max(a0, 0);
                return status == CcittCodeStatus.EndOfData ? CcittTwoDimensionalResult.Truncated : ClassifyModeFailure(reader);
            }

            switch (mode)
            {
                case CcittMode.Pass:
                    a0 = b2;
                    break;

                case CcittMode.Horizontal:
                    CcittTwoDimensionalResult horizontal = ReadHorizontal(ref reader, columns, current, ref a0, ref black);
                    if (horizontal != CcittTwoDimensionalResult.Complete)
                    {
                        decodedPixels = Math.Max(a0, 0);
                        return horizontal;
                    }

                    break;

                case CcittMode.Extension:
                    _ = reader.TrySeek(modeStart);
                    decodedPixels = Math.Max(a0, 0);
                    return reader.BitsRemaining < CcittCodes.MaxModeCodeLength + ExtensionBits
                        ? CcittTwoDimensionalResult.Truncated
                        : CcittTwoDimensionalResult.UnsupportedExtension;

                default:
                    int a1 = b1 + CcittCodes.GetVerticalOffset(mode);
                    if (a1 < a0 || a1 < 0 || a1 > columns)
                    {
                        _ = reader.TrySeek(modeStart);
                        decodedPixels = Math.Max(a0, 0);
                        return a1 > columns ? CcittTwoDimensionalResult.RowTooLong : CcittTwoDimensionalResult.InvalidCode;
                    }

                    if (a1 < columns && !current.Add(a1))
                    {
                        decodedPixels = Math.Max(a0, 0);
                        return CcittTwoDimensionalResult.InvalidCode;
                    }

                    a0 = a1;
                    black = !black;
                    break;
            }
        }

        decodedPixels = columns;
        return CcittTwoDimensionalResult.Complete;
    }

    /// <summary>
    /// Sets the black pixels of a row from its changing elements.
    /// </summary>
    /// <param name="row">The row buffer, cleared, at least <c>(columns + 7) / 8</c> bytes; its bits past the row stay zero.</param>
    /// <param name="elements">The changing elements of the row.</param>
    /// <param name="decodedPixels">The number of pixels from the left to draw; a black run that is still open at this position ends there.</param>
    internal static void Render(Span<byte> row, CcittChangingElements elements, int decodedPixels)
    {
        int count = elements.Count;
        for (int i = 0; i < count; i += 2)
        {
            int start = elements[i];
            if (start >= decodedPixels)
            {
                break;
            }

            int end = i + 1 < count ? Math.Min(elements[i + 1], decodedPixels) : decodedPixels;
            CcittDecoder.SetBlackRun(row, start, end - start);
        }
    }

    private static CcittTwoDimensionalResult ReadHorizontal(
        ref CcittBitReader reader,
        int columns,
        CcittChangingElements current,
        ref int a0,
        ref bool black)
    {
        // Both runs are read from the code that starts them; a run that fails leaves a0 on the end of the one before it.
        int start = Math.Max(a0, 0);
        CcittTwoDimensionalResult first = ReadRunAndMove(ref reader, columns, current, start, ref a0, ref black);
        if (first != CcittTwoDimensionalResult.Complete)
        {
            return first;
        }

        int secondStart = a0;
        return ReadRunAndMove(ref reader, columns, current, secondStart, ref a0, ref black);
    }

    private static CcittTwoDimensionalResult ReadRunAndMove(
        ref CcittBitReader reader,
        int columns,
        CcittChangingElements current,
        int start,
        ref int a0,
        ref bool black)
    {
        CcittCodeStatus status = CcittCodes.TryReadRun(ref reader, black, columns - start, out int run);
        if (status == CcittCodeStatus.EndOfData)
        {
            return CcittTwoDimensionalResult.Truncated;
        }

        if (status != CcittCodeStatus.Ok)
        {
            return ClassifyRunFailure(reader, black);
        }

        int end = start + run;
        if (end < columns && !current.Add(end))
        {
            return CcittTwoDimensionalResult.InvalidCode;
        }

        a0 = end;
        black = !black;
        return CcittTwoDimensionalResult.Complete;
    }

    private static CcittTwoDimensionalResult ClassifyModeFailure(CcittBitReader reader)
    {
        // The reader stands on bits that are no mode code: the start of an EOL (or fill) ends the row too early, anything else is garbage.
        return reader.Peek(CcittCodes.EolZeroBits) == 0 ? CcittTwoDimensionalResult.RowTooShort : CcittTwoDimensionalResult.InvalidCode;
    }

    private static CcittTwoDimensionalResult ClassifyRunFailure(CcittBitReader reader, bool black)
    {
        if (reader.Peek(CcittCodes.EolZeroBits) == 0)
        {
            return CcittTwoDimensionalResult.RowTooShort;
        }

        // A run that is a valid code but does not fit the row is too long; the reader copy is thrown away, the caller's reader stays.
        CcittCodeStatus unbounded = CcittCodes.TryReadRun(ref reader, black, int.MaxValue, out _);
        return unbounded == CcittCodeStatus.Ok ? CcittTwoDimensionalResult.RowTooLong : CcittTwoDimensionalResult.InvalidCode;
    }
}
