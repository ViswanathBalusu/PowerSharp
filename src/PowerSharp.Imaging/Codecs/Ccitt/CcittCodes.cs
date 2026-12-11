// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Imaging.Codecs.Ccitt;

/// <summary>How reading one code from a <see cref="CcittBitReader"/> ended.</summary>
internal enum CcittCodeStatus
{
    /// <summary>A code was read and the reader moved past it.</summary>
    Ok = 0,

    /// <summary>The next bits are not the start of any code of the table; the reader did not move.</summary>
    Invalid = 1,

    /// <summary>The data ends before a code is complete (including: no bits at all); the reader did not move.</summary>
    EndOfData = 2,
}

/// <summary>
/// A two-dimensional coding mode (ITU-T T.4 section 4.2, ITU-T T.6 section 2.2): the code that starts a group of changing elements in a
/// Group 3 two-dimensional or a Group 4 row.
/// </summary>
internal enum CcittMode : byte
{
    /// <summary>Not a mode code.</summary>
    Invalid = 0,

    /// <summary>Pass mode, <c>0001</c>: b2 lies left of a1, so a0 moves to b2 without a colour change.</summary>
    Pass = 1,

    /// <summary>Horizontal mode, <c>001</c>, followed by two run lengths of alternating colour (a0a1 then a1a2).</summary>
    Horizontal = 2,

    /// <summary>Vertical mode V0, <c>1</c>: a1 lies under b1.</summary>
    Vertical0 = 3,

    /// <summary>Vertical mode VR1, <c>011</c>: a1 lies one pixel right of b1.</summary>
    VerticalRight1 = 4,

    /// <summary>Vertical mode VR2, <c>000011</c>: a1 lies two pixels right of b1.</summary>
    VerticalRight2 = 5,

    /// <summary>Vertical mode VR3, <c>0000011</c>: a1 lies three pixels right of b1.</summary>
    VerticalRight3 = 6,

    /// <summary>Vertical mode VL1, <c>010</c>: a1 lies one pixel left of b1.</summary>
    VerticalLeft1 = 7,

    /// <summary>Vertical mode VL2, <c>000010</c>: a1 lies two pixels left of b1.</summary>
    VerticalLeft2 = 8,

    /// <summary>Vertical mode VL3, <c>0000010</c>: a1 lies three pixels left of b1.</summary>
    VerticalLeft3 = 9,

    /// <summary>
    /// The extension prefix <c>0000001</c> (seven bits), followed by three more bits: <c>111</c> enters the uncompressed mode of T.6
    /// section 2.2.4 (<c>0000001111</c>), the other values are reserved. The reader is positioned after the seven prefix bits.
    /// </summary>
    Extension = 10,
}

/// <summary>
/// The CCITT code tables of ITU-T T.4 (Group 3) and T.6 (Group 4) as lookup structures: the white and black run length codes (terminating
/// codes 0 to 63, make-up codes 64 to 1728, extended make-up codes 1792 to 2560 shared by both colours), the two-dimensional mode codes
/// and the end-of-line code (T.4 section 4.1 tables 2 and 3, section 4.2, T.6 section 2.2).
/// </summary>
/// <remarks>
/// <para>
/// The tables are the code strings of <see cref="StandardCodes"/>. At type initialization they are expanded into direct lookup tables
/// indexed by the next 13 bits (run lengths) or 7 bits (modes), so one read is one <see cref="CcittBitReader.Peek"/> and one array
/// access. Each entry holds <c>(value &lt;&lt; 4) | codeLength</c>, 0 meaning that no code starts with these bits.
/// </para>
/// <para>
/// A read that does not return <see cref="CcittCodeStatus.Ok"/> leaves the reader where it was; the bits are never consumed on failure,
/// so the caller can resynchronize (for example at the next EOL) from a known position.
/// </para>
/// </remarks>
internal static class CcittCodes
{
    /// <summary>The largest run length that one terminating code gives (63); larger values need make-up codes.</summary>
    internal const int MaxTerminatingRun = 63;

