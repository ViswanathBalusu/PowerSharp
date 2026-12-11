// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;

namespace PowerSharp.Imaging.Tests.Codecs.Ccitt;

/// <summary>
/// A small CCITT Group 3 one-dimensional encoder for the tests, built only from the code tables of ITU-T T.4 that
/// <see cref="CcittTestTables"/> carries (not from the codec under test): rows given as strings of <c>#</c> (black) and <c>.</c> (white)
/// become strings of bits in stream order, with the EOL, fill, byte alignment and RTC layouts of the streams that the tests decode.
/// </summary>
internal static class CcittTestEncoder
{
    internal const string Eol = "000000000001";

    private const int MaxSingleRun = 2560;

    private const int MakeUpGranularity = 64;

    private static readonly Dictionary<int, string> s_white = CcittTestTables.White.ToDictionary(static code => code.Run, static code => code.Bits);

    private static readonly Dictionary<int, string> s_black = CcittTestTables.Black.ToDictionary(static code => code.Run, static code => code.Bits);

    /// <summary>How the rows are laid out in the stream.</summary>
    /// <param name="Eol">True to put an EOL before every row.</param>
    /// <param name="FillBeforeEol">The number of extra zero bits before every EOL.</param>
    /// <param name="AlignEol">True to add the fill bits that make every EOL end on a byte boundary (TIFF Group3Options bit 2).</param>
    /// <param name="PadAfterEol">True to pad with zero bits after every EOL, up to the next byte boundary.</param>
    /// <param name="AlignRows">True to pad with zero bits up to the next byte boundary before every row that has no EOL.</param>
    /// <param name="Rtc">The number of EOLs that end the stream (6 is the RTC of T.4).</param>
    internal sealed record Layout(
        bool Eol = false,
        int FillBeforeEol = 0,
        bool AlignEol = false,
        bool PadAfterEol = false,
        bool AlignRows = false,
        int Rtc = 0);

    /// <summary>An encoded stream: its bits and the bit position at which the data of each row ends.</summary>
    /// <param name="Bits">The bits in stream order.</param>
    /// <param name="RowEnds">For each row, the number of bits up to and including its last code.</param>
    internal sealed record Encoded(string Bits, IReadOnlyList<int> RowEnds);

    /// <summary>Encodes one row as run length codes, white run first.</summary>
    /// <param name="pixels">The pixels: <c>#</c> black, <c>.</c> white.</param>
    /// <returns>The bits of the codes.</returns>
    internal static string EncodeRow(string pixels)
    {
        StringBuilder bits = new();
        bool black = false;
        int index = 0;
        while (index < pixels.Length)
        {
            char colour = black ? '#' : '.';
            int length = 0;
            while (index + length < pixels.Length && pixels[index + length] == colour)
            {
                length++;
            }

            bits.Append(EncodeRun(black, length));
            index += length;
            black = !black;
        }

        return bits.ToString();
    }

    /// <summary>Encodes one run: make-up codes for what it holds of 64 or more, then the terminating code.</summary>
    /// <param name="black">True for a black run.</param>
    /// <param name="length">The run length.</param>
    /// <returns>The bits of the codes.</returns>
    internal static string EncodeRun(bool black, int length)
    {
        Dictionary<int, string> table = black ? s_black : s_white;
        StringBuilder bits = new();
        int rest = length;
        while (rest > MaxSingleRun)
        {
            bits.Append(table[MaxSingleRun]);
            rest -= MaxSingleRun;
        }

        if (rest >= MakeUpGranularity)
        {
            bits.Append(table[rest / MakeUpGranularity * MakeUpGranularity]);
            rest %= MakeUpGranularity;
        }

        bits.Append(table[rest]);
        return bits.ToString();
    }

    /// <summary>Encodes rows in a layout.</summary>
    /// <param name="rows">The rows, <c>#</c> black and <c>.</c> white.</param>
    /// <param name="layout">The layout.</param>
    /// <returns>The stream.</returns>
    internal static Encoded Encode(IReadOnlyList<string> rows, Layout layout)
    {
        StringBuilder bits = new();
        List<int> ends = [];
        foreach (string row in rows)
        {
            if (layout.Eol)
            {
                AppendEol(bits, layout);
            }
            else if (layout.AlignRows)
            {
                PadToByte(bits);
            }

            bits.Append(EncodeRow(row));
            ends.Add(bits.Length);
        }

        for (int i = 0; i < layout.Rtc; i++)
        {
            AppendEol(bits, layout);
        }

        return new Encoded(bits.ToString(), ends);
    }

    private static void AppendEol(StringBuilder bits, Layout layout)
    {
        if (layout.AlignEol)
        {
            while ((bits.Length + Eol.Length) % 8 != 0)
            {
                bits.Append('0');
            }
        }
        else
        {
            bits.Append('0', layout.FillBeforeEol);
        }

        bits.Append(Eol);
        if (layout.PadAfterEol)
        {
            PadToByte(bits);
        }
    }

    private static void PadToByte(StringBuilder bits)
    {
        while (bits.Length % 8 != 0)
        {
            bits.Append('0');
        }
    }
}
