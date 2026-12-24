// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Benchmarks.Shapes;

/// <summary>
/// Times and allocations of preset geometry evaluation against the budgets of NFR-SHP-001 to NFR-SHP-003 (T09.24.01, TR-SHP-016): every preset,
/// a slide with 1,000 auto shapes, and the bytes of one call beyond the segments of its result.
/// </summary>
public static class GeometryEvaluationBenchmarks
{
    /// <summary>The budget of the median time of one evaluation across all presets, in microseconds (NFR-SHP-001).</summary>
    public const double MedianBudgetMicroseconds = 10.0;

    /// <summary>The budget of the 99th percentile of one evaluation across all presets, in microseconds (NFR-SHP-001).</summary>
    public const double P99BudgetMicroseconds = 60.0;

    /// <summary>The budget of a slide with 1,000 auto shapes, in milliseconds (NFR-SHP-002).</summary>
    public const double SlideBudgetMilliseconds = 15.0;

    /// <summary>The budget of the bytes of one call beyond the segment storage of its result (NFR-SHP-003).</summary>
    public const long BytesPerCallBudget = 1024;

    private static readonly Length s_width = Length.FromInches(2);

    private static readonly Length s_height = Length.FromInches(1);

    /// <summary>Times every preset, call by call.</summary>
    /// <param name="samples">The measured calls of each preset.</param>
    /// <param name="warmup">The calls of each preset that are not measured.</param>
    /// <returns>The times of the presets, and the median and the 99th percentile of all calls.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="samples"/> is below 1 or <paramref name="warmup"/> is negative.</exception>
    public static PresetTimings MeasurePresets(int samples = 2000, int warmup = 200)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(samples, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(warmup);
        PresetShape[] presets = Presets();
        double[] all = new double[presets.Length * samples];
        var rows = new PresetTiming[presets.Length];
        double[] own = new double[samples];
        for (int p = 0; p < presets.Length; p++)
        {
            var geometry = PresetGeometry.Create(presets[p]);
            for (int i = 0; i < warmup; i++)
            {
                _ = GeometryEvaluator.Evaluate(geometry, s_width, s_height);
            }

            for (int i = 0; i < samples; i++)
            {
                long start = Stopwatch.GetTimestamp();
                _ = GeometryEvaluator.Evaluate(geometry, s_width, s_height);
                own[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            }

            own.CopyTo(all, p * samples);
            Array.Sort(own);
            rows[p] = new PresetTiming(presets[p], Percentile(own, 0.5), Percentile(own, 0.99), BytesOfOneCall(geometry, out long segments), segments);
        }

        Array.Sort(all);
        return new PresetTimings(rows, Percentile(all, 0.5), Percentile(all, 0.99));
    }

    /// <summary>Times the evaluation of the geometry of every shape of a slide with auto shapes of all presets in turn (NFR-SHP-002).</summary>
    /// <param name="shapes">The shapes of the slide.</param>
    /// <param name="runs">The measured runs; the fastest is the result.</param>
    /// <returns>The time and the bytes of one evaluation of the slide.</returns>
    public static BudgetResult Slide(int shapes = 1000, int runs = 5)
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        PresetShape[] presets = Presets();
        var geometries = new ShapeGeometry[shapes];
        for (int i = 0; i < shapes; i++)
        {
            AutoShape shape = slide.Shapes.Shapes.AddAutoShape(presets[i % presets.Length], new Rect2D(Length.FromPoints(i % 700), Length.FromPoints(i % 400), s_width, s_height));
            geometries[i] = shape.Geometry!;
        }

        (double milliseconds, long bytes) = BudgetResult.Best(
            runs,
            static () => 0,
            unused =>
            {
                foreach (ShapeGeometry geometry in geometries)
                {
                    _ = GeometryEvaluator.Evaluate(geometry, s_width, s_height);
                }
            });
        return new BudgetResult(string.Create(CultureInfo.InvariantCulture, $"NFR-SHP-002 geometry of {shapes} shapes"), milliseconds, bytes, SlideBudgetMilliseconds, 0);
    }