    /// <summary>The largest run length of a single make-up code (extended make-up code 2560).</summary>
    internal const int MaxMakeUpRun = 2560;

    /// <summary>The length in bits of the longest run length code (a black make-up code).</summary>
    internal const int MaxRunCodeLength = 13;

    /// <summary>The length in bits of the end-of-line code <c>000000000001</c>.</summary>
    internal const int EolLength = 12;

    /// <summary>The number of zero bits that start an end-of-line code (T.4: eleven zeros then a one).</summary>
    internal const int EolZeroBits = 11;

    /// <summary>The length in bits of the longest mode code (the seven-bit vertical and extension codes).</summary>
    internal const int MaxModeCodeLength = 7;

    /// <summary>The number of codes of one colour: 64 terminating, 27 make-up and 13 extended make-up codes.</summary>
    internal const int CodesPerColor = 104;

    private const int MakeUpGranularity = 64;

    private const int FirstMakeUpIndex = 64;

    private static readonly ushort[] s_whiteLookup = BuildRunLookup(StandardCodes.White);

    private static readonly ushort[] s_blackLookup = BuildRunLookup(StandardCodes.Black);

    private static readonly ushort[] s_modeLookup = BuildModeLookup();

    private static readonly uint[] s_whiteValues = BuildValues(StandardCodes.White);

    private static readonly uint[] s_blackValues = BuildValues(StandardCodes.Black);

    /// <summary>
    /// Reads one run length code of one colour: a terminating code (0 to 63), a make-up code (64 to 1728) or an extended make-up code
    /// (1792 to 2560).
    /// </summary>
    /// <param name="reader">The reader, moved past the code on <see cref="CcittCodeStatus.Ok"/> only.</param>
    /// <param name="black">True for the black table, false for the white table.</param>
    /// <param name="runLength">The run length the code stands for; 0 when the result is not <see cref="CcittCodeStatus.Ok"/>.</param>
    /// <returns>How the read ended.</returns>
    internal static CcittCodeStatus TryReadCode(ref CcittBitReader reader, bool black, out int runLength)
    {
        CcittCodeStatus status = Lookup(black ? s_blackLookup : s_whiteLookup, MaxRunCodeLength, ref reader, out runLength);
        return status;
    }

    /// <summary>
    /// Reads a complete run: make-up codes (which add) followed by one terminating code, as T.4 section 4.1 prescribes for runs of 64
    /// pixels or more. A run below 64 is the terminating code alone.
    /// </summary>
    /// <param name="reader">The reader, moved past the whole run on <see cref="CcittCodeStatus.Ok"/> only (otherwise restored).</param>
    /// <param name="black">True for the black table, false for the white table.</param>
    /// <param name="limit">The largest total run length accepted (a run beyond it, such as a run past the row width, is
    /// <see cref="CcittCodeStatus.Invalid"/>); it also bounds the work done on a stream of make-up codes.</param>
    /// <param name="runLength">The total run length; 0 when the result is not <see cref="CcittCodeStatus.Ok"/>.</param>
    /// <returns>How the read ended.</returns>
    internal static CcittCodeStatus TryReadRun(ref CcittBitReader reader, bool black, int limit, out int runLength)
    {
        long start = reader.Position;
        long total = 0;
        while (true)
        {
            CcittCodeStatus status = TryReadCode(ref reader, black, out int part);
            if (status != CcittCodeStatus.Ok)
            {
                _ = reader.TrySeek(start);
                runLength = 0;
                return status;
            }

            total += part;
            if (total > limit)
            {
                _ = reader.TrySeek(start);
                runLength = 0;
                return CcittCodeStatus.Invalid;
            }

            if (part <= MaxTerminatingRun)
            {
                runLength = (int)total;
                return CcittCodeStatus.Ok;
            }
        }
    }

