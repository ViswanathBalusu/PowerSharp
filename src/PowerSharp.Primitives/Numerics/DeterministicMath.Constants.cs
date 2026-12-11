// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Constants of the deterministic trigonometric functions (spec 04 section 6.6, FR-CORE-110, FR-CORE-111, FR-CORE-113).
//
// DERIVATION
//
// Every constant here was derived for PowerSharp from published methods; nothing is copied from a library
// (open question 8 of spec 04, default "derive from published methods"). The derivation used arbitrary-precision
// arithmetic (70 significant digits, Wolfram Language) and is reproducible:
//
// 1. Minimax polynomials (Remez exchange algorithm, 12 iterations, 1,500 sample points per iteration, extrema
//    refined by golden-section search). With P(z) the polynomial in z = x * x:
//      sin x = x + x^3 * (S1 + S2 z + ... + S6 z^5)       fit of (sin x - x) / x^3 on z in [0, 0.79^2], weight z
//      cos x = 1 - z / 2 + z^2 * (C1 + C2 z + ... + C6 z^5)   fit of (cos x - 1 + z / 2) / z^2, weight z^2
//      atan u = u + u * z * (A1 + A2 z + ... + A5 z^4)    fit of (atan u / u - 1) / z on z in [0, 1/256], weight z
//      tan x = x + x^3 * (T1 + T2 z + ... + T15 z^14)     fit of (tan x - x) / x^3 on z in [0, 0.79^2], weight z
//    The weight turns the fitted error into the error relative to the leading term x (sin, atan, tan) or to the
//    result (cos, which is at least 0.69 on the interval), which is what a final rounding sees. The interval for the
//    trigonometric kernels is |x| <= 0.79, a little wider than pi/4 = 0.7854, because the range reduction may leave
//    an argument marginally beyond pi/4.
//
// 2. Rounding of the coefficients to double. Rounding every coefficient independently would add about one half
//    unit of the last place of the leading coefficient times z, which is as large as the approximation error. So
//    the coefficients are rounded one at a time, lowest degree first: after each is rounded to the nearest double
//    the remaining ones are refitted by Remez with the rounded ones fixed. The maximum weighted error over 3,000
//    to 4,000 sample points was then measured with the rounded coefficients evaluated exactly:
//      sin kernel   3.74e-18   (2^-57.9 relative to x)
//      cos kernel   5.1e-20    (2^-64 absolute, result >= 0.69)
//      atan kernel  1.5e-19    (2^-62.6 relative to u)
//      tan kernel   3.6e-18    (2^-57.9 relative to x)
//    Each is at most 0.04 unit of the last place of the value it approximates; the evaluation in double adds the
//    rounding errors analyzed in DeterministicMath.Trig.cs.
//
// 3. Pieces of pi / 2 for Cody-Waite range reduction. P1 holds the leading 33 bits of pi / 2, P2 the next 33 bits
//    (32 significant), P3 the next 33 bits (30 significant) and P4 is the rest rounded to double, so that
//    P1 + P2 + P3 + P4 differs from pi / 2 by less than 2^-160 relative. Each of P1, P2 and P3 has at most 33
//    significant bits, so n * Pk is exact in double for every integer |n| < 2^20.
//
// 4. Double-double constants (value = Hi + Lo): Hi is the double nearest the value and Lo is the double nearest
//    the remainder, so Hi + Lo is within 2^-107 relative of the value. This covers pi, pi / 2 and atan(k / 8).
//
// 5. 2 / pi to 1,536 bits for Payne-Hanek reduction: the integer part of 2 / pi * 2^1536 written as 24
//    big-endian 64-bit words. Word j holds the fraction bits 64 j + 1 .. 64 j + 64 (bit i has weight 2^-i). The
//    test project recomputes the table from Machin's formula with System.Numerics.BigInteger and compares it.
//
// The decimal literals below have 21 significant digits, so the C# compiler parses each to the exact double that
// was derived (the doubles are exactly representable and the literals are within 5e-22 relative of them).
using System;

namespace PowerSharp.Primitives.Geometry;

public static partial class DeterministicMath
{
    // ---- Cody-Waite pieces of pi / 2 and the range-reduction thresholds -----------------------------------------

