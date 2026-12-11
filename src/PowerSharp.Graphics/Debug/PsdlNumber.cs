// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Graphics.Debug;

/// <summary>
/// The number form of the PSDL text format (docs/formats/psdl-text.md section 3, FR-DLS-091): a float is rounded to a multiple of 1/4096
/// and written as the shortest decimal that reads back as the same multiple. The arithmetic is integer only, so the text does not depend on
/// the culture, the platform or the runtime version.
/// </summary>
internal static class PsdlNumber
{
    /// <summary>The longest text of a number that is not in exponent form: a sign, 11 digits, a point and 4 decimals fit in 24 characters.</summary>
    internal const int MaxPlainLength = 24;

    // Floats whose magnitude is at least this are not rounded (2^31).
    private const double RoundingLimit = 2147483648.0;

    private const double StepsPerUnit = 4096.0;

    // The decimals that the shortest form needs are at most 4: at four decimals the nearest decimal is within half a unit of the last
    // decimal (0.00005) of the value, which is less than half of a step (0.000122), so the search of section 3 always stops by k = 4.
    private static readonly ulong[] s_powersOfTen = [1UL, 10UL, 100UL, 1_000UL, 10_000UL];

    /// <summary>Gets the number of 1/4096 steps that a value rounds to (ties to even), or <see langword="null"/> for a value that is not rounded.</summary>
    /// <param name="value">The float.</param>
    /// <returns>The step count, or <see langword="null"/> when the magnitude is 2^31 or more or the value is not a number.</returns>
    internal static long? Steps(float value)
    {
        double d = value;
        if (!(Math.Abs(d) < RoundingLimit))
        {
            return null;
        }

        return (long)Math.Round(d * StepsPerUnit, MidpointRounding.ToEven);
    }

    /// <summary>Tells whether two floats are the same number of the text format (they round to the same step count, or are the same float when not rounded).</summary>
    /// <param name="left">The first float.</param>
    /// <param name="right">The second float.</param>
    /// <returns><see langword="true"/> when the writer writes both the same way.</returns>
    internal static bool SameNumber(float left, float right)
    {
        long? a = Steps(left);
        long? b = Steps(right);
        if (a is { } x && b is { } y)
        {
            return x == y;
        }

        return a is null && b is null && left.Equals(right);
    }

    /// <summary>Tells whether a float is written as the given whole number.</summary>
    /// <param name="value">The float.</param>
    /// <param name="whole">The whole number, in magnitude far below 2^31.</param>
    /// <returns><see langword="true"/> when <paramref name="value"/> rounds to <paramref name="whole"/>.</returns>
    internal static bool IsWhole(float value, int whole)
    {
        return Steps(value) is { } steps && steps == whole * 4096L;
    }

    /// <summary>Writes a float as text.</summary>
    /// <param name="value">The float.</param>
    /// <param name="destination">The span that receives the text; at least <see cref="MaxPlainLength"/> characters, more for a value of 2^31 or more.</param>
    /// <returns>The number of characters written.</returns>
    internal static int Write(float value, Span<char> destination)
    {
        if (Steps(value) is not { } steps)
        {
            // Magnitudes of 2^31 and more (and values that are not numbers) do not occur on a page; this keeps the writer total.
            return WriteLarge(value, destination);
        }

        if (steps == 0)
        {
            destination[0] = '0';
            return 1;
        }

        ulong magnitude = (ulong)(steps < 0 ? -steps : steps);
        ulong whole = 0;
        int decimals = 0;
        for (; decimals < s_powersOfTen.Length; decimals++)
        {
            ulong scale = s_powersOfTen[decimals];
            ulong nearest = ((2UL * magnitude * scale) + 4096UL) >> 13;
            ulong back = nearest << 12;
            ulong target = magnitude * scale;
            ulong error = back >= target ? back - target : target - back;
            if (2UL * error < scale)
            {
                whole = nearest;
                break;
            }
        }

        Span<char> digits = stackalloc char[MaxPlainLength];
        int count = 0;
        do
        {
            digits[count++] = (char)('0' + (int)(whole % 10UL));
            whole /= 10UL;
        }
        while (whole != 0);

        int length = 0;
        if (steps < 0)
        {
            destination[length++] = '-';
        }

        if (decimals == 0)
        {
            for (int i = count - 1; i >= 0; i--)
            {
                destination[length++] = digits[i];
            }

            return length;
        }

        if (count <= decimals)
        {
            destination[length++] = '0';
            destination[length++] = '.';
            for (int i = count; i < decimals; i++)
            {
                destination[length++] = '0';
            }

            for (int i = count - 1; i >= 0; i--)
            {
                destination[length++] = digits[i];
            }

            return length;
        }

        for (int i = count - 1; i >= decimals; i--)
        {
            destination[length++] = digits[i];
        }

        destination[length++] = '.';
        for (int i = decimals - 1; i >= 0; i--)
        {
            destination[length++] = digits[i];
        }

        return length;
    }

    /// <summary>Writes a float as a string, for tests and messages.</summary>
    /// <param name="value">The float.</param>
    /// <returns>The text of the number.</returns>
    internal static string ToText(float value)
    {
        Span<char> buffer = stackalloc char[64];
        return new string(buffer[..Write(value, buffer)]);
    }

    private static int WriteLarge(float value, Span<char> destination)
    {
        string text = value.ToString("R", CultureInfo.InvariantCulture);
        text.CopyTo(destination);
        return text.Length;
    }
}
