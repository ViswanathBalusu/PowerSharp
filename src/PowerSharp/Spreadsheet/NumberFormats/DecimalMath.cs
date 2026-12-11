// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Spreadsheet;

/// <summary>Exact integer helpers of the number-format engine: powers of ten and decimal digits of 128-bit integers, without any culture.</summary>
internal static class DecimalMath
{
    /// <summary>The largest exponent of ten that fits <see cref="UInt128"/> (10^38 is below 2^127).</summary>
    internal const int MaxPowerOfTen = 38;

    /// <summary>The length of a buffer that holds every <see cref="UInt128"/> in decimal digits.</summary>
    internal const int MaxUInt128Digits = 39;

    private static readonly UInt128[] s_powersOfTen = BuildPowersOfTen();

    /// <summary>Gets 10 to the power <paramref name="exponent"/>.</summary>
    /// <param name="exponent">The exponent, 0 to <see cref="MaxPowerOfTen"/>.</param>
    /// <returns>The power of ten.</returns>
    public static UInt128 PowerOfTen(int exponent)
    {
        return s_powersOfTen[exponent];
    }

    /// <summary>Writes the decimal digits of a value, most significant first, without leading zeros (0 is "0").</summary>
    /// <param name="value">The value.</param>
    /// <param name="destination">A buffer of at least <see cref="MaxUInt128Digits"/> characters.</param>
    /// <returns>The number of characters written.</returns>
    public static int WriteDigits(UInt128 value, Span<char> destination)
    {
        Span<char> reversed = stackalloc char[MaxUInt128Digits];
        int length = 0;
        do
        {
            reversed[length++] = (char)('0' + (int)(value % 10));
            value /= 10;
        }
        while (value != UInt128.Zero);

        for (int i = 0; i < length; i++)
        {
            destination[i] = reversed[length - 1 - i];
        }

        return length;
    }

    /// <summary>Writes a value with at least a number of digits, padded with leading zeros, to a writer.</summary>
    /// <param name="value">The value.</param>
    /// <param name="minimumDigits">The least number of digits.</param>
    /// <param name="writer">The destination.</param>
    public static void WriteNumber(UInt128 value, int minimumDigits, ref CharWriter writer)
    {
        Span<char> digits = stackalloc char[MaxUInt128Digits];
        int length = WriteDigits(value, digits);
        for (int pad = length; pad < minimumDigits; pad++)
        {
            writer.Write('0');
        }

        for (int i = 0; i < length; i++)
        {
            writer.Write(digits[i]);
        }
    }

    private static UInt128[] BuildPowersOfTen()
    {
        var powers = new UInt128[MaxPowerOfTen + 1];
        powers[0] = UInt128.One;
        for (int i = 1; i < powers.Length; i++)
        {
            powers[i] = powers[i - 1] * 10;
        }

        return powers;
    }
}