    /// <summary>Reads one two-dimensional mode code (pass, horizontal, vertical, or the extension prefix).</summary>
    /// <param name="reader">The reader, moved past the code on <see cref="CcittCodeStatus.Ok"/> only.</param>
    /// <param name="mode">The mode; <see cref="CcittMode.Invalid"/> when the result is not <see cref="CcittCodeStatus.Ok"/>.</param>
    /// <returns>How the read ended. <see cref="CcittCodeStatus.Invalid"/> includes the all-zero prefix that starts an EOL.</returns>
    internal static CcittCodeStatus TryReadMode(ref CcittBitReader reader, out CcittMode mode)
    {
        CcittCodeStatus status = Lookup(s_modeLookup, MaxModeCodeLength, ref reader, out int value);
        mode = status == CcittCodeStatus.Ok ? (CcittMode)value : CcittMode.Invalid;
        return status;
    }

    /// <summary>Tells whether a mode is one of the seven vertical modes.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>True for V0, VR1 to VR3 and VL1 to VL3.</returns>
    internal static bool IsVertical(CcittMode mode)
    {
        return mode is >= CcittMode.Vertical0 and <= CcittMode.VerticalLeft3;
    }

    /// <summary>The signed distance a1 − b1 that a vertical mode stands for: 0, +1 to +3 (right) or −1 to −3 (left).</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The offset of a1 from b1, or 0 for a mode that is not vertical.</returns>
    internal static int GetVerticalOffset(CcittMode mode)
    {
        return mode switch
        {
            CcittMode.VerticalRight1 => 1,
            CcittMode.VerticalRight2 => 2,
            CcittMode.VerticalRight3 => 3,
            CcittMode.VerticalLeft1 => -1,
            CcittMode.VerticalLeft2 => -2,
            CcittMode.VerticalLeft3 => -3,
            _ => 0,
        };
    }

    /// <summary>
    /// Reads an end-of-line code, <c>000000000001</c>, optionally preceded by fill bits (any number of zero bits, T.4 section 4.1.3).
    /// </summary>
    /// <param name="reader">The reader, moved past the EOL on a true result only.</param>
    /// <param name="fillBits">The number of zero fill bits that came before the eleven zeros of the EOL.</param>
    /// <returns>True when an EOL (with its fill bits) was read; false when the next one bits are not preceded by at least eleven
    /// zeros or the data ends first.</returns>
    internal static bool TryReadEol(ref CcittBitReader reader, out int fillBits)
    {
        long start = reader.Position;
        long zeros = reader.SkipZeroBits();
        if (zeros >= EolZeroBits && reader.TryRead(1, out _))
        {
            fillBits = (int)Math.Min(zeros - EolZeroBits, int.MaxValue);
            return true;
        }

        _ = reader.TrySeek(start);
        fillBits = 0;
        return false;
    }

    /// <summary>Gets the code of a run length, for the encoder and for tests.</summary>
    /// <param name="black">True for the black table, false for the white table.</param>
    /// <param name="runLength">0 to 63 (terminating), or a multiple of 64 from 64 to 2560 (make-up).</param>
    /// <param name="bits">The code bits, right aligned (the first bit sent is the most significant of the <paramref name="length"/>).</param>
    /// <param name="length">The code length in bits.</param>
    /// <returns>False when the run length has no single code.</returns>
    internal static bool TryGetCode(bool black, int runLength, out uint bits, out int length)
    {
        int index;
        if ((uint)runLength <= MaxTerminatingRun)
        {
            index = runLength;
        }
        else if (runLength > MaxTerminatingRun && runLength <= MaxMakeUpRun && runLength % MakeUpGranularity == 0)
        {
            index = MaxTerminatingRun + (runLength / MakeUpGranularity);
        }
        else
        {
            bits = 0;
            length = 0;
            return false;
        }

        string text = (black ? StandardCodes.Black : StandardCodes.White)[index];
        bits = (black ? s_blackValues : s_whiteValues)[index];
        length = text.Length;
        return true;
    }

