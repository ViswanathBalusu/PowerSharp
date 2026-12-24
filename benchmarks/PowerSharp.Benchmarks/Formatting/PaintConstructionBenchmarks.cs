// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Globalization;
using System.Numerics;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Formatting;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Benchmarks.Formatting;

/// <summary>
/// Times building the paints, strokes and effects of a slide with 1,000 shapes (NFR-FMT-002), counts the distinct paint and stroke resources that the
/// display list keeps for repeated input (NFR-FMT-004), and times dashes and arrowheads of a path with 10,000 segments (NFR-FMT-005; T10.24.02,
/// TR-FMT-017). The scene has no public step for paints alone, so their time is that of the formatted slide less that of the same slide without
/// fills, lines and effects.
/// </summary>
public static class PaintConstructionBenchmarks
{
    /// <summary>The budget of the paints of 1,000 shapes, in milliseconds (NFR-FMT-002).</summary>
    public const double PaintBudgetMilliseconds = 5.0;

    /// <summary>The budget of dashes and arrowheads of 10,000 segments, in milliseconds (NFR-FMT-005).</summary>
    public const double DashBudgetMilliseconds = 5.0;

    /// <summary>The number of different pattern fills of the slide; every other input repeats with them.</summary>
    public const int DistinctPatterns = 4;

    /// <summary>Times building the page of the formatted slide and of the plain slide.</summary>
    /// <param name="shapes">The shapes.</param>
    /// <param name="runs">The measured runs; the fastest of each is used.</param>
    /// <returns>The extra time and bytes, and the resources of the formatted page.</returns>
    public static PaintResult Paints(int shapes = 1000, int runs = 5)
    {
        using Presentation formatted = Deck(shapes, formatted: true);
        using Presentation plain = Deck(shapes, formatted: false);
        (double with, long withBytes) = BudgetResult.Best(runs, () => formatted.Slides[0], static slide => _ = slide.BuildDisplayList(), dispose: false);
        (double without, long withoutBytes) = BudgetResult.Best(runs, () => plain.Slides[0], static slide => _ = slide.BuildDisplayList(), dispose: false);
        DisplayList list = formatted.Slides[0].BuildDisplayList();
        return new PaintResult(
            new BudgetResult(
                string.Create(CultureInfo.InvariantCulture, $"NFR-FMT-002 paints, strokes and effects of {shapes} shapes"),
                Math.Max(0, with - without),
                withBytes - withoutBytes,
                PaintBudgetMilliseconds,
                0),
            list.Resources.PaintCount,
            list.Resources.StrokeCount,
            list.Resources.SubListCount);
    }

    /// <summary>Times dashing a polyline.</summary>
    /// <param name="segments">The segments of the line.</param>
    /// <param name="runs">The measured runs; the fastest is the result.</param>
    /// <returns>The time and the bytes.</returns>
    public static BudgetResult Dashes(int segments = 10_000, int runs = 9)
    {
        PathBuilder builder = new PathBuilder().MoveTo(Vector2.Zero);
        for (int i = 1; i <= segments; i++)
        {
            _ = builder.LineTo(new Vector2(i * 0.5f, (i % 2) * 3f));
        }

        var path = builder.ToPath();
        var style = new StrokeStyle(2, dashArray: [8, 4], capsOnDashes: false);
        var points = new ArrayBufferWriter<Vector2>();
        var dashes = new ArrayBufferWriter<DashRun>();
        (double milliseconds, long bytes) = BudgetResult.Best(
            runs,
            () =>
            {
                points.ResetWrittenCount();
                dashes.ResetWrittenCount();
                return 0;
            },
            unused => Dasher.Dash(path, style, 0.1f, points, dashes));
        return new BudgetResult(string.Create(CultureInfo.InvariantCulture, $"NFR-FMT-005 dashes of {segments} segments ({dashes.WrittenCount} dashes)"), milliseconds, bytes, DashBudgetMilliseconds, 0);
    }

    /// <summary>Times building the page of one shape whose dashed, arrowed outline has many segments.</summary>
    /// <param name="segments">The segments of the outline.</param>
    /// <param name="runs">The measured runs; the fastest is the result.</param>
    /// <returns>The time and the bytes of the whole page, which includes dashes and arrowheads.</returns>
    public static BudgetResult DashedArrowedPage(int segments = 10_000, int runs = 5)
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        slide.Shapes.Shapes.Clear();
        var width = Length.FromPoints(600);
        var height = Length.FromPoints(300);
        CustomGeometryBuilder geometry = CustomGeometry.CreateBuilder().BeginPath(fill: PathFillMode.None).MoveTo(Length.Zero, Length.Zero);
        for (int i = 1; i <= segments; i++)
        {
            _ = geometry.LineTo(new Length(width.Emu * i / segments), new Length((i % 2) * height.Emu));
        }

        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.Zero, Length.Zero, width, height));
        shape.Geometry = geometry.EndPath().Build();
        shape.Format.Line = LineProperties.Solid(ColorSpec.FromScheme(SchemeColor.Accent1), Length.FromPoints(2)) with
        {
            Dash = LineDash.Preset(PresetLineDash.Dash),
            Head = new LineEnd(LineEndType.Triangle),
            Tail = new LineEnd(LineEndType.Arrow),
        };
        (double milliseconds, long bytes) = BudgetResult.Best(runs, () => slide, static page => _ = page.BuildDisplayList(), dispose: false);
        return new BudgetResult(string.Create(CultureInfo.InvariantCulture, $"NFR-FMT-005 page with a dashed and arrowed outline of {segments} segments"), milliseconds, bytes, DashBudgetMilliseconds, 0);
    }

    private static Presentation Deck(int shapes, bool formatted)
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        slide.Shapes.Shapes.Clear();
        for (int i = 0; i < shapes; i++)
        {
            AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.FromPoints(i % 700), Length.FromPoints(i % 400), Length.FromPoints(40), Length.FromPoints(20)));
            if (formatted)
            {
                shape.Format.Fill = Fill.Pattern((PresetPattern)(i % DistinctPatterns), ColorSpec.FromScheme(SchemeColor.Accent1), ColorSpec.FromScheme(SchemeColor.Light1));
                shape.Format.Line = LineProperties.Solid(ColorSpec.FromScheme(SchemeColor.Accent2), Length.FromPoints(2)) with { Dash = LineDash.Preset(PresetLineDash.Dash) };
                shape.Format.Effects = new EffectList(OuterShadow: new OuterShadow(ColorSpec.FromScheme(SchemeColor.Dark1), Length.FromPoints(3), Length.FromPoints(2), Angle.FromDegrees(45), Ratio.One, Ratio.One, default, default, RectAlignment.BottomLeft, true));
            }
            else
            {
                shape.Format.Fill = Fill.None;
                shape.Format.Line = new LineProperties { Fill = Fill.None };
            }
        }

        return presentation;
    }
}

/// <summary>The result of <see cref="PaintConstructionBenchmarks.Paints"/>.</summary>
/// <param name="Time">The extra time and bytes of the formatted slide.</param>
/// <param name="Paints">The paint resources of the page.</param>
/// <param name="Strokes">The stroke resources of the page.</param>
/// <param name="SubLists">The sub-lists of the page, among them the pattern tiles.</param>
public readonly record struct PaintResult(BudgetResult Time, int Paints, int Strokes, int SubLists)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Time}; {Paints} paints, {Strokes} strokes, {SubLists} sub-lists");
    }
}
