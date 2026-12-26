// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.Intrinsics;
using PowerSharp.Graphics.Paints;

namespace PowerSharp.Rendering.Raster.Paints;

/// <summary>
/// Maps the unbounded parameter of a gradient into [0, 1] by the extend mode of the paint (spec 25 section 4.7, FR-RAS-131, FR-RAS-132,
/// RR-RAS-008, T25.03.03), before the entry of the gradient table is chosen with <see cref="GradientLut.IndexOf"/>. Every gradient shader
/// uses it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Rules.</b> A parameter in [0, 1] is returned unchanged in every mode, so t = 1 keeps the colour of the last stop. Outside that range
/// <see cref="ExtendMode.Pad"/> clamps to 0 or 1, <see cref="ExtendMode.Repeat"/> returns <c>t − ⌊t⌋</c> and <see cref="ExtendMode.Reflect"/>
/// folds with period 2: <c>m = t − 2 ⌊t × 0.5⌋</c>, then <c>m</c> when it is at most 1 and <c>2 − m</c> otherwise. These are the rules of
/// the reference evaluator of S03.04 in <see cref="float"/>. The only operations are floors, products with powers of two, differences and
/// comparisons, each correctly rounded by IEEE 754, so the result is the same on every platform; a parameter just below 0 can give
/// exactly 1 under <see cref="ExtendMode.Repeat"/>, the nearest <see cref="float"/> to <c>t + 1</c>. An infinite parameter clamps in every
/// mode, because repeating or reflecting an unbounded value has no meaning.
/// </para>
/// <para>
/// <b>NaN.</b> A parameter that is NaN maps to 0 in every mode, so that the first entry of the table is read. It only arises when the
/// paint-space coordinates of a pixel overflow the range of a <see cref="float"/>; the reference evaluator paints nothing there instead.
/// </para>
/// <para>
/// <b>Vectors.</b> <see cref="Map(Vector128{float}, ExtendMode)"/> performs the same operations on four lanes, with lane selections in
/// place of branches, so a lane gets the bits that <see cref="Map(float, ExtendMode)"/> returns for it.
/// </para>
/// </remarks>
internal static class ExtendMapping
{
    /// <summary>Maps a gradient parameter into [0, 1].</summary>
    /// <param name="t">The unbounded parameter.</param>
    /// <param name="mode">The extend mode of the paint.</param>
    /// <returns>A value in [0, 1]; 0 for NaN.</returns>
    internal static float Map(float t, ExtendMode mode)
    {
        if (t >= 0f && t <= 1f)
        {
            return t;
        }

        // Pad, an infinite parameter and NaN: the nearest end, and 0 for NaN, which compares false.
        if (mode == ExtendMode.Pad || !float.IsFinite(t))
        {
            return t > 0f ? 1f : 0f;
        }

        if (mode == ExtendMode.Repeat)
        {
            return t - MathF.Floor(t);
        }

        float m = t - (2f * MathF.Floor(t * 0.5f));
        return m <= 1f ? m : 2f - m;
    }

    /// <summary>Maps four gradient parameters into [0, 1], each lane as <see cref="Map(float, ExtendMode)"/> maps it.</summary>
    /// <param name="t">The unbounded parameters.</param>
    /// <param name="mode">The extend mode of the paint.</param>
    /// <returns>The values in [0, 1]; 0 in a lane that holds NaN.</returns>
    internal static Vector128<float> Map(Vector128<float> t, ExtendMode mode)
    {
        Vector128<float> zero = Vector128<float>.Zero;
        var one = Vector128.Create(1f);
        Vector128<float> inRange = Vector128.GreaterThanOrEqual(t, zero) & Vector128.LessThanOrEqual(t, one);

        // The nearest end for a lane outside the range: 1 above it, 0 below it and for NaN.
        var clamped = Vector128.ConditionalSelect(Vector128.GreaterThan(t, zero), one, zero);
        if (mode == ExtendMode.Pad)
        {
            return Vector128.ConditionalSelect(inRange, t, clamped);
        }

        Vector128<float> folded;
        if (mode == ExtendMode.Repeat)
        {
            folded = t - Vector128.Floor(t);
        }
        else
        {
            Vector128<float> m = t - (Vector128.Create(2f) * Vector128.Floor(t * Vector128.Create(0.5f)));
            folded = Vector128.ConditionalSelect(Vector128.LessThanOrEqual(m, one), m, Vector128.Create(2f) - m);
        }

        // NaN fails the comparison, so it takes the clamped value like an infinite lane.
        var finite = Vector128.LessThan(Vector128.Abs(t), Vector128.Create(float.PositiveInfinity));
        return Vector128.ConditionalSelect(inRange, t, Vector128.ConditionalSelect(finite, folded, clamped));
    }

    /// <summary>Maps eight gradient parameters into [0, 1], each lane as <see cref="Map(float, ExtendMode)"/> maps it.</summary>
    /// <param name="t">The unbounded parameters.</param>
    /// <param name="mode">The extend mode of the paint.</param>
    /// <returns>The values in [0, 1]; 0 in a lane that holds NaN.</returns>
    internal static Vector256<float> Map(Vector256<float> t, ExtendMode mode)
    {
        Vector256<float> zero = Vector256<float>.Zero;
        var one = Vector256.Create(1f);
        Vector256<float> inRange = Vector256.GreaterThanOrEqual(t, zero) & Vector256.LessThanOrEqual(t, one);

        // The nearest end for a lane outside the range: 1 above it, 0 below it and for NaN.
        var clamped = Vector256.ConditionalSelect(Vector256.GreaterThan(t, zero), one, zero);
        if (mode == ExtendMode.Pad)
        {
            return Vector256.ConditionalSelect(inRange, t, clamped);
        }

        Vector256<float> folded;
        if (mode == ExtendMode.Repeat)
        {
            folded = t - Vector256.Floor(t);
        }
        else
        {
            Vector256<float> m = t - (Vector256.Create(2f) * Vector256.Floor(t * Vector256.Create(0.5f)));
            folded = Vector256.ConditionalSelect(Vector256.LessThanOrEqual(m, one), m, Vector256.Create(2f) - m);
        }

        // NaN fails the comparison, so it takes the clamped value like an infinite lane.
        var finite = Vector256.LessThan(Vector256.Abs(t), Vector256.Create(float.PositiveInfinity));
        return Vector256.ConditionalSelect(inRange, t, Vector256.ConditionalSelect(finite, folded, clamped));
    }
}