    /// <summary>The leading 33 bits of pi / 2 (exactly 1686629713 / 2^30).</summary>
    internal const double PiOver2Part1 = 1.57079632673412561416E+0;

    /// <summary>The next 33 bits of pi / 2 (32 significant bits).</summary>
    internal const double PiOver2Part2 = 6.07710050630396597659E-11;

    /// <summary>The 33 bits of pi / 2 after <see cref="PiOver2Part2"/> (30 significant bits).</summary>
    internal const double PiOver2Part3 = 2.02226624871116645579E-21;

    /// <summary>pi / 2 minus the first three parts, rounded to double.</summary>
    internal const double PiOver2Part4 = 8.47842766036889956997E-32;

    /// <summary>2 / pi rounded to double.</summary>
    internal const double TwoOverPi = 6.36619772367581382432E-1;

    /// <summary>pi / 2 as a double-double: the high part.</summary>
    internal const double PiOver2Hi = 1.57079632679489655799E+0;

    /// <summary>pi / 2 as a double-double: the low part.</summary>
    internal const double PiOver2Lo = 6.12323399573676603586E-17;

    /// <summary>pi as a double-double: the high part.</summary>
    internal const double PiHi = 3.14159265358979311599E+0;

    /// <summary>pi as a double-double: the low part.</summary>
    internal const double PiLo = 1.22464679914735320717E-16;

    /// <summary>pi / 4 rounded to double.</summary>
    internal const double PiOver4 = 7.85398163397448278999E-1;

    /// <summary>3 pi / 4 rounded to double.</summary>
    internal const double ThreePiOver4 = 2.35619449019234483699E+0;

    /// <summary>The largest argument that needs no range reduction: pi / 4 rounded to double.</summary>
    internal const double NoReductionLimit = PiOver4;

    /// <summary>Cody-Waite handles arguments below 2^20 (n * Pk stays exact); Payne-Hanek takes the rest.</summary>
    internal const double MediumReductionLimit = 1048576.0;

    /// <summary>Below 2^-27 sin x and tan x round to x and cos x rounds to 1.</summary>
    internal const double TinyArgument = 7.450580596923828125E-09;

    // ---- Thresholds and scale factors of the arctangent and of the Dekker products (all exact powers of two) ----------

    /// <summary>2^-30: ratios below this return the quotient itself, because atan(a) differs from a by less than 2^-60 relative.</summary>
    internal const double TinyRatio = 9.31322574615478515625E-10;

    /// <summary>2^500: above this the operands of the residual are scaled down.</summary>
    internal const double LargeScaleLimit = 3.273390607896142E+150;

    /// <summary>2^-400: below this the operands of the residual are scaled up.</summary>
    internal const double SmallScaleLimit = 3.8725919148493183E-121;

    /// <summary>2^-550.</summary>
    internal const double ScaleDown = 2.7133285516175262E-166;

    /// <summary>2^550.</summary>
    internal const double ScaleUp = 3.6855101804897865E+165;

    /// <summary>2^27 + 1, the Veltkamp splitting constant for 53-bit doubles.</summary>
    internal const double SplitFactor = 134217729.0;

    // ---- Sine kernel: sin y = y + y^3 * (S1 + S2 z + ... + S6 z^5) -----------------------------------------------

    internal const double SinS1 = -1.66666666666666296592E-1;
    internal const double SinS2 = 8.33333333332178689822E-3;
    internal const double SinS3 = -1.98412698292810209428E-4;
    internal const double SinS4 = 2.75573135016125447357E-6;
    internal const double SinS5 = -2.50507272640690753382E-8;
    internal const double SinS6 = 1.58949519957318086469E-10;

    // ---- Cosine kernel: cos y = 1 - z / 2 + z^2 * (C1 + C2 z + ... + C6 z^5) ---------------------------------------

    internal const double CosC1 = 4.16666666666665949647E-2;
    internal const double CosC2 = -1.38888888888732920864E-3;
    internal const double CosC3 = 2.48015872889352822410E-5;
    internal const double CosC4 = -2.75573141873037742805E-7;
    internal const double CosC5 = 2.08756999778726131674E-9;
    internal const double CosC6 = -1.13584008637966999620E-11;

