// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;

namespace PowerSharp.Import.Pdf.Tests.Fixtures;

/// <summary>The examples of ITU-T T.800 annex J.</summary>
internal static class JpxAnnexJ
{
    /// <summary>The codestream of section J.10: one column of nine samples of 8 bits, coded with the 5-3 transformation in one level.</summary>
    public static byte[] Codestream => Convert.FromHexString(
        "FF4FFF510029000000000001000000090000000000000000000000010000000900000000000000000001070101FF5C00074040484850FF52000C000000010001"
        + "04040001FF90000A0000000000" + "1E0001FF93C7D40C018F0DC8755DC07C21800FB176FFD9");

    /// <summary>The samples that section J.10 gives for <see cref="Codestream"/>.</summary>
    public static ushort[] Samples => [101, 103, 104, 105, 96, 97, 96, 102, 109];

    /// <summary>Table J.3: 13 columns and 17 rows of samples.</summary>
    public const string Source =
        "0 1 2 3 4 5 6 7 8 9 10 11 12; 1 1 2 3 4 5 6 7 8 9 10 11 12; 2 2 2 3 4 5 6 7 8 9 10 11 12; 3 3 3 4 5 5 6 7 8 9 10 11 12; 4 4 4 5 5 6 7 8 8 9 10 11 12; 5 5 5 5 6 7 7 8 9 10 11 12 13; 6 6 6 6 7 7 8 9 10 10 11 12 13; 7 7 7 7 8 8 9 9 10 11 12 13 13; 8 8 8 8 8 9 10 10 11 12 12 13 14; "
        + "9 9 9 9 9 10 10 11 12 12 13 14 15; 10 10 10 10 10 11 11 12 12 13 14 14 15; 11 11 11 11 11 12 12 13 13 14 14 15 16; 12 12 12 12 12 13 13 13 14 15 15 16 16; 13 13 13 13 13 13 14 14 15 15 16 17 17; 14 14 14 14 14 14 15 15 16 16 17 17 18; 15 15 15 15 15 15 16 16 17 17 18 18 19; 16 16 16 16 16 16 17 17 17 18 18 19 20";

    /// <summary>Tables J.4 to J.10 for the 9-7 transformation, rounded: 2LL, 2HL, 2LH, 2HH, 1HL, 1LH and 1HH.</summary>
    public static string[] Irreversible =>
    [
        "1 4 8 11; 4 5 8 11; 8 9 11 13; 12 12 14 16; 15 15 17 18",
        "0 0 0; 0 0 0; 0 0 0; 0 0 0; 0 0 0",
        "0 0 0 0; 0 0 0 0; 0 0 0 0; 0 0 0 0",
        "-1 0 0; 0 -1 0; 0 0 0; 0 0 0",
        "0 0 0 0 0 0; 0 0 0 0 0 0; 0 0 0 0 0 0; 0 -1 0 0 0 0; 0 0 0 -1 0 0; 0 0 1 1 0 -1; 0 0 0 0 0 0; 0 0 -1 -1 -1 0; 0 0 0 0 0 0",
        "0 0 0 0 0 0 0; 0 0 0 -1 0 0 0; 0 0 0 0 0 1 1; 0 0 0 0 -1 1 0; 0 0 0 0 0 0 1; 0 0 0 0 0 0 0; 0 0 0 0 0 0 0; 0 0 0 0 0 0 0",
        "-1 0 0 0 0 0; 0 0 -1 0 0 0; 0 -1 1 0 0 0; 0 0 0 0 0 1; 0 0 0 0 -1 0; 0 0 0 0 0 0; 0 0 -1 0 -1 1; 0 0 0 0 -1 0",
    ];

    /// <summary>Tables J.11 to J.17 for the 5-3 transformation, in the same order.</summary>
    public static string[] Reversible =>
    [
        "0 4 8 12; 4 5 8 12; 8 8 11 15; 12 12 14 18; 16 16 18 20",
        "0 0 0; 0 1 0; 0 1 0; 0 0 1; 0 0 0",
        "0 0 0 0; 0 1 1 1; 0 0 0 0; 0 0 0 0",
        "-1 0 0; 0 -1 0; 0 1 0; 0 0 0",
        "0 0 0 0 0 0; 0 0 0 0 0 0; 0 1 0 1 0 0; 0 0 0 0 -1 1; 0 0 0 0 1 1; 0 0 1 1 0 -1; 0 0 1 0 1 1; 0 0 0 0 0 0; 0 0 0 0 0 0",
        "0 0 0 0 0 0 0; 0 0 1 0 0 0 0; 0 0 0 0 0 1 1; 0 0 1 0 0 1 1; 0 0 0 0 1 0 2; 0 0 0 0 0 0 1; 0 0 0 0 0 0 1; 0 0 0 0 1 1 0",
        "0 0 0 0 0 0; 0 0 0 0 0 0; 0 0 1 0 1 0; 0 0 0 0 0 1; 0 0 0 0 0 1; 0 0 0 1 0 0; 0 0 0 0 0 1; 0 0 0 0 -1 0",
    ];

    public static int[][] Table(string text)
    {
        return [.. text.Split("; ").Select(static row => row.Split(' ').Select(static value => int.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).ToArray())];
    }
}
