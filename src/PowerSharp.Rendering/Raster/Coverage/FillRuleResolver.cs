// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Rendering.Raster.Coverage;

/// <summary>
/// Turns the signed coverage numerator of a pixel into its 8-bit coverage under a fill rule (spec 25 section 6.3 steps 5 and 6,
/// FR-RAS-042, RR-RAS-002, T25.01.04).
/// </summary>
/// <remarks>
/// <para>
/// The numerator n = C × 512 − area of the row sweep is the signed area of the pixel square right of the edges in units of 1/131,072 of
/// a pixel (a pixel is 256 × 512 units): coverage = n ÷ 131,072. <c>NonZero</c> clamps the magnitude: f = min(131,072, |n|).
/// <c>EvenOdd</c> folds it with the triangle wave of period 2: f = |n| mod 262,144, then f when f ≤ 131,072 and 262,144 − f otherwise.
/// The 8-bit coverage is (f × 255 + 65,536) &gt;&gt; 17, which is round(f ÷ 131,072 × 255) with halves up.
/// </para>
/// <para>
/// All arithmetic is integer: |n| is formed in 64 bits, so even <see cref="int.MinValue"/> (a wrapped sum, outside the range in which
/// the sweep is exact) has a defined result, and f × 255 is at most 33,423,360. The result is identical on every platform (RR-RAS-011).
/// </para>
/// </remarks>
internal static class FillRuleResolver
{
    /// <summary>The numerator of a fully covered pixel: 256 × 512 = 131,072.</summary>
    internal const int FullCoverage = 1 << 17;

    // The period of the even-odd triangle wave: two full pixels.
    private const int Period = FullCoverage * 2;

    /// <summary>
    /// Folds the signed coverage numerator under a fill rule: the result is the unsigned coverage in units of 1/131,072, from 0 to
    /// <see cref="FullCoverage"/> (step 5).
    /// </summary>
    /// <param name="rule">The fill rule.</param>
    /// <param name="numerator">The signed coverage numerator n = C × 512 − area.</param>
    /// <returns>The coverage f in [0, 131,072].</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rule"/> is not <see cref="FillRule.NonZero"/> or <see cref="FillRule.EvenOdd"/>.</exception>
    internal static int Fold(FillRule rule, int numerator)
    {
        long magnitude = Math.Abs((long)numerator);
        switch (rule)
        {
            case FillRule.NonZero:
                return (int)Math.Min(FullCoverage, magnitude);
            case FillRule.EvenOdd:
                int f = (int)(magnitude % Period);
                return f <= FullCoverage ? f : Period - f;
            default:
                throw new ArgumentOutOfRangeException(nameof(rule), rule, "The fill rule is not NonZero or EvenOdd.");
        }
    }

    /// <summary>Converts a folded coverage to 8 bits: (f × 255 + 65,536) &gt;&gt; 17 (step 6).</summary>
    /// <param name="folded">The coverage in units of 1/131,072, from 0 to <see cref="FullCoverage"/>.</param>
    /// <returns>The coverage from 0 to 255.</returns>
    internal static byte ToByte(int folded)
    {
        return (byte)((folded * 255 + (FullCoverage >> 1)) >> 17);
    }

    /// <summary>The 8-bit coverage of a pixel with the signed numerator <paramref name="numerator"/> under <paramref name="rule"/>.</summary>
    /// <param name="rule">The fill rule.</param>
    /// <param name="numerator">The signed coverage numerator n = C × 512 − area.</param>
    /// <returns>The coverage from 0 to 255.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rule"/> is not <see cref="FillRule.NonZero"/> or <see cref="FillRule.EvenOdd"/>.</exception>
    internal static byte Resolve(FillRule rule, int numerator)
    {
        return ToByte(Fold(rule, numerator));
    }
}
