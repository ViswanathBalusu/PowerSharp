// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Strokes;
using PowerSharp.Rendering.Raster.Surfaces;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Strokes;

/// <summary>
/// The per-page stroke outline cache (T25.02.05, FR-RAS-115): a hit for a translated repeat, a miss for another 2 × 2 part, style or path,
/// least-recently-used eviction under a small capacity, the bypass of hairlines and thin strokes, the end of the cache with the page, and
/// surfaces that are byte-identical with the cache on and off.
/// </summary>
[TestClass]
public sealed class StrokeOutlineCacheTests
{
    private const int Size = 100;

    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);

    // One stroke command of a page: the path and style (by index in the lists of the scene) under a transform.
    private readonly record struct Item(int Path, int Style, Matrix3x2 Transform);

    [TestMethod]
    public void A_translated_repeat_hits_the_cache()
    {
        Path line = Line(new Vector2(10f, 20f), new Vector2(60f, 25f));
        var style = new StrokeStyle(3f, StrokeCap.Round);
        var items = new List<Item>
        {
            new(0, 0, Matrix3x2.Identity),
            new(0, 0, Matrix3x2.CreateTranslation(7.25f, 30f)),
            new(0, 0, Matrix3x2.CreateTranslation(-3f, 11.5f)),
        };

        using var scene = new Scene(StrokeOutlineCache.DefaultCapacityBytes);
        List<Probe> probes = scene.Render([line], [style], items);

        Assert.AreEqual(1L, probes[0].Misses);
        Assert.AreEqual(0L, probes[0].Hits);
        Assert.AreEqual(1L, probes[1].Hits, "The second stroke only moved.");
        Assert.AreEqual(2L, probes[2].Hits, "The third stroke only moved.");
        Assert.AreEqual(1, probes[2].Count, "One outline serves all three.");
    }

    [TestMethod]
    public void A_different_2x2_part_style_or_path_misses()
    {
        Path line = Line(new Vector2(10f, 20f), new Vector2(60f, 25f));
        Path other = Line(new Vector2(10f, 40f), new Vector2(60f, 45f));
        StrokeStyle style = new(3f, StrokeCap.Round);
        StrokeStyle wider = new(4f, StrokeCap.Round);
        var items = new List<Item>
        {
            new(0, 0, Matrix3x2.Identity),
            new(0, 0, Matrix3x2.CreateRotation(0.1f)),
            new(0, 0, Matrix3x2.CreateScale(1.5f)),
            new(0, 0, Matrix3x2.CreateScale(1f, 1.0000001f)),
            new(0, 1, Matrix3x2.Identity),
            new(1, 0, Matrix3x2.Identity),
            new(0, 0, Matrix3x2.CreateTranslation(5f, 5f)),
        };

        using var scene = new Scene(StrokeOutlineCache.DefaultCapacityBytes);
        List<Probe> probes = scene.Render([line, other], [style, wider], items);

        long[] expectedHits = [0, 0, 0, 0, 0, 0, 1];
        for (int i = 0; i < items.Count; i++)
        {
            Assert.AreEqual(expectedHits[i], probes[i].Hits, $"hits after stroke {i}");
        }

        Assert.AreEqual(6, probes[^1].Count);
    }

    [TestMethod]
    public void The_key_has_the_exact_2x2_part_and_no_translation()
    {
        var path = new PathId(3);
        var stroke = new StrokeId(4);
        var matrix = new Matrix3x2(1.5f, 0.25f, -0.5f, 2f, 10f, 20f);
        var key = StrokeOutlineCache.Key.For(path, stroke, in matrix);

        Assert.AreEqual(key, StrokeOutlineCache.Key.For(path, stroke, new Matrix3x2(1.5f, 0.25f, -0.5f, 2f, -99f, 0.125f)));
        Assert.AreNotEqual(key, StrokeOutlineCache.Key.For(path, stroke, new Matrix3x2(1.5f, 0.25f, -0.5f, MathF.BitIncrement(2f), 10f, 20f)));
        Assert.AreNotEqual(key, StrokeOutlineCache.Key.For(new PathId(4), stroke, in matrix));
        Assert.AreNotEqual(key, StrokeOutlineCache.Key.For(path, new StrokeId(3), in matrix));
    }

    [TestMethod]
    public void Hairlines_and_thin_strokes_bypass_the_cache()
    {
        Path line = Line(new Vector2(10f, 20f), new Vector2(60f, 25f));
        StrokeStyle hairline = new(0f);
        StrokeStyle thin = new(0.5f);
        var items = new List<Item>
        {
            new(0, 0, Matrix3x2.Identity),
            new(0, 0, Matrix3x2.CreateTranslation(0f, 10f)),
            new(0, 1, Matrix3x2.Identity),
            new(0, 1, Matrix3x2.CreateTranslation(0f, 10f)),

            // A wide style under a scale that makes it thin is thin as well.
            new(0, 2, Matrix3x2.CreateScale(0.1f)),
            new(0, 2, Matrix3x2.CreateScale(0.1f) * Matrix3x2.CreateTranslation(3f, 3f)),
        };

        using var scene = new Scene(StrokeOutlineCache.DefaultCapacityBytes);
        List<Probe> probes = scene.Render([line], [hairline, thin, new StrokeStyle(4f)], items);

        Assert.AreEqual(0L, probes[^1].Hits);
        Assert.AreEqual(0L, probes[^1].Misses);
        Assert.AreEqual(0, probes[^1].Count);
    }

    [TestMethod]
    public void The_cache_evicts_the_least_recently_used_outline_under_a_small_capacity()
    {
        const long Capacity = 1024;
        StrokeStyle style = new(2f);

        // The size of one outline, computed from the stroker directly: 8 bytes a point and 12 bytes a contour record.
        var points = new ArrayBufferWriter<Vector2>();
        var contours = new ArrayBufferWriter<FlatSubpath>();
        Stroker.Stroke(HorizontalLine(0), style, Matrix3x2.Identity, 0.1f, points, contours);
        long cost = (points.WrittenCount * 8L) + (contours.WrittenCount * 12L);
        int fit = (int)(Capacity / cost);
        Assert.IsTrue(fit is >= 4 and < 40, $"the fixture must hold a handful of outlines, but {fit} fit");

        // Fill the cache, use the first outline again, add one more: the second outline goes, the first stays.
        var paths = new List<Path>();
        for (int i = 0; i < fit + 2; i++)
        {
            paths.Add(HorizontalLine(i));
        }

        var items = new List<Item>();
        for (int i = 0; i < fit; i++)
        {
            items.Add(new Item(i, 0, Matrix3x2.Identity));
        }

        items.Add(new Item(0, 0, Matrix3x2.Identity));
        items.Add(new Item(fit, 0, Matrix3x2.Identity));
        items.Add(new Item(0, 0, Matrix3x2.Identity));
        items.Add(new Item(1, 0, Matrix3x2.Identity));

        using var scene = new Scene(Capacity);
        List<Probe> probes = scene.Render(paths, [style], items);

        bool[] expectedHit = new bool[items.Count];
        expectedHit[fit] = true;
        expectedHit[fit + 2] = true;
        long hits = 0;
        for (int i = 0; i < items.Count; i++)
        {
            bool hit = probes[i].Hits > hits;
            hits = probes[i].Hits;
            Assert.AreEqual(expectedHit[i], hit, $"stroke {i}");
        }

        Probe last = probes[^1];
        Assert.AreEqual(fit, last.Count);
        Assert.AreEqual(cost * fit, last.Bytes);
        Assert.IsTrue(last.Bytes <= Capacity);
        Assert.AreEqual(2L, last.Evictions, "path 1 went when path fit came, and path 2 went when path 1 came back");
    }

    [TestMethod]
    public void An_outline_larger_than_the_capacity_is_not_kept()
    {
        Path line = Line(new Vector2(10f, 20f), new Vector2(60f, 25f));
        var items = new List<Item> { new(0, 0, Matrix3x2.Identity), new(0, 0, Matrix3x2.Identity) };

        using var scene = new Scene(16);
        List<Probe> probes = scene.Render([line], [new StrokeStyle(3f, StrokeCap.Round)], items);

        Assert.AreEqual(0L, probes[^1].Hits);
        Assert.AreEqual(0, probes[^1].Count);
        Assert.AreEqual(0L, probes[^1].Bytes);
    }

    [TestMethod]
    public void A_capacity_of_zero_disables_the_cache()
    {
        Path line = Line(new Vector2(10f, 20f), new Vector2(60f, 25f));
        var items = new List<Item> { new(0, 0, Matrix3x2.Identity), new(0, 0, Matrix3x2.Identity) };

        using var scene = new Scene(0);
        List<Probe> probes = scene.Render([line], [new StrokeStyle(3f)], items);

        Assert.AreEqual(0L, probes[^1].Hits);
        Assert.AreEqual(0L, probes[^1].Misses);
        Assert.AreEqual(0, probes[^1].Count);
    }

    [TestMethod]
    public void The_cache_ends_with_the_page_and_returns_its_memory()
    {
        // The first page strokes path 0 as a horizontal line; the second page reuses the IDs for a vertical one, so a cache that
        // survived the first page would draw the horizontal line again.
        Path horizontal = Line(new Vector2(10f, 50f), new Vector2(90f, 50f));
        Path vertical = Line(new Vector2(50f, 10f), new Vector2(50f, 90f));
        var items = new List<Item> { new(0, 0, Matrix3x2.Identity), new(0, 0, Matrix3x2.CreateTranslation(0f, 5f)) };
        StrokeStyle[] styles = [new StrokeStyle(4f)];

        using var scene = new Scene(StrokeOutlineCache.DefaultCapacityBytes);
        int outstanding = scene.Budget.Buffers.OutstandingCount;
        _ = scene.Render([horizontal], styles, items);
        Assert.AreEqual(outstanding, scene.Budget.Buffers.OutstandingCount, "the cache returned its arrays at the end of the page");
        scene.Clear();
        List<Probe> probes = scene.Render([vertical], styles, items);
        byte[] second = scene.Alpha();

        Assert.AreEqual(1L, probes[0].Misses, "the second page starts without the outlines of the first");
        Assert.AreEqual(0L, probes[0].Hits);

        using var fresh = new Scene(StrokeOutlineCache.DefaultCapacityBytes);
        _ = fresh.Render([vertical], styles, items);
        CollectionAssert.AreEqual(fresh.Alpha(), second);
    }

    [TestMethod]
    public void Cached_and_uncached_renders_are_byte_identical()
    {
        var paths = new List<Path>
        {
            Line(new Vector2(6f, 8f), new Vector2(40f, 12f)),
            new PathBuilder().MoveTo(new Vector2(8f, 40f)).CubicTo(new Vector2(20f, 20f), new Vector2(40f, 60f), new Vector2(60f, 40f)).LineTo(new Vector2(70f, 55f)).Close().ToPath(),
            Line(new Vector2(5f, 30f), new Vector2(30f, 30f), new Vector2(30f, 45f), new Vector2(12f, 45f)),
        };
        StrokeStyle[] styles =
        [
            new StrokeStyle(3f, StrokeCap.Round, StrokeJoin.Round),
            new StrokeStyle(2.5f, StrokeCap.Square, StrokeJoin.Miter, 4f, [5f, 3f], 1.5f, capsOnDashes: true),
            new StrokeStyle(0f),
            new StrokeStyle(0.4f),
            new StrokeStyle(6f, StrokeCap.Flat, StrokeJoin.Bevel),
        ];

        var items = new List<Item>();
        for (int i = 0; i < 60; i++)
        {
            // The combinations of path, style and 2 x 2 part repeat every 15 strokes, each time at another place, so that hits and misses
            // both happen, with hairlines and thin strokes among them.
            Matrix3x2 linear = ((i % 15) / 5) switch
            {
                0 => Matrix3x2.Identity,
                1 => Matrix3x2.CreateRotation(0.3f),
                _ => Matrix3x2.CreateScale(0.8f, 1.2f),
            };
            Matrix3x2 transform = linear * Matrix3x2.CreateTranslation((i * 1.37f) % 25f, (i * 2.11f) % 31f);
            items.Add(new Item(i % paths.Count, i % styles.Length, transform));
        }
        using var cached = new Scene(StrokeOutlineCache.DefaultCapacityBytes);
        using var uncached = new Scene(0);
        using var tiny = new Scene(512);
        List<Probe> probes = cached.Render(paths, styles, items);
        _ = uncached.Render(paths, styles, items);
        _ = tiny.Render(paths, styles, items);

        Assert.IsTrue(probes[^1].Hits > 5, $"the fixture must use the cache, but it hit {probes[^1].Hits} times");
        CollectionAssert.AreEqual(uncached.Bytes(), cached.Bytes());
        CollectionAssert.AreEqual(uncached.Bytes(), tiny.Bytes(), "eviction does not change the pixels either");
    }

    [TestMethod]
    public void Two_hundred_identical_connectors_are_byte_identical_with_and_without_the_cache()
    {
        // The slide of the benchmark: one connector path with one style, placed 200 times.
        var connector = new PathBuilder()
            .MoveTo(new Vector2(0f, 0f))
            .CubicTo(new Vector2(10f, 0f), new Vector2(10f, 6f), new Vector2(20f, 6f))
            .ToPath();
        StrokeStyle style = new(1.5f, StrokeCap.Round, StrokeJoin.Round);
        var items = new List<Item>();
        for (int i = 0; i < 200; i++)
        {
            items.Add(new Item(0, 0, Matrix3x2.CreateTranslation(3f + ((i % 10) * 8f), 4f + ((i / 10) * 4.5f))));
        }

        using var cached = new Scene(StrokeOutlineCache.DefaultCapacityBytes);
        using var uncached = new Scene(0);
        List<Probe> probes = cached.Render([connector], [style], items);
        _ = uncached.Render([connector], [style], items);

        Assert.AreEqual(199L, probes[^1].Hits);
        Assert.AreEqual(1L, probes[^1].Misses);
        CollectionAssert.AreEqual(uncached.Bytes(), cached.Bytes());
    }

    [TestMethod]
    public void The_cache_stores_a_copy_and_serves_the_same_points_every_time()
    {
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        using var cache = new StrokeOutlineCache(budget, 1024);
        var key = new StrokeOutlineCache.Key(1, 2, 3, 4, 5, 6);
        Vector2[] points = [new(1f, 2f), new(3f, 4f), new(5f, 6f)];
        FlatSubpath[] contours = [new(0, 3, true)];

        cache.Add(key, points, contours);
        points[0] = new Vector2(99f, 99f);

        Assert.IsTrue(cache.TryGet(key, out ReadOnlySpan<Vector2> storedPoints, out ReadOnlySpan<FlatSubpath> storedContours));
        Assert.AreEqual(new Vector2(1f, 2f), storedPoints[0]);
        Assert.AreEqual(3, storedPoints.Length);
        Assert.AreEqual(new FlatSubpath(0, 3, true), storedContours[0]);
        Assert.AreEqual((3 * 8L) + 12L, cache.Bytes);

        cache.Clear();
        Assert.AreEqual(0, cache.Count);
        Assert.AreEqual(0L, cache.Bytes);
        Assert.AreEqual(0, budget.Buffers.OutstandingCount, "Clear returns the arrays");
        Assert.IsFalse(cache.TryGet(key, out _, out _));
    }

    [TestMethod]
    public void The_cache_takes_nothing_the_memory_budget_cannot_hold_twice()
    {
        var limits = new ResourceLimits { MemoryBudgetBytes = 8192 };
        using var budget = new ResourceBudget(limits, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        using var cache = new StrokeOutlineCache(budget, StrokeOutlineCache.DefaultCapacityBytes);
        var key = new StrokeOutlineCache.Key(1, 1, 0, 0, 0, 0);
        var points = new Vector2[400];
        FlatSubpath[] contours = [new(0, 400, true)];

        // 3,212 bytes of outline need 2 x 3,212 + 1,024 of room, and 4,096 of the 8,192 bytes of the budget are taken.
        using RentedBuffer<byte> held = budget.Buffers.Rent<byte>(4000);
        cache.Add(key, points, contours);

        Assert.AreEqual(0, cache.Count, "no room: the outline is not cached and nothing throws");
        Assert.IsFalse(cache.TryGet(key, out _, out _));
    }

    [TestMethod]
    public void The_options_validate_the_capacity()
    {
        Assert.AreEqual(4L << 20, RasterBackendOptions.Default.StrokeOutlineCacheBytes);
        Assert.AreEqual(StrokeOutlineCache.DefaultCapacityBytes, RasterBackendOptions.Default.StrokeOutlineCacheBytes);
        new RasterBackendOptions { StrokeOutlineCacheBytes = 0 }.Validate();

        ArgumentException negative = Assert.ThrowsExactly<ArgumentException>(() => new RasterBackendOptions { StrokeOutlineCacheBytes = -1 }.Validate());
        Assert.AreEqual(nameof(RasterBackendOptions.StrokeOutlineCacheBytes), negative.ParamName);
    }

    private static Path Line(params Vector2[] points)
    {
        return StrokeSurface.Line(points);
    }

    // A horizontal line whose row is chosen by the index, so that the paths differ.
    private static Path HorizontalLine(int index)
    {
        float y = 2f + (index * 2.5f);
        return Line(new Vector2(10f, y), new Vector2(70f, y));
    }

    // The cache statistics after one stroke.
    private readonly record struct Probe(long Hits, long Misses, long Evictions, int Count, long Bytes);

    // Draws the strokes of a page one by one and records the statistics of the outline cache after each.
    private sealed class ProbeExecutor(List<Probe> probes) : CommandExecutor
    {
        internal override void StrokePath(RenderContext context, StrokePathView command)
        {
            base.StrokePath(context, command);
            StrokeOutlineCache cache = context.Strokes.OutlineCache;
            probes.Add(new Probe(cache.Hits, cache.Misses, cache.Evictions, cache.Count, cache.Bytes));
        }
    }

    // A 100 x 100 surface with a render context whose stroke outline cache has the given capacity.
    private sealed class Scene : IDisposable
    {
        private readonly RenderContext _context;
        private readonly Surface _target;

        internal Scene(long cacheBytes)
        {
            Budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
            Pool = new SurfacePool(Budget);
            _target = Pool.Rent(Size, Size);
            _context = new RenderContext(Pool, _target, Budget, RasterLimits.Default, simd: RasterSimd.Select(0))
            {
                StrokeOutlineCacheBytes = cacheBytes,
            };
        }

        internal ResourceBudget Budget { get; }

        internal SurfacePool Pool { get; }

        // Renders a page of strokes with solid red and returns the statistics after each stroke.
        internal List<Probe> Render(List<Path> paths, StrokeStyle[] styles, List<Item> items)
        {
            var builder = new DisplayListBuilder(new SizeF(Size, Size));
            var pathIds = new PathId[paths.Count];
            for (int i = 0; i < pathIds.Length; i++)
            {
                pathIds[i] = builder.AddPath(paths[i]);
            }

            var strokeIds = new StrokeId[styles.Length];
            for (int i = 0; i < strokeIds.Length; i++)
            {
                strokeIds[i] = builder.AddStroke(styles[i]);
            }

            PaintId paint = builder.AddPaint(new SolidPaint(s_red));
            foreach (Item item in items)
            {
                builder.PushTransform(item.Transform);
                builder.StrokePath(pathIds[item.Path], strokeIds[item.Style], paint);
                builder.PopTransform();
            }

            var probes = new List<Probe>();
            new ProbeExecutor(probes).RenderToSurface(builder.Build(), _context);
            return probes;
        }

        // Erases the surface.
        internal void Clear()
        {
            _target.Bytes.Clear();
        }

        // All bytes of the surface, row by row.
        internal byte[] Bytes()
        {
            byte[] bytes = new byte[Size * Size * 4];
            for (int y = 0; y < Size; y++)
            {
                _target.GetRow(y)[..(Size * 4)].CopyTo(bytes.AsSpan(y * Size * 4));
            }

            return bytes;
        }

        internal byte[] Alpha()
        {
            byte[] bytes = Bytes();
            byte[] alpha = new byte[Size * Size];
            for (int i = 0; i < alpha.Length; i++)
            {
                alpha[i] = bytes[(4 * i) + 3];
            }

            return alpha;
        }

        public void Dispose()
        {
            Pool.Dispose();
            Budget.Dispose();
        }
    }
}
