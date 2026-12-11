// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>
/// One Huffman table of a JPEG stream, as the DHT segment defines it (ITU-T T.81 B.2.4.2) and built for decoding (annex C, annex F.2.2.3;
/// FR-IMG-250): the number of codes of each length 1 to 16 and the symbols in code order. The codes are the canonical codes of figure
/// C.2: the first code of a length follows the last code of the length before, shifted left by one.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="TryCreate"/> rejects a table that cannot be a prefix code (more codes of a length than the length has room for, which is
/// the "over-full" table of annex C), more than 256 symbols, a count that does not match the symbols, and a symbol above the largest the
/// caller allows. It accepts what real encoders write and libjpeg reads: an incomplete table (some bit patterns are no code, so
/// <see cref="TryDecode"/> returns <see langword="false"/> for them), a table without symbols, a code of all one bits, and the same symbol
/// twice.
/// </para>
/// <para>
/// Decoding: the codes of up to <see cref="LookupBits"/> bits are resolved with one read of <see cref="FastLookup"/>; longer codes are
/// resolved with the <c>MAXCODE</c>, <c>MINCODE</c> and <c>VALPTR</c> arrays of figure F.15. The object is immutable and shared by the
/// scans that use it.
/// </para>
/// </remarks>
internal sealed class HuffmanTable
{
    /// <summary>The number of bits that <see cref="FastLookup"/> resolves with one read.</summary>
    internal const int LookupBits = 9;

    /// <summary>The longest code in bits (T.81 B.2.4.2).</summary>
    internal const int MaxCodeLength = 16;

    /// <summary>The most symbols a table has (T.81 B.2.4.2).</summary>
    internal const int MaxSymbols = 256;

    /// <summary>The largest symbol that a DC table may name: 16 covers the difference categories of lossless frames; lossy frames use at most 15.</summary>
    internal const int MaxDcSymbol = 16;

    /// <summary>The largest symbol that an AC table may name.</summary>
    internal const int MaxAcSymbol = 255;

    private readonly byte[] _counts;
    private readonly byte[] _symbols;
    private readonly ushort[] _lookup;

    // Indexed by code length 1 to 16 (index 0 is unused): the first code of the length, the last code of the length (-1 when the length has
    // no code) and the index in _symbols of the symbol of the first code.
    private readonly int[] _minCode;
    private readonly int[] _maxCode;
    private readonly int[] _valuePointer;

    private HuffmanTable(ReadOnlySpan<byte> counts, ReadOnlySpan<byte> symbols)
    {
        _counts = counts.ToArray();
        _symbols = symbols.ToArray();
        _lookup = new ushort[1 << LookupBits];
        _minCode = new int[MaxCodeLength + 1];
        _maxCode = new int[MaxCodeLength + 1];
        _valuePointer = new int[MaxCodeLength + 1];
    }

    /// <summary>Gets the number of symbols of the table.</summary>
    internal int SymbolCount => _symbols.Length;

    /// <summary>Gets the 16 counts of the DHT segment: the number of codes of each length 1 to 16.</summary>
    internal ReadOnlySpan<byte> Counts => _counts;

    /// <summary>Gets the symbols in order of increasing code, as the DHT segment lists them.</summary>
    internal ReadOnlySpan<byte> Symbols => _symbols;

    /// <summary>
    /// Gets the lookup table for codes of up to <see cref="LookupBits"/> bits: it has 2^<see cref="LookupBits"/> entries, indexed by the
    /// next <see cref="LookupBits"/> bits of the stream (first bit most significant). An entry holds the code length in its high byte and
    /// the symbol in its low byte; an entry of 0 says that no code of that many bits or fewer starts with those bits.
    /// </summary>
    internal ReadOnlySpan<ushort> FastLookup => _lookup;

    /// <summary>
    /// Builds the table from the contents of a DHT segment.
    /// </summary>
    /// <param name="counts">The 16 counts: the number of codes of length 1 to 16.</param>
    /// <param name="symbols">The symbols, as many as the counts add up to.</param>
    /// <param name="maxSymbol">The largest symbol that the table may name: <see cref="MaxDcSymbol"/> for a DC table, <see cref="MaxAcSymbol"/> for an AC table.</param>
    /// <param name="table">The table when the method returns <see langword="true"/>.</param>
    /// <param name="problem">What is wrong, in one sentence, when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the table is valid.</returns>
    internal static bool TryCreate(
        ReadOnlySpan<byte> counts,
        ReadOnlySpan<byte> symbols,
        int maxSymbol,
        [NotNullWhen(true)] out HuffmanTable? table,
        [NotNullWhen(false)] out string? problem)
    {
        table = null;
        problem = null;
        if (counts.Length != MaxCodeLength)
        {
            problem = "A Huffman table does not have 16 code counts.";
            return false;
        }

        int total = 0;
        foreach (byte count in counts)
        {
            total += count;
        }

        if (total > MaxSymbols)
        {
            problem = "A Huffman table has more than 256 symbols.";
            return false;
        }

        if (symbols.Length != total)
        {
            problem = "The symbols of a Huffman table do not match its code counts.";
            return false;
        }

        foreach (byte symbol in symbols)
        {
            if (symbol > maxSymbol)
            {
                problem = "A Huffman table names a symbol that its kind does not allow.";
                return false;
            }
        }

        var built = new HuffmanTable(counts, symbols);

        // The canonical code assignment of figure C.2, which also builds the decoding tables of figure F.15.
        int code = 0;
        int index = 0;
        for (int length = 1; length <= MaxCodeLength; length++)
        {
            int count = counts[length - 1];
            built._minCode[length] = code;
            built._valuePointer[length] = index;
            for (int i = 0; i < count; i++)
            {
                if (code >= (1 << length))
                {
                    problem = "A Huffman table has more codes of a length than the length can hold (over-full table).";
                    return false;
                }

                if (length <= LookupBits)
                {
                    int shift = LookupBits - length;
                    ushort entry = (ushort)((length << 8) | symbols[index]);
                    built._lookup.AsSpan(code << shift, 1 << shift).Fill(entry);
                }

                code++;
                index++;
            }

            built._maxCode[length] = count == 0 ? -1 : code - 1;
            code <<= 1;
        }

        table = built;
        return true;
    }

    /// <summary>Decodes the symbol whose code starts the 16 bits that follow.</summary>
    /// <param name="window">The next 16 bits of the stream, the first bit in bit 15. A decoder at the end of the data pads the window with zero bits.</param>
    /// <param name="symbol">The symbol, or 0 when no code matches.</param>
    /// <param name="length">The length in bits of the code that matched, 1 to 16, or 0 when no code matches.</param>
    /// <returns><see langword="true"/> when a code matches; <see langword="false"/> when the bits are no code of the table.</returns>
    internal bool TryDecode(uint window, out int symbol, out int length)
    {
        ushort entry = _lookup[(int)((window >> (16 - LookupBits)) & ((1u << LookupBits) - 1))];
        if (entry != 0)
        {
            length = entry >> 8;
            symbol = entry & 0xFF;
            return true;
        }

        for (int bits = LookupBits + 1; bits <= MaxCodeLength; bits++)
        {
            int max = _maxCode[bits];
            if (max < 0)
            {
                continue;
            }

            int code = (int)((window >> (16 - bits)) & ((1u << bits) - 1));
            if (code <= max && code >= _minCode[bits])
            {
                symbol = _symbols[_valuePointer[bits] + code - _minCode[bits]];
                length = bits;
                return true;
            }
        }

        symbol = 0;
        length = 0;
        return false;
    }
}
