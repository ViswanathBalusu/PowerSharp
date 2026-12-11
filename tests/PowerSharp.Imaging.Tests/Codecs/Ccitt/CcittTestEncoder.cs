// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;

namespace PowerSharp.Imaging.Tests.Codecs.Ccitt;

/// <summary>
/// A small CCITT encoder for the tests, built only from the code tables of ITU-T T.4 that <see cref="CcittTestTables"/> carries and the
/// two-dimensional mode codes of T.4 section 4.2 and T.6 section 2.2 that are written out below (not from the codec under test): rows
/// given as strings of <c>#</c> (black) and <c>.</c> (white) become strings of bits in stream order, one-dimensional (Group 3), mixed
/// (Group 3 two-dimensional) or two-dimensional (Group 4), with the EOL, fill, byte alignment, RTC and EOFB layouts of the streams that
/// the tests decode.
/// </summary>
internal static class CcittTestEncoder
{
    internal const string Eol = "000000000001";

    internal const string PassCode = "0001";

    internal const string HorizontalCode = "001";

    private const int MaxSingleRun = 2560;

    // Vertical mode codes by a1 - b1, from -3 to +3 (T.4 section 4.2, T.6 table 1).
    private static readonly Dictionary<int, (string Name, string Code)> s_vertical = new()
    {
        [0] = ("V0", "1"),
        [1] = ("VR1", "011"),
        [2] = ("VR2", "000011"),
        [3] = ("VR3", "0000011"),
        [-1] = ("VL1", "010"),
        [-2] = ("VL2", "000010"),
        [-3] = ("VL3", "0000010"),
    };

    /// <summary>The names of the nine modes that <see cref="EncodeRow2D"/> reports, in the order of the standard.</summary>
    internal static readonly IReadOnlyList<string> ModeNames = ["Pass", "Horizontal", "V0", "VR1", "VR2", "VR3", "VL1", "VL2", "VL3"];

    private const int MakeUpGranularity = 64;

    private static readonly Dictionary<int, string> s_white = CcittTestTables.White.ToDictionary(static code => code.Run, static code => code.Bits);

    private static readonly Dictionary<int, string> s_black = CcittTestTables.Black.ToDictionary(static code => code.Run, static code => code.Bits);