    /// <summary>Gets the run length that the code at an index of the standard table stands for (0 to 63, then 64 to 2560 by 64).</summary>
    /// <param name="index">The index, 0 to <see cref="CodesPerColor"/> − 1.</param>
    /// <returns>The run length.</returns>
    internal static int GetRunLength(int index)
    {
        return index < FirstMakeUpIndex ? index : (index - MaxTerminatingRun) * MakeUpGranularity;
    }

    /// <summary>
    /// The standard code strings, one character per bit, in the order that the standard lists them: for each colour the 64 terminating
    /// codes (run lengths 0 to 63), the 27 make-up codes (64 to 1728) and the 13 extended make-up codes (1792 to 2560).
    /// </summary>
    internal static class StandardCodes
    {
        /// <summary>The mode codes with the mode each stands for.</summary>
        internal static readonly (CcittMode Mode, string Code)[] Modes =
        [
            (CcittMode.Pass, "0001"),
            (CcittMode.Horizontal, "001"),
            (CcittMode.Vertical0, "1"),
            (CcittMode.VerticalRight1, "011"),
            (CcittMode.VerticalRight2, "000011"),
            (CcittMode.VerticalRight3, "0000011"),
            (CcittMode.VerticalLeft1, "010"),
            (CcittMode.VerticalLeft2, "000010"),
            (CcittMode.VerticalLeft3, "0000010"),
            (CcittMode.Extension, "0000001"),
        ];

        /// <summary>The end-of-line code.</summary>
        internal const string Eol = "000000000001";

        private static readonly string[] s_whiteTerminating =
        [
            "00110101", "000111", "0111", "1000", "1011", "1100", "1110", "1111", "10011", "10100", "00111", "01000", "001000",
            "000011", "110100", "110101", "101010", "101011", "0100111", "0001100", "0001000", "0010111", "0000011", "0000100",
            "0101000", "0101011", "0010011", "0100100", "0011000", "00000010", "00000011", "00011010", "00011011", "00010010",
            "00010011", "00010100", "00010101", "00010110", "00010111", "00101000", "00101001", "00101010", "00101011", "00101100",
            "00101101", "00000100", "00000101", "00001010", "00001011", "01010010", "01010011", "01010100", "01010101", "00100100",
            "00100101", "01011000", "01011001", "01011010", "01011011", "01001010", "01001011", "00110010", "00110011", "00110100",
        ];

        private static readonly string[] s_whiteMakeUp =
        [
            "11011", "10010", "010111", "0110111", "00110110", "00110111", "01100100", "01100101", "01101000", "01100111",
            "011001100", "011001101", "011010010", "011010011", "011010100", "011010101", "011010110", "011010111", "011011000",
            "011011001", "011011010", "011011011", "010011000", "010011001", "010011010", "011000", "010011011",
        ];

        private static readonly string[] s_blackTerminating =
        [
            "0000110111", "010", "11", "10", "011", "0011", "0010", "00011", "000101", "000100", "0000100", "0000101", "0000111",
            "00000100", "00000111", "000011000", "0000010111", "0000011000", "0000001000", "00001100111", "00001101000",
            "00001101100", "00000110111", "00000101000", "00000010111", "00000011000", "000011001010", "000011001011",
            "000011001100", "000011001101", "000001101000", "000001101001", "000001101010", "000001101011", "000011010010",
            "000011010011", "000011010100", "000011010101", "000011010110", "000011010111", "000001101100", "000001101101",
            "000011011010", "000011011011", "000001010100", "000001010101", "000001010110", "000001010111", "000001100100",
            "000001100101", "000001010010", "000001010011", "000000100100", "000000110111", "000000111000", "000000100111",
            "000000101000", "000001011000", "000001011001", "000000101011", "000000101100", "000001011010", "000001100110",
            "000001100111",
        ];

