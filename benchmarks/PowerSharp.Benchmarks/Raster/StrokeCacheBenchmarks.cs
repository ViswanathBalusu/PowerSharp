// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Benchmarks.Raster;

/// <summary>
/// Compares the managed rasterizer on a slide of 200 identical connectors with and without the per-page stroke outline cache (T25.02.05,
/// FR-RAS-115): one cubic connector path with one round-capped style, placed at 200 positions, which is a diagram whose connectors are copies
/// of each other. With the cache the stroker runs once and the other 199 strokes only map and fill the cached outline.
/// </summary>
/// <remarks>
/// The benchmark uses the public API only. <see cref="ManagedRasterBackend.RenderPage"/> draws pages once the page pipeline of T25.09.08
/// lands; until then it throws <see cref="NotSupportedException"/> and so does <see cref="Measure"/>. The cache never changes the pixels
/// (the tests of T25.02.05 compare the surfaces byte for byte), so only the time is compared here.
/// </remarks>
public static class StrokeCacheBenchmarks
{
    /// <summary>The number of connectors of the slide.</summary>
    public const int ConnectorCount = 200;

    private const float SlideWidth = 960f;
    private const float SlideHeight = 540f;

    /// <summary>Builds the slide: <see cref="ConnectorCount"/> strokes of one path and one style under translations.</summary>
    /// <returns>The display list of the page.</returns>
    public static DisplayList CreateSlide()
    {
        var builder = new DisplayListBuilder(new SizeF(SlideWidth, SlideHeight));
        PathId connector = builder.AddPath(
            new PathBuilder()
                .MoveTo(new Vector2(0f, 0f))
                .CubicTo(new Vector2(40f, 0f), new Vector2(40f, 24f), new Vector2(80f, 24f))
                .ToPath());
        StrokeId style = builder.AddStroke(new StrokeStyle(1.5f, StrokeCap.Round, StrokeJoin.Round));
        PaintId paint = builder.AddPaint(new SolidPaint(new ColorF(0.2f, 0.2f, 0.2f, 1f)));
        for (int i = 0; i < ConnectorCount; i++)
        {
            builder.PushTransform(Matrix3x2.CreateTranslation(10f + ((i % 10) * 90f), 10f + ((i / 10) * 25f)));
            builder.StrokePath(connector, style, paint);
            builder.PopTransform();
        }

        return builder.Build();
    }

    /// <summary>Renders the slide once with the cache of the default size.</summary>
    /// <param name="slide">The slide of <see cref="CreateSlide"/>.</param>
    public static void RenderCached(DisplayList slide)
    {
        Render(slide, RasterBackendOptions.DefaultStrokeOutlineCacheBytes);
    }

    /// <summary>Renders the slide once with the cache switched off.</summary>
    /// <param name="slide">The slide of <see cref="CreateSlide"/>.</param>
    public static void RenderUncached(DisplayList slide)
    {
        Render(slide, 0);
    }

    /// <summary>Times the slide with and without the cache.</summary>
    /// <param name="warmup">The renders of each kind that are not timed.</param>
    /// <param name="iterations">The timed renders of each kind; the median of them is the result.</param>
    /// <returns>The median time of a render with and without the cache, and the ratio between them.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="warmup"/> is negative or <paramref name="iterations"/> is below 1.</exception>
    /// <exception cref="NotSupportedException">The managed rasterizer cannot draw pages yet (T25.09.08).</exception>
    public static StrokeCacheResult Measure(int warmup = 3, int iterations = 15)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(warmup);
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 1);
        DisplayList slide = CreateSlide();
        double cached = MedianMilliseconds(slide, RasterBackendOptions.DefaultStrokeOutlineCacheBytes, warmup, iterations);
        double uncached = MedianMilliseconds(slide, 0, warmup, iterations);
        return new StrokeCacheResult(cached, uncached);
    }

    private static double MedianMilliseconds(DisplayList slide, long cacheBytes, int warmup, int iterations)
    {
        for (int i = 0; i < warmup; i++)
        {
            Render(slide, cacheBytes);
        }

        double[] times = new double[iterations];
        for (int i = 0; i < iterations; i++)
        {
            long start = Stopwatch.GetTimestamp();
            Render(slide, cacheBytes);
            times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }

        Array.Sort(times);
        int middle = iterations / 2;
        return (iterations % 2 == 1) ? times[middle] : (times[middle - 1] + times[middle]) / 2.0;
    }

    private static void Render(DisplayList slide, long cacheBytes)
    {
        var backend = new ManagedRasterBackend(new RasterBackendOptions { StrokeOutlineCacheBytes = cacheBytes });
        backend.BeginDocument(DocumentInfo.Default);
        backend.RenderPage(slide, CancellationToken.None);
        backend.EndDocument();
    }
}

/// <summary>The result of <see cref="StrokeCacheBenchmarks.Measure"/>.</summary>
/// <param name="CachedMilliseconds">The median time of one render of the slide with the stroke outline cache.</param>
/// <param name="UncachedMilliseconds">The median time of one render of the slide without it.</param>
public readonly record struct StrokeCacheResult(double CachedMilliseconds, double UncachedMilliseconds)
{
    /// <summary>Gets the time without the cache divided by the time with it; above 1 when the cache helps.</summary>
    public double Speedup => CachedMilliseconds > 0.0 ? UncachedMilliseconds / CachedMilliseconds : 0.0;
}