    /// <summary>How the rows are laid out in the stream.</summary>
    /// <param name="Eol">True to put an EOL before every row.</param>
    /// <param name="FillBeforeEol">The number of extra zero bits before every EOL.</param>
    /// <param name="AlignEol">True to add the fill bits that make every EOL end on a byte boundary (TIFF Group3Options bit 2).</param>
    /// <param name="PadAfterEol">True to pad with zero bits after every EOL, up to the next byte boundary.</param>
    /// <param name="AlignRows">True to pad with zero bits up to the next byte boundary before every row that has no EOL.</param>
    /// <param name="Rtc">The number of EOLs that end the stream (6 is the RTC of T.4; 2 is the EOFB of T.6). With K above 0 each has its tag bit.</param>
    /// <param name="K">Above 0: Group 3 two-dimensional, every row after the first K - 1 rows coded against its predecessor and every K-th row one-dimensional, each with the tag bit of T.4 section 4.2.</param>
    /// <param name="Group4">True for Group 4: every row coded against its predecessor (the first against a white line), no EOLs, no tag bits.</param>
    internal sealed record Layout(
        bool Eol = false,
        int FillBeforeEol = 0,
        bool AlignEol = false,
        bool PadAfterEol = false,
        bool AlignRows = false,
        int Rtc = 0,
        int K = 0,
        bool Group4 = false);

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
        return Encode(rows, layout, null);
    }

    /// <summary>Encodes rows in a layout and tells which two-dimensional modes were used.</summary>
    /// <param name="rows">The rows, <c>#</c> black and <c>.</c> white.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="modesUsed">Receives the name (<see cref="ModeNames"/>) of every mode code written, in order; may be <see langword="null"/>.</param>
    /// <returns>The stream.</returns>
    internal static Encoded Encode(IReadOnlyList<string> rows, Layout layout, ICollection<string>? modesUsed)
    {
        StringBuilder bits = new();
        List<int> ends = [];
        for (int i = 0; i < rows.Count; i++)
        {
            string row = rows[i];
            string reference = i == 0 ? new string('.', row.Length) : rows[i - 1];
            if (layout.Group4)
            {
                if (layout.AlignRows)
                {
                    PadToByte(bits);
                }

                bits.Append(EncodeRow2D(reference, row, modesUsed));
            }
            else if (layout.K > 0)
            {
                bool oneDimensional = i % layout.K == 0;
                string tag = oneDimensional ? "1" : "0";
                if (layout.Eol)
                {
                    AppendEol(bits, layout, tag);
                }
                else
                {
                    if (layout.AlignRows)
                    {
                        PadToByte(bits);
                    }

                    bits.Append(tag);
                }

                bits.Append(oneDimensional ? EncodeRow(row) : EncodeRow2D(reference, row, modesUsed));
            }
            else
            {
                if (layout.Eol)
                {
                    AppendEol(bits, layout, string.Empty);
                }
                else if (layout.AlignRows)
                {
                    PadToByte(bits);
                }

                bits.Append(EncodeRow(row));
            }

            ends.Add(bits.Length);
        }

        for (int i = 0; i < layout.Rtc; i++)
        {
            AppendEol(bits, layout, layout.K > 0 ? "1" : string.Empty);
        }

        return new Encoded(bits.ToString(), ends);
    }

    /// <summary>
    /// Encodes a row two-dimensionally against a reference line, by the rules of T.4 section 4.2 and T.6 section 2.2: pass mode when b2 lies
    /// left of a1, else a vertical mode when a1 is at most three pixels from b1, else horizontal mode. The positions are found on the pixel
    /// strings by their definitions.
    /// </summary>
    /// <param name="reference">The reference line, as wide as <paramref name="row"/>.</param>
    /// <param name="row">The row to encode.</param>
    /// <param name="modesUsed">Receives the name (<see cref="ModeNames"/>) of every mode code written; may be <see langword="null"/>.</param>
    /// <returns>The bits of the mode codes and run codes.</returns>
    internal static string EncodeRow2D(string reference, string row, ICollection<string>? modesUsed = null)
    {
        int width = row.Length;
        StringBuilder bits = new();
        int a0 = -1;
        bool black = false;
        while (a0 < width)
        {
            char colour = black ? '#' : '.';
            char opposite = black ? '.' : '#';

            // a1: the first pixel right of a0 whose colour differs from a0's; a2: the next change after it.
            int a1 = a0 + 1;
            while (a1 < width && row[a1] == colour)
            {
                a1++;
            }

            int a2 = a1;
            if (a1 < width)
            {
                a2 = a1 + 1;
                while (a2 < width && row[a2] == opposite)
                {
                    a2++;
                }
            }

            // b1: the first changing element of the reference line right of a0 and of the opposite colour; b2: the next change after it.
            int b1 = a0 + 1;
            while (b1 < width && !(reference[b1] == opposite && (b1 == 0 ? '.' : reference[b1 - 1]) != opposite))
            {
                b1++;
            }

            int b2 = b1;
            if (b1 < width)
            {
                b2 = b1 + 1;
                while (b2 < width && reference[b2] == opposite)
                {
                    b2++;
                }
            }

            if (b2 < a1)
            {
                bits.Append(PassCode);
                modesUsed?.Add("Pass");
                a0 = b2;
            }
            else if (Math.Abs(a1 - b1) <= 3)
            {
                (string name, string code) = s_vertical[a1 - b1];
                bits.Append(code);
                modesUsed?.Add(name);
                a0 = a1;
                black = !black;
            }
            else
            {
                bits.Append(HorizontalCode);
                modesUsed?.Add("Horizontal");
                bits.Append(EncodeRun(black, a1 - Math.Max(a0, 0)));
                bits.Append(EncodeRun(!black, a2 - a1));
                a0 = a2;
            }
        }

        return bits.ToString();
    }

    private static void AppendEol(StringBuilder bits, Layout layout, string tag)
    {
        if (layout.AlignEol)
        {
            // The EOL, with its tag bit when there is one, ends on a byte boundary.
            while ((bits.Length + Eol.Length + tag.Length) % 8 != 0)
            {
                bits.Append('0');
            }
        }
        else
        {
            bits.Append('0', layout.FillBeforeEol);
        }

        bits.Append(Eol);
        bits.Append(tag);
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
