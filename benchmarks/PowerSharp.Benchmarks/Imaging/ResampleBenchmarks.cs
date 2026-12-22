// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;

namespace PowerSharp.Benchmarks.Imaging;

/// <summary>Times the resize of a 3840 × 2160 picture to 1920 × 1080 with the Lanczos-3 filter (T14.12.04, NFR-IMG-005: under 25 ms with 256-bit vectors).</summary>
/// <remarks>The benchmark uses the public API only, which picks the vector width of the machine; the result does not depend on the width.</remarks>
public static class ResampleBenchmarks
{
    /// <summary>The time that NFR-IMG-005 allows, in milliseconds.</summary>
    public const double TargetMilliseconds = 25.0;

    /// <summary>Makes the picture: two gradients, a pattern and a varying alpha, so that no channel is constant.</summary>
    /// <returns>The picture, <see cref="PixelFormat.Rgba32"/>; the caller disposes it.</returns>
    public static RasterImage CreateSource()
    {
        var image = RasterImage.Create(3840, 2160, PixelFormat.Rgba32);
        for (int y = 0; y < image.Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < image.Width; x++)
            {
                row[x * 4] = (byte)(x >> 4);
                row[(x * 4) + 1] = (byte)(y >> 4);
                row[(x * 4) + 2] = (byte)(x ^ y);
                row[(x * 4) + 3] = (byte)(255 - ((x + y) & 63));
            }
        }

        return image;
    }

    /// <summary>Times the resize.</summary>
    /// <param name="warmup">The runs that are not timed.</param>
    /// <param name="iterations">The timed runs; the median of them is the result.</param>
    /// <returns>The median time.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="warmup"/> is negative or <paramref name="iterations"/> is below 1.</exception>
    public static ResampleResult Measure(int warmup = 5, int iterations = 15)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(warmup);
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 1);
        using RasterImage source = CreateSource();
        for (int i = 0; i < warmup; i++)
        {
            Run(source);
        }

        double[] times = new double[iterations];
        for (int i = 0; i < iterations; i++)
        {
            long start = Stopwatch.GetTimestamp();
            Run(source);
            times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }

        Array.Sort(times);
        return new ResampleResult(times[iterations / 2]);
    }

    private static void Run(RasterImage source)
    {
        Resampler.Resample(source, 1920, 1080, ResampleFilter.Lanczos3).Dispose();
    }
}

/// <summary>The result of <see cref="ResampleBenchmarks.Measure"/>.</summary>
/// <param name="Milliseconds">The median time of one resize.</param>
public readonly record struct ResampleResult(double Milliseconds)
{
    /// <summary>Gets a value that tells whether the time is within <see cref="ResampleBenchmarks.TargetMilliseconds"/>.</summary>
    public bool MeetsTarget => Milliseconds < ResampleBenchmarks.TargetMilliseconds;
}