    // ---- Tangent kernel: tan y = y + y^3 * (T1 + T2 z + ... + T15 z^14) -----------------------------------------

    internal const double TanT1 = 3.33333333333333925452E-1;
    internal const double TanT2 = 1.33333333333235354301E-1;
    internal const double TanT3 = 5.39682539738938135687E-2;
    internal const double TanT4 = 2.18694883723030003563E-2;
    internal const double TanT5 = 8.86323835544730251334E-3;
    internal const double TanT6 = 3.59209641077625494234E-3;
    internal const double TanT7 = 1.45607692029834788656E-3;
    internal const double TanT8 = 5.88709896123393240825E-4;
    internal const double TanT9 = 2.44296406435830486952E-4;
    internal const double TanT10 = 8.21780021769224995392E-5;
    internal const double TanT11 = 6.97130456505747390059E-5;
    internal const double TanT12 = -2.87574322041705743085E-5;
    internal const double TanT13 = 5.12226352224931145117E-5;
    internal const double TanT14 = -2.55456004393589829919E-5;
    internal const double TanT15 = 1.00800705369068615424E-5;

    // ---- Arctangent kernel: atan u = u + u * z * (A1 + A2 z + ... + A5 z^4), |u| <= 1/16 -------------------------

    internal const double AtanA1 = -3.33333333333331649495E-1;
    internal const double AtanA2 = 1.99999999993848293078E-1;
    internal const double AtanA3 = -1.42857135579544075598E-1;
    internal const double AtanA4 = 1.11107357086976804572E-1;
    internal const double AtanA5 = -9.00297236673127526662E-2;

    /// <summary>The high parts of atan(k / 8) for k = 0..8 (index 0 is zero and unused by the reduction).</summary>
    internal static ReadOnlySpan<double> AtanTableHi =>
    [
        0.0,
        1.24354994546761438156E-1,
        2.44978663126864143473E-1,
        3.58770670270572245019E-1,
        4.63647609000806093515E-1,
        5.58599315343562441427E-1,
        6.43501108793284370968E-1,
        7.18829999621624526895E-1,
        7.85398163397448278999E-1,
    ];

    /// <summary>The low parts of atan(k / 8) for k = 0..8.</summary>
    internal static ReadOnlySpan<double> AtanTableLo =>
    [
        0.0,
        -3.12532414245393831072E-18,
        1.06987556187344513929E-17,
        -2.46238155826386348549E-17,
        2.26987774529616870924E-17,
        -5.45563054859162639416E-18,
        1.58347850514442861738E-17,
        -2.14783884444569830185E-17,
        3.06161699786838301793E-17,
    ];

    /// <summary>
    /// The first 1,536 bits of 2 / pi as 24 big-endian words: bit i of the fraction (weight 2^-i, i from 1) is bit
    /// 63 - ((i - 1) mod 64) of word (i - 1) / 64.
    /// </summary>
    internal static ReadOnlySpan<ulong> TwoOverPiBits =>
    [
        0xa2f9836e4e441529UL,
        0xfc2757d1f534ddc0UL,
        0xdb6295993c439041UL,
        0xfe5163abdebbc561UL,
        0xb7246e3a424dd2e0UL,
        0x06492eea09d1921cUL,
        0xfe1deb1cb129a73eUL,
        0xe88235f52ebb4484UL,
        0xe99c7026b45f7e41UL,
        0x3991d639835339f4UL,
        0x9c845f8bbdf9283bUL,
        0x1ff897ffde05980fUL,
        0xef2f118b5a0a6d1fUL,
        0x6d367ecf27cb09b7UL,
        0x4f463f669e5fea2dUL,
        0x7527bac7ebe5f17bUL,
        0x3d0739f78a5292eaUL,
        0x6bfb5fb11f8d5d08UL,
        0x56033046fc7b6babUL,
        0xf0cfbc209af4361dUL,
        0xa9e391615ee61b08UL,
        0x6599855f14a06840UL,
        0x8dffd8804d732731UL,
        0x06061556ca73a8c9UL,
    ];
}
