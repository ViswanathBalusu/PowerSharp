// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Rendering.Raster.Effects;

/// <summary>
/// How a Gaussian blur of a given σ is computed on one axis (spec 25 FR-RAS-231, open question 8, T25.14.05): with the exact kernel up to
/// σ = <see cref="LargestSigma"/>, and above it with the exact kernel on samples that are 2^<see cref="Levels"/> pixels apart.
/// </summary>
/// <remarks>
/// <para>
/// <b>Reduction.</b> One level takes every second sample after the filter (1, 4, 6, 4, 1) ÷ 16. The sample i of a level lies on the sample
/// 2i of the level below, and the samples of level 0 are the pixels with their device coordinates, so what a pixel gets does not depend on
/// the rectangles of the source and of the result.
/// </para>
/// <para>
/// <b>Enlargement.</b> One level is undone with the same filter: the sample 2i is (1, 6, 1) ÷ 8 of the samples i − 1, i and i + 1, and the
/// sample 2i + 1 is the mean of the samples i and i + 1. Over the levels both are the cubic B-spline, whose errors at the frequencies that a
/// blur passes are far below a step of 8 bits.
/// </para>
/// <para>
/// <b>Kernel.</b> The variances of the filters add up: a level has the variance 1 in its own samples on the way down and 1 on the way up, so
/// k levels have 2(4^k − 1) ÷ 3 square pixels, and the kernel between them has σ'² = σ² ÷ 4^k − 2(1 − 4^−k) ÷ 3. The number of levels is the
/// lowest with σ ÷ 2^k ≤ 8, so that σ' is between 3.9 and 8.
/// </para>
/// <para>
/// <b>Accuracy.</b> Against the kernel to 3σ in double precision the largest error over edges and bars of any width is 0.53 ÷ 255 on one
/// axis for σ from 8 to 312; the most of it is where the two kernels end.
/// </para>
/// </remarks>
internal readonly struct BlurPlan
{
    /// <summary>The largest σ of a kernel: above it the blur works on reduced samples.</summary>
    internal const double LargestSigma = 8.0;

    private BlurPlan(int levels, int[] kernel)
    {
        Levels = levels;
        Kernel = kernel;
    }

    /// <summary>Gets how many times the samples are halved before the kernel and doubled after it.</summary>
    internal int Levels { get; }

    /// <summary>Gets the weights of the kernel (<see cref="GaussianBlur.Kernel"/>).</summary>
    internal int[] Kernel { get; }

    /// <summary>Gets how many samples the kernel reaches to each side.</summary>
    internal int Reach => Kernel.Length / 2;

    /// <summary>Gets how many pixels away from a pixel the blur still reads.</summary>
    internal int Support => checked((Reach << Levels) + (4 * ((1 << Levels) - 1)));

    /// <summary>Plans the blur of a standard deviation.</summary>
    /// <param name="sigma">The standard deviation in device pixels; 0, less or not a number leaves the pixels as they are.</param>
    /// <returns>The plan.</returns>
    internal static BlurPlan Create(double sigma)
    {
        double reduced = Math.Min(sigma, EffectRadius.MaxDeviceRadius);
        int levels = 0;
        while (reduced > LargestSigma)
        {
            reduced /= 2.0;
            levels++;
        }

        if (levels > 0)
        {
            double share = 1.0 / (1L << (2 * levels));
            reduced = Math.Sqrt((reduced * reduced) - (2.0 * (1.0 - share) / 3.0));
        }

        return new BlurPlan(levels, GaussianBlur.Kernel(reduced));
    }

    /// <summary>Plans a blur with the exact kernel, whatever the standard deviation is.</summary>
    /// <param name="sigma">The standard deviation in device pixels.</param>
    /// <returns>The plan, without levels.</returns>
    internal static BlurPlan Exact(double sigma)
    {
        return new BlurPlan(0, GaussianBlur.Kernel(sigma));
    }
}
