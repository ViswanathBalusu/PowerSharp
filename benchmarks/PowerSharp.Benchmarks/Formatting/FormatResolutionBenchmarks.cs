// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Benchmarks.Formatting;

/// <summary>
/// Times the resolution of the effective format of a shape, cached and uncached (NFR-FMT-001), and the memory that identical formatting adds to each
/// shape after a load (NFR-FMT-006; T10.24.01, TR-FMT-017).
/// </summary>
public static class FormatResolutionBenchmarks
{
    /// <summary>The budget of a cached resolution, in microseconds (NFR-FMT-001).</summary>
    public const double CachedBudgetMicroseconds = 2.0;

    /// <summary>The budget of an uncached resolution, in microseconds (NFR-FMT-001).</summary>
    public const double UncachedBudgetMicroseconds = 25.0;

    /// <summary>The budget of the bytes that identical formatting adds to each shape (NFR-FMT-006).</summary>
    public const long ReferenceBudgetBytes = 64;

    /// <summary>Times the resolution. An edit before each run empties the cache of the presentation; the first pass is uncached, the second cached.</summary>
    /// <param name="shapes">The shapes, which are resolved one after the other.</param>
    /// <param name="runs">The measured runs; the fastest of each pass is the result.</param>
    /// <returns>The times of one shape.</returns>
    public static ResolutionResult Resolve(int shapes = 1000, int runs = 9)
    {
        using Presentation presentation = Deck(shapes, formatted: true);
        ShapeCollection collection = presentation.Slides[0].Shapes.Shapes;
        double uncached = double.MaxValue;
        double cached = double.MaxValue;
        for (int run = 0; run <= runs; run++)
        {
            // Any edit gives the presentation a new version, which the cached snapshots do not belong to.
            presentation.Slides[0].Name = run.ToString(CultureInfo.InvariantCulture);
            double first = Pass(collection);
            double second = Pass(collection);
            if (run > 0)
            {
                uncached = Math.Min(uncached, first);
                cached = Math.Min(cached, second);
            }
        }

        return new ResolutionResult(shapes, cached * 1000 / shapes, uncached * 1000 / shapes);
    }

    /// <summary>Measures what a loaded deck with identical formatting on every shape holds beyond the same deck without formatting, per shape.</summary>
    /// <param name="shapes">The shapes.</param>
    /// <returns>The bytes per shape; the requirement counts only references, so the shared records themselves are spread over the shapes.</returns>
    public static BudgetResult SharedReferences(int shapes = 1000)
    {
        long formatted = MedianRetained(Save(shapes, formatted: true));
        long plain = MedianRetained(Save(shapes, formatted: false));
        return new BudgetResult(
            string.Create(CultureInfo.InvariantCulture, $"NFR-FMT-006 bytes per shape that identical formatting adds, {shapes} shapes"),
            0,
            (formatted - plain) / shapes,
            0,
            ReferenceBudgetBytes);
    }

    private static double Pass(ShapeCollection shapes)
    {
        long start = Stopwatch.GetTimestamp();
        foreach (Shape shape in shapes)
        {
            _ = shape.GetEffectiveFormat();
        }

        return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    private static byte[] Save(int shapes, bool formatted)
    {
        using Presentation presentation = Deck(shapes, formatted);
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx);
        return stream.ToArray();
    }

    // What another thread or a first use of a type leaves on the heap during one load is not of the deck: the middle one of five loads is without it.
    private static long MedianRetained(byte[] deck)
    {
        long[] loads = [Retained(deck), Retained(deck), Retained(deck), Retained(deck), Retained(deck)];
        Array.Sort(loads);
        return loads[2];
    }

    private static long Retained(byte[] deck)
    {
        long before = RetainedMemory.Read();
        using var presentation = Presentation.Load(new MemoryStream(deck, writable: false));
        foreach (Shape shape in presentation.Slides[0].Shapes.Shapes)
        {
            _ = shape is AutoShape auto ? auto.Format.Fill : null;
        }

        long held = RetainedMemory.Read() - before;
        GC.KeepAlive(presentation);
        return held;
    }

    private static Presentation Deck(int shapes, bool formatted)
    {
        var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        ShapeCollection target = presentation.Slides[0].Shapes.Shapes;
        for (int i = 0; i < shapes; i++)
        {
            AutoShape shape = target.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.FromPoints(i % 700), Length.FromPoints(i % 400), Length.FromPoints(20), Length.FromPoints(10)));
            if (formatted)
            {
                shape.Format.Fill = Fill.Solid(ColorSpec.FromScheme(SchemeColor.Accent2));
                shape.Format.Line = LineProperties.Solid(ColorSpec.FromScheme(SchemeColor.Accent1), Length.FromPoints(2));
            }
        }

        return presentation;
    }
}

/// <summary>The result of <see cref="FormatResolutionBenchmarks.Resolve"/>.</summary>
/// <param name="Shapes">The shapes.</param>
/// <param name="CachedMicroseconds">The time of one cached resolution.</param>
/// <param name="UncachedMicroseconds">The time of one uncached resolution.</param>
public readonly record struct ResolutionResult(int Shapes, double CachedMicroseconds, double UncachedMicroseconds)
{
    /// <summary>Gets a value indicating whether the budgets of NFR-FMT-001 hold.</summary>
    public bool WithinBudget => CachedMicroseconds <= FormatResolutionBenchmarks.CachedBudgetMicroseconds && UncachedMicroseconds <= FormatResolutionBenchmarks.UncachedBudgetMicroseconds;

    /// <inheritdoc/>
    public override string ToString()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"NFR-FMT-001 over {Shapes} shapes: cached {CachedMicroseconds:0.000} us (budget {FormatResolutionBenchmarks.CachedBudgetMicroseconds}), uncached {UncachedMicroseconds:0.000} us (budget {FormatResolutionBenchmarks.UncachedBudgetMicroseconds})");
    }
}
