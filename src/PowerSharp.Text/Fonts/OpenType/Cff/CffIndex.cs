// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Fonts.OpenType.Cff;

/// <summary>
/// A CFF INDEX (Adobe Technical Note #5176, section 5 "INDEX Data"): a count, an offset size, <c>count + 1</c> offsets and the object
/// data they delimit. The Name, Top DICT, String, Global Subr, CharStrings, Font DICT and Local Subr structures are INDEXes
/// (chapter 12 FR-LYT-013).
/// </summary>
/// <remarks>
/// <see cref="TryParse"/> checks the whole INDEX once: the offset size is 1 to 4, the offsets fit in the data, the first offset is at
/// least 1, the offsets never decrease and the last one ends inside the data. After that <see cref="GetItem"/> cannot leave the data
/// and nothing is allocated: an item is a slice of the CFF bytes. The value is immutable and thread-safe.
/// </remarks>
internal readonly struct CffIndex
{
    private readonly ReadOnlyMemory<byte> _data;
    private readonly int _offsetArray;
    private readonly int _dataBase;
    private readonly int _offSize;

    private CffIndex(ReadOnlyMemory<byte> data, int start, int count, int offSize, int offsetArray, int dataBase, int end)
    {
        _data = data;
        Start = start;
        Count = count;
        _offSize = offSize;
        _offsetArray = offsetArray;
        _dataBase = dataBase;
        End = end;
    }

    /// <summary>Gets the number of objects.</summary>
    public int Count { get; }

    /// <summary>Gets the offset of the INDEX in the CFF data.</summary>
    public int Start { get; }

    /// <summary>Gets the offset of the first byte after the INDEX in the CFF data.</summary>
    public int End { get; }

    /// <summary>Gets an empty INDEX, used in place of an absent or broken one.</summary>
    public static CffIndex Empty => default;

    /// <summary>Reads and checks the INDEX at an offset of the CFF data.</summary>
    /// <param name="data">The whole CFF data; offsets are relative to its start.</param>
    /// <param name="offset">The offset of the INDEX.</param>
    /// <param name="index">The INDEX, or <see cref="Empty"/> when it is broken.</param>
    /// <param name="fault">What is wrong, in one sentence, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the INDEX is sound.</returns>
    public static bool TryParse(ReadOnlyMemory<byte> data, long offset, out CffIndex index, out string? fault)
    {
        return TryParseIndex(data, offset, 2, out index, out fault);
    }

    /// <summary>
    /// Reads and checks a <c>CFF2</c> INDEX at an offset of the <c>CFF2</c> data (OpenType 1.9.1, "CFF2", "INDEX Data"): the same
    /// structure with a 32-bit count, so that an empty INDEX is four bytes.
    /// </summary>
    /// <param name="data">The whole <c>CFF2</c> table; offsets are relative to its start.</param>
    /// <param name="offset">The offset of the INDEX.</param>
    /// <param name="index">The INDEX, or <see cref="Empty"/> when it is broken.</param>
    /// <param name="fault">What is wrong, in one sentence, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the INDEX is sound.</returns>
    public static bool TryParseCff2(ReadOnlyMemory<byte> data, long offset, out CffIndex index, out string? fault)
    {
        return TryParseIndex(data, offset, 4, out index, out fault);
    }

    private static bool TryParseIndex(ReadOnlyMemory<byte> data, long offset, int countSize, out CffIndex index, out string? fault)
    {
        index = Empty;
        ReadOnlySpan<byte> span = data.Span;
        if (!FontDataReader.IsRangeValid(span.Length, offset, countSize))
        {
            fault = "The INDEX lies outside the CFF data.";
            return false;
        }

        int start = (int)offset;
        uint rawCount = ReadOffset(span, start, countSize);
        if (rawCount == 0)
        {
            index = new CffIndex(data, start, 0, 0, 0, 0, start + countSize);
            fault = null;
            return true;
        }

        if (start + countSize >= span.Length)
        {
            fault = "The INDEX has no offset size.";
            return false;
        }

        int offSize = span[start + countSize];
        if (offSize is < 1 or > 4)
        {
            fault = "The offset size of the INDEX is not 1 to 4.";
            return false;
        }

        // A count above the bytes of the data cannot have its offsets inside them; this also keeps it in the range of int.
        if (rawCount >= (uint)span.Length)
        {
            fault = "The offsets of the INDEX extend past the end of the CFF data.";
            return false;
        }

        int count = (int)rawCount;
        int offsetArray = start + countSize + 1;
        long arrayLength = (long)(count + 1) * offSize;
        if (!FontDataReader.IsRangeValid(span.Length, offsetArray, arrayLength))
        {
            fault = "The offsets of the INDEX extend past the end of the CFF data.";
            return false;
        }

        int dataBase = (int)(offsetArray + arrayLength - 1);
        long available = span.Length - (long)dataBase;
        uint previous = ReadOffset(span, offsetArray, offSize);
        if (previous < 1)
        {
            fault = "The first offset of the INDEX is 0.";
            return false;
        }

        for (int i = 1; i <= count; i++)
        {
            uint current = ReadOffset(span, offsetArray + (i * offSize), offSize);
            if (current < previous)
            {
                fault = "The offsets of the INDEX decrease.";
                return false;
            }

            previous = current;
        }

        if (previous > available)
        {
            fault = "The data of the INDEX extends past the end of the CFF data.";
            return false;
        }

        index = new CffIndex(data, start, count, offSize, offsetArray, dataBase, (int)(dataBase + previous));
        fault = null;
        return true;
    }

    /// <summary>Gets an object of the INDEX.</summary>
    /// <param name="itemIndex">The index of the object, from 0.</param>
    /// <returns>The bytes of the object; empty when <paramref name="itemIndex"/> is out of range.</returns>
    public ReadOnlyMemory<byte> GetItem(int itemIndex)
    {
        if ((uint)itemIndex >= (uint)Count)
        {
            return ReadOnlyMemory<byte>.Empty;
        }

        ReadOnlySpan<byte> span = _data.Span;
        uint first = ReadOffset(span, _offsetArray + (itemIndex * _offSize), _offSize);
        uint next = ReadOffset(span, _offsetArray + ((itemIndex + 1) * _offSize), _offSize);
        return _data.Slice((int)(_dataBase + first), (int)(next - first));
    }

    /// <summary>Gets the offset of an object in the CFF data, for diagnostics.</summary>
    /// <param name="itemIndex">The index of the object, from 0.</param>
    /// <returns>The offset, or the start of the INDEX when <paramref name="itemIndex"/> is out of range.</returns>
    public int GetItemOffset(int itemIndex)
    {
        if ((uint)itemIndex >= (uint)Count)
        {
            return Start;
        }

        return (int)(_dataBase + ReadOffset(_data.Span, _offsetArray + (itemIndex * _offSize), _offSize));
    }

    private static uint ReadOffset(ReadOnlySpan<byte> span, int position, int offSize)
    {
        uint value = 0;
        for (int i = 0; i < offSize; i++)
        {
            value = (value << 8) | span[position + i];
        }

        return value;
    }
}
