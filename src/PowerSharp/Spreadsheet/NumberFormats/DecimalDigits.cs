// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// A number as a string of at most 15 significant decimal digits and a decimal exponent, the form every rounding of the number-format
/// engine works on (spec 16 section 6.13.8, FR-CHM-367). <see cref="FromDouble(double)"/> rounds the exact decimal expansion of a
/// binary64 value, half away from zero, to 15 significant digits. <see cref="RoundToDecimals(int)"/> and
/// <see cref="RoundToSignificant(int)"/> then round that digit string, half away from zero, to the displayed precision. Nothing
/// multiplies or divides binary values, so 1.005 with two decimals gives 1.01 and 0.285 gives 0.29, as Excel shows. No member reads
/// the host culture, and no member allocates on the heap.
/// </summary>
/// <remarks>
/// The value is <c>±Mantissa × 10^(Exponent − 14)</c>, where <see cref="Mantissa"/> has exactly 15 digits (trailing zeros padded)
/// or is 0. Rounding is exact because a half is decided by the first dropped digit alone: the exact expansion is at or above the
/// half exactly when that digit is 5 or more.
/// </remarks>
internal readonly record struct DecimalDigits
{
    /// <summary>The number of significant digits that <see cref="FromDouble(double)"/> keeps.</summary>
    internal const int MaxSignificantDigits = 15;

    private const long Unit = 100_000_000_000_000L;
    private const long Limit = 1_000_000_000_000_000L;
    private const uint LimbBase = 1_000_000_000;
    private const int LimbDigits = 9;

    // The largest exact expansion is 5^1074 times a 53-bit integer, 767 digits or 86 limbs; 2^1023 times it has 309 digits.
    private const int LimbCapacity = 96;

    private static readonly long[] s_powersOfTen =
    [
        1L, 10L, 100L, 1_000L, 10_000L, 100_000L, 1_000_000L, 10_000_000L, 100_000_000L, 1_000_000_000L, 10_000_000_000L,
        100_000_000_000L, 1_000_000_000_000L, 10_000_000_000_000L, 100_000_000_000_000L, 1_000_000_000_000_000L,
    ];

    // 5^0 .. 5^13; 5^13 is the largest power of five below 2^32.
    private static readonly uint[] s_powersOfFive =
    [
        1u, 5u, 25u, 125u, 625u, 3_125u, 15_625u, 78_125u, 390_625u, 1_953_125u, 9_765_625u, 48_828_125u, 244_140_625u, 1_220_703_125u,
    ];

    private DecimalDigits(bool isNegative, long mantissa, int exponent)
    {
        IsNegative = isNegative;
        Mantissa = mantissa;
        Exponent = exponent;
    }

    /// <summary>Gets a value that tells whether the number came from a value below zero. It stays set when rounding gives zero, and negative zero is not negative.</summary>
    public bool IsNegative { get; }

    /// <summary>Gets the 15 significant digits as an integer from 10^14 to 10^15 − 1, with trailing zeros padded, or 0 for zero.</summary>
    public long Mantissa { get; }

    /// <summary>Gets the decimal position of the first digit, so 10^<see cref="Exponent"/> ≤ |value| &lt; 10^(<see cref="Exponent"/> + 1); 0 for zero.</summary>
    public int Exponent { get; }

    /// <summary>Gets a value that tells whether the number is zero.</summary>
    public bool IsZero => Mantissa == 0;

    /// <summary>Gets the number of significant digits without the trailing zeros; 0 for zero.</summary>
    public int TrimmedDigitCount
    {
        get
        {
            if (Mantissa == 0)
            {
                return 0;
            }

            long rest = Mantissa;
            int digits = MaxSignificantDigits;
            while (rest % 10 == 0)
            {
                rest /= 10;
                digits--;
            }

            return digits;
        }
    }

    /// <summary>Gets the decimal position of the last digit that is not zero (negative below the decimal point); 0 for zero.</summary>
    public int LowestPosition => Mantissa == 0 ? 0 : Exponent - (TrimmedDigitCount - 1);

    /// <summary>Rounds the exact decimal expansion of a finite binary64 value, half away from zero, to 15 significant digits.</summary>
    /// <param name="value">The finite value. Negative zero gives zero.</param>
    /// <returns>The digits.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is NaN or an infinity.</exception>
    public static DecimalDigits FromDouble(double value)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), "A number-format value must be finite.");
        }

        ulong bits = BitConverter.DoubleToUInt64Bits(value);
        bool negative = value < 0;
        int biased = (int)((bits >> 52) & 0x7FF);
        ulong fraction = bits & 0xF_FFFF_FFFF_FFFFUL;
        ulong significand = biased == 0 ? fraction : fraction | (1UL << 52);
        int power = biased == 0 ? -1074 : biased - 1075;
        if (significand == 0)
        {
            return default;
        }

        int trailing = BitOperations.TrailingZeroCount(significand);
        significand >>= trailing;
        power += trailing;

        if (power >= 0 && BitOperations.Log2(significand) + power < 64)
        {
            return FromInteger(negative, significand << power);
        }

        return FromBigExpansion(negative, significand, power);
    }

    /// <summary>Rounds to a number of decimal places, half away from zero.</summary>
    /// <param name="decimals">The number of digits kept after the decimal point. A negative number rounds to tens, hundreds and so on.</param>
    /// <returns>
    /// The rounded digits. Rounding that carries into a new digit raises <see cref="Exponent"/> by one. A value that rounds to zero
    /// is zero but keeps <see cref="IsNegative"/>.
    /// </returns>
    public DecimalDigits RoundToDecimals(int decimals)
    {
        if (Mantissa == 0)
        {
            return this;
        }

        // The number of digits that survive: the digits from position Exponent down to position -decimals.
        long kept = (long)Exponent + decimals + 1;
        if (kept >= MaxSignificantDigits)
        {
            return this;
        }

        if (kept < 0)
        {
            return new DecimalDigits(IsNegative, 0, 0);
        }

        if (kept == 0)
        {
            // The value is below one unit of the last kept place. It rounds to that unit when its first digit is 5 or more.
            return Mantissa >= 5 * Unit ? new DecimalDigits(IsNegative, Unit, Exponent + 1) : new DecimalDigits(IsNegative, 0, 0);
        }

        long divisor = s_powersOfTen[MaxSignificantDigits - (int)kept];
        long quotient = Mantissa / divisor;
        long remainder = Mantissa % divisor;
        if (remainder * 2 >= divisor)
        {
            quotient++;
        }

        if (quotient == s_powersOfTen[(int)kept])
        {
            return new DecimalDigits(IsNegative, Unit, Exponent + 1);
        }

        return new DecimalDigits(IsNegative, quotient * divisor, Exponent);
    }

    /// <summary>Rounds to a number of significant digits, half away from zero.</summary>
    /// <param name="digits">The number of digits kept, at least 1.</param>
    /// <returns>The rounded digits; see <see cref="RoundToDecimals(int)"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="digits"/> is less than 1.</exception>
    public DecimalDigits RoundToSignificant(int digits)
    {
        if (digits < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(digits), "At least one significant digit is kept.");
        }

        return Mantissa == 0 ? this : RoundToDecimals(digits - 1 - Exponent);
    }

    /// <summary>Multiplies by a power of ten exactly, as a percent sign (100) or a scaling comma (1/1,000) does before the rounding of the displayed precision.</summary>
    /// <param name="power">The exponent of ten.</param>
    /// <returns>The same digits with <see cref="Exponent"/> raised by <paramref name="power"/>; zero stays zero.</returns>
    public DecimalDigits ScaleByPowerOfTen(int power)
    {
        return Mantissa == 0 ? this : new DecimalDigits(IsNegative, Mantissa, Exponent + power);
    }

    /// <summary>Gets the digit at a decimal position: 0 is the units place, 1 the tens and −1 the tenths.</summary>
    /// <param name="position">The decimal position.</param>
    /// <returns>The digit from 0 to 9. Positions above the first digit and below the 15th give 0.</returns>
    public int DigitAt(int position)
    {
        long index = (long)Exponent - position;
        if (Mantissa == 0 || index < 0 || index >= MaxSignificantDigits)
        {
            return 0;
        }

        return (int)(Mantissa / s_powersOfTen[MaxSignificantDigits - 1 - (int)index] % 10);
    }

    private static DecimalDigits FromInteger(bool negative, ulong value)
    {
        int digits = CountDigits(value);
        if (digits <= MaxSignificantDigits)
        {
            return new DecimalDigits(negative, (long)value * s_powersOfTen[MaxSignificantDigits - digits], digits - 1);
        }

        // 16 to 20 digits: at most five digits are dropped.
        ulong divisor = (ulong)s_powersOfTen[digits - MaxSignificantDigits];
        ulong quotient = value / divisor;
        ulong remainder = value % divisor;
        int exponent = digits - 1;
        if (remainder * 2 >= divisor)
        {
            quotient++;
            if (quotient == Limit)
            {
                quotient = Unit;
                exponent++;
            }
        }

        return new DecimalDigits(negative, (long)quotient, exponent);
    }

    private static DecimalDigits FromBigExpansion(bool negative, ulong significand, int power)
    {
        // significand × 2^power as base-10^9 limbs: an integer times 2^power, or times 5^-power over 10^-power.
        Span<uint> limbs = stackalloc uint[LimbCapacity];
        int count = 0;
        for (ulong rest = significand; rest != 0; rest /= LimbBase)
        {
            limbs[count++] = (uint)(rest % LimbBase);
        }

        int scale = 0;
        if (power >= 0)
        {
            for (int remaining = power; remaining > 0;)
            {
                int step = Math.Min(remaining, 29);
                MultiplyBySmall(limbs, ref count, 1u << step);
                remaining -= step;
            }
        }
        else
        {
            scale = power;
            for (int remaining = -power; remaining > 0;)
            {
                int step = Math.Min(remaining, 13);
                MultiplyBySmall(limbs, ref count, s_powersOfFive[step]);
                remaining -= step;
            }
        }

        int totalDigits = ((count - 1) * LimbDigits) + CountDigits(limbs[count - 1]);
        int exponent = totalDigits - 1 + scale;

        // The first 16 digits. The 16th decides the rounding: the exact expansion is at least half a unit of the 15th digit
        // exactly when it is 5 or more.
        ulong head = 0;
        for (int i = 0; i < MaxSignificantDigits + 1; i++)
        {
            int position = totalDigits - 1 - i;
            uint digit = 0;
            if (position >= 0)
            {
                uint limb = limbs[position / LimbDigits];
                digit = limb / (uint)s_powersOfTen[position % LimbDigits] % 10;
            }

            head = (head * 10) + digit;
        }

        ulong mantissa = head / 10;
        if (head % 10 >= 5)
        {
            mantissa++;
            if (mantissa == Limit)
            {
                mantissa = Unit;
                exponent++;
            }
        }

        return new DecimalDigits(negative, (long)mantissa, exponent);
    }

    private static void MultiplyBySmall(Span<uint> limbs, ref int count, uint factor)
    {
        ulong carry = 0;
        for (int i = 0; i < count; i++)
        {
            ulong current = ((ulong)limbs[i] * factor) + carry;
            limbs[i] = (uint)(current % LimbBase);
            carry = current / LimbBase;
        }

        while (carry != 0)
        {
            limbs[count++] = (uint)(carry % LimbBase);
            carry /= LimbBase;
        }
    }

    private static int CountDigits(ulong value)
    {
        int digits = 1;
        while (value >= 10)
        {
            value /= 10;
            digits++;
        }

        return digits;
    }
}