        private static readonly string[] s_blackMakeUp =
        [
            "0000001111", "000011001000", "000011001001", "000001011011", "000000110011", "000000110100", "000000110101",
            "0000001101100", "0000001101101", "0000001001010", "0000001001011", "0000001001100", "0000001001101", "0000001110010",
            "0000001110011", "0000001110100", "0000001110101", "0000001110110", "0000001110111", "0000001010010", "0000001010011",
            "0000001010100", "0000001010101", "0000001011010", "0000001011011", "0000001100100", "0000001100101",
        ];

        private static readonly string[] s_extendedMakeUp =
        [
            "00000001000", "00000001100", "00000001101", "000000010010", "000000010011", "000000010100", "000000010101",
            "000000010110", "000000010111", "000000011100", "000000011101", "000000011110", "000000011111",
        ];

        /// <summary>The white codes: index <c>i</c> is run length <see cref="GetRunLength"/>(i).</summary>
        internal static readonly string[] White = Concatenate(s_whiteTerminating, s_whiteMakeUp, s_extendedMakeUp);

        /// <summary>The black codes, indexed like <see cref="White"/>.</summary>
        internal static readonly string[] Black = Concatenate(s_blackTerminating, s_blackMakeUp, s_extendedMakeUp);

        private static string[] Concatenate(string[] terminating, string[] makeUp, string[] extended)
        {
            List<string> all = new(CodesPerColor);
            all.AddRange(terminating);
            all.AddRange(makeUp);
            all.AddRange(extended);
            return [.. all];
        }
    }

    private static CcittCodeStatus Lookup(ushort[] table, int tableBits, ref CcittBitReader reader, out int value)
    {
        long remaining = reader.BitsRemaining;
        if (remaining == 0)
        {
            value = 0;
            return CcittCodeStatus.EndOfData;
        }

        uint bits = reader.Peek(tableBits);
        ushort entry = table[bits];
        int length = entry & 0xF;
        if (length != 0 && length <= remaining)
        {
            _ = reader.TrySkip(length);
            value = entry >> 4;
            return CcittCodeStatus.Ok;
        }

        value = 0;
        if (remaining >= tableBits)
        {
            return CcittCodeStatus.Invalid;
        }

        // Fewer bits are left than the table looks at, and they are no complete code. They are the end of a truncated code when some
        // code starts with them, else they are invalid. The bits past the end read as zeros, which is why the entry above cannot tell.
        int available = (int)remaining;
        uint prefix = reader.Peek(available);
        int missing = tableBits - available;
        int first = (int)(prefix << missing);
        int count = 1 << missing;
        for (int i = 0; i < count; i++)
        {
            if (table[first + i] != 0)
            {
                return CcittCodeStatus.EndOfData;
            }
        }

        return CcittCodeStatus.Invalid;
    }

    private static ushort[] BuildRunLookup(string[] codes)
    {
        ushort[] table = new ushort[1 << MaxRunCodeLength];
        for (int index = 0; index < codes.Length; index++)
        {
            Fill(table, MaxRunCodeLength, codes[index], GetRunLength(index));
        }

        return table;
    }

    private static ushort[] BuildModeLookup()
    {
        ushort[] table = new ushort[1 << MaxModeCodeLength];
        foreach ((CcittMode mode, string code) in StandardCodes.Modes)
        {
            Fill(table, MaxModeCodeLength, code, (int)mode);
        }

        return table;
    }

    private static uint[] BuildValues(string[] codes)
    {
        uint[] values = new uint[codes.Length];
        for (int index = 0; index < codes.Length; index++)
        {
            values[index] = ParseBits(codes[index]);
        }

        return values;
    }

    private static void Fill(ushort[] table, int tableBits, string code, int value)
    {
        int length = code.Length;
        int first = (int)ParseBits(code) << (tableBits - length);
        int count = 1 << (tableBits - length);
        ushort entry = (ushort)((value << 4) | length);
        for (int i = 0; i < count; i++)
        {
            table[first + i] = entry;
        }
    }

    private static uint ParseBits(string code)
    {
        uint value = 0;
        foreach (char bit in code)
        {
            value = (value << 1) | (bit == '1' ? 1u : 0u);
        }

        return value;
    }
}