    private static PresetShape[] Presets()
    {
        return [.. Enum.GetValues<PresetShape>().Where(static preset => preset != PresetShape.Unknown)];
    }

    private static double Percentile(double[] sorted, double fraction)
    {
        return sorted[(int)((sorted.Length - 1) * fraction)];
    }

    // The bytes of one call, averaged over a few, and the storage of the segments of the result (the structs and the headers of their arrays).
    private static long BytesOfOneCall(ShapeGeometry geometry, out long segmentBytes)
    {
        const int Calls = 16;
        EvaluatedGeometry result = GeometryEvaluator.Evaluate(geometry, s_width, s_height);
        segmentBytes = result.Paths.Sum(static path => (long)path.Segments.Count * Unsafe.SizeOf<EvaluatedSegment>() + (3 * IntPtr.Size));
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < Calls; i++)
        {
            _ = GeometryEvaluator.Evaluate(geometry, s_width, s_height);
        }

        return (GC.GetAllocatedBytesForCurrentThread() - before) / Calls;
    }
}

/// <summary>The times and bytes of one preset.</summary>
/// <param name="Preset">The preset.</param>
/// <param name="MedianMicroseconds">The median time of one evaluation.</param>
/// <param name="P99Microseconds">The 99th percentile of the time.</param>
/// <param name="Bytes">The bytes of one call.</param>
/// <param name="SegmentBytes">The storage of the segments of the result, which is not counted against the budget.</param>
public readonly record struct PresetTiming(PresetShape Preset, double MedianMicroseconds, double P99Microseconds, long Bytes, long SegmentBytes)
{
    /// <summary>Gets the bytes of one call beyond the segment storage.</summary>
    public long ExtraBytes => Bytes - SegmentBytes;

    /// <inheritdoc/>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Preset}: median {MedianMicroseconds:0.00} us, p99 {P99Microseconds:0.00} us, {Bytes} bytes, {ExtraBytes} beyond segments");
    }
}

/// <summary>The result of <see cref="GeometryEvaluationBenchmarks.MeasurePresets"/>.</summary>
/// <param name="Presets">One row per preset.</param>
/// <param name="MedianMicroseconds">The median time of all calls of all presets.</param>
/// <param name="P99Microseconds">The 99th percentile of all calls of all presets.</param>
public sealed record PresetTimings(IReadOnlyList<PresetTiming> Presets, double MedianMicroseconds, double P99Microseconds)
{
    /// <summary>Gets the largest number of bytes beyond the segment storage of one call.</summary>
    public long MaxExtraBytes => Presets.Max(static preset => preset.ExtraBytes);

    /// <summary>Gets a value indicating whether the budgets of NFR-SHP-001 and NFR-SHP-003 hold.</summary>
    public bool WithinBudget =>
        MedianMicroseconds <= GeometryEvaluationBenchmarks.MedianBudgetMicroseconds
        && P99Microseconds <= GeometryEvaluationBenchmarks.P99BudgetMicroseconds
        && MaxExtraBytes <= GeometryEvaluationBenchmarks.BytesPerCallBudget;

    /// <summary>Gets the summary of all presets.</summary>
    /// <returns>One line.</returns>
    public override string ToString()
    {
        int over = Presets.Count(static preset => preset.ExtraBytes > GeometryEvaluationBenchmarks.BytesPerCallBudget);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"NFR-SHP-001/003 {Presets.Count} presets: median {MedianMicroseconds:0.00} us (budget {GeometryEvaluationBenchmarks.MedianBudgetMicroseconds}), p99 {P99Microseconds:0.00} us (budget {GeometryEvaluationBenchmarks.P99BudgetMicroseconds}), at most {MaxExtraBytes} bytes beyond segments (budget {GeometryEvaluationBenchmarks.BytesPerCallBudget}, {over} presets over)");
    }
}
