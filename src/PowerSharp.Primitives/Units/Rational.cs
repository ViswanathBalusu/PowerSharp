// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives;

/// <summary>
/// A numerator and denominator pair, the value of the ECMA-376 complex type <c>CT_Ratio</c> (attributes <c>n</c>
/// and <c>d</c>, both required <c>xsd:long</c>), used for example by view scales. It is not the percentage
/// type <c>Ratio</c> (<c>ST_Percentage</c>).
/// </summary>
/// <remarks>
/// <para>
/// The pair is kept exactly as written, so that <c>100/100</c> and <c>1/1</c> stay different structural values and
/// a file round-trips unchanged (FR-CORE-065, SR-CORE-044). Record equality (<c>==</c>, <see cref="object.Equals(object?)"/>)
/// is structural; <see cref="ValueEquals"/> compares the represented numbers. Every <see cref="long"/> value is valid
/// for both parts, including negative numbers and zero. <c>default(Rational)</c> is <c>0/0</c> and therefore has a
/// zero denominator.
/// </para>
/// <para>
/// A zero denominator is not a number. A reader keeps such a pair for round-trip and reports it once per part with
/// diagnostic PS0430 (ZeroDenominator, warning, FR-CORE-066); a consumer that needs the value treats the pair as
/// <c>1/1</c>. This type does not do that substitution: <see cref="ToDouble"/> throws for a zero denominator, and the
/// consumer checks <c>Denominator == 0</c> first. Reporting is the job of the reader, not of this value type.
/// </para>
/// </remarks>
/// <param name="Numerator">The numerator (<c>n</c>) as written.</param>
/// <param name="Denominator">The denominator (<c>d</c>) as written. Zero is kept but has no value.</param>
public readonly record struct Rational(long Numerator, long Denominator)
{
    /// <summary>Converts the pair to a <see cref="double"/> as <c>Numerator / Denominator</c>.</summary>
    /// <returns>The quotient, computed in double precision. The result is not rounded to any unit.</returns>
    /// <exception cref="InvalidOperationException">The denominator is zero. A consumer of a pair read from a file treats it as <c>1/1</c> instead (PS0430).</exception>
    public double ToDouble()
    {
        if (Denominator == 0)
        {
            throw new InvalidOperationException("A rational number with a zero denominator has no value.");
        }

        if (Numerator == 0)
        {
            // 0 / negative would otherwise give negative zero; the value of 0/d is plain zero.
            return 0.0;
        }

        return (double)Numerator / Denominator;
    }

    /// <summary>Returns the pair in lowest terms.</summary>
    /// <remarks>
    /// The numerator and denominator are divided by their greatest common divisor, and the sign is moved to the
    /// numerator so that the denominator is positive, with one exception: when the sign cannot be moved without
    /// leaving the <see cref="long"/> range (for example <c>3/-9223372036854775808</c>), the denominator stays negative.
    /// Zero becomes <c>0/1</c>. A pair with a zero denominator cannot be reduced and is returned unchanged.
    /// </remarks>
    /// <returns>The reduced pair, which <see cref="ValueEquals"/> this pair (unless the denominator is zero).</returns>
    public Rational Reduce()
    {
        if (Denominator == 0)
        {
            return this;
        }

        Int128 numerator = Numerator;
        Int128 denominator = Denominator;
        Int128 divisor = GreatestCommonDivisor(Int128.Abs(numerator), Int128.Abs(denominator));
        numerator /= divisor;
        denominator /= divisor;

        if (denominator < 0)
        {
            Int128 flippedNumerator = -numerator;
            Int128 flippedDenominator = -denominator;
            if (flippedNumerator >= long.MinValue && flippedNumerator <= long.MaxValue && flippedDenominator <= long.MaxValue)
            {
                numerator = flippedNumerator;
                denominator = flippedDenominator;
            }
        }

        return new Rational((long)numerator, (long)denominator);
    }

    /// <summary>Tells whether two pairs represent the same number, so that <c>100/100</c> equals <c>1/1</c> and <c>2/-4</c> equals <c>-1/2</c>.</summary>
    /// <remarks>
    /// The comparison cross-multiplies in 128 bits and cannot overflow. A pair with a zero denominator has no value:
    /// it is value-equal only to a pair that also has a zero denominator and the same numerator, and never to a pair
    /// with a nonzero denominator.
    /// </remarks>
    /// <param name="other">The pair to compare with.</param>
    /// <returns><see langword="true"/> when both pairs represent the same number.</returns>
    public bool ValueEquals(Rational other)
    {
        if (Denominator == 0 || other.Denominator == 0)
        {
            return Denominator == other.Denominator && Numerator == other.Numerator;
        }

        return (Int128)Numerator * other.Denominator == (Int128)other.Numerator * Denominator;
    }

    private static Int128 GreatestCommonDivisor(Int128 a, Int128 b)
    {
        while (b != 0)
        {
            (a, b) = (b, a % b);
        }

        return a;
    }
}
