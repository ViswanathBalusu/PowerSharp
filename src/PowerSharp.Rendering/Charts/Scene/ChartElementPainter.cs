// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// Draws the shapes of a chart with the fills, lines and effects of the scene (T17.02.02, RR-CHR-004, RR-CHR-012). A gradient, a picture and an effect are
/// relative to the bounds of the shape. A line lies on the edge of the shape, half of it inside: it never changes the shape, so not the value that a bar shows.
/// </summary>
/// <param name="element">The frame of the chart.</param>
internal sealed class ChartElementPainter(ElementContext element)
{
    // Neighboring points mostly share their format, so the last few are kept as what they are drawn with.
    private readonly PlainFormat?[] _plain = new PlainFormat?[4];
    private readonly PageBuildState _page = element.Page;
    private int _next;

    /// <summary>Draws a path.</summary>
    /// <param name="path">The path in the current space.</param>
    /// <param name="style">The formatting.</param>
    /// <param name="toPage">The matrix from the current space to the page; it does not turn or scale.</param>
    /// <param name="fillRule">What is inside of the path.</param>
    internal void Paint(Path path, ChartElementStyle style, Matrix3x2 toPage, FillRule fillRule = FillRule.NonZero)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(style);
        if (path.IsEmpty || !ChartTagging.IsDrawn(style))
        {
            return;
        }

        if (style is { Fill: null or NoFill or SolidFill, Line: null or { Fill: null or NoFill or SolidFill, Head: null, Tail: null }, Effects: null or EffectList { IsEmpty: true }, Overlay: null })
        {
            PaintPlain(path, style, fillRule);
        }
        else
        {
            PaintInBox(path, style, toPage, fillRule);
        }
    }

    // Plain colors need no box, and a chart has many thousand points with them: only the path is new for each.
    private void PaintPlain(Path path, ChartElementStyle style, FillRule fillRule)
    {
        DisplayListBuilder builder = _page.Builder;
        PlainFormat format = GetPlain(style);
        if (format.Fill is { } fill)
        {
            using ColorModeFilter.ColorModeScope role = ColorModeFilter.OpenRole(builder, PaintRole.Fill);
            builder.FillPath(builder.AddPath(path), builder.AddPaint(fill), fillRule);
        }

        if (format is { Stroke: { } stroke, Line: { } line })
        {
            using ColorModeFilter.ColorModeScope role = ColorModeFilter.OpenRole(builder, PaintRole.Line);
            StrokeEmitter.Draw(builder, path, stroke, style.Line!, builder.AddPaint(line), ShapeOutline.FillRule);
        }
    }

    private PlainFormat GetPlain(ChartElementStyle style)
    {
        EffectiveTheme theme = _page.Colors.Theme;
        foreach (PlainFormat? known in _plain)
        {
            if (known is not null && ReferenceEquals(known.Style, style) && ReferenceEquals(known.Theme, theme))
            {
                return known;
            }
        }

        var format = new PlainFormat(
            style,
            theme,
            style.Fill is SolidFill fill ? SolidPaintMapper.Map(fill.Color, theme) : null,
            style.Line?.Fill is SolidFill line ? SolidPaintMapper.Map(line.Color, theme) : null,
            style.Line is { Fill: SolidFill } stroked ? MapStroke(stroked) : null);
        _plain[_next] = format;
        _next = (_next + 1) % _plain.Length;
        return format;
    }

    private static StrokeStyle MapStroke(LineProperties line)
    {
        return StrokeStyleMapper.Map(line.Width is null ? line with { Width = LineDefaults.Width } : line);
    }

    private void PaintInBox(Path path, ChartElementStyle style, Matrix3x2 toPage, FillRule fillRule)
    {
        DisplayListBuilder builder = _page.Builder;
        using var scope = EmissionScope.Open(builder);
        RectangleF bounds = path.Bounds;
        if (bounds.X != 0 || bounds.Y != 0)
        {
            // The box of the shape is the space that everything but plain colors is measured in.
            var corner = Matrix3x2.CreateTranslation(bounds.X, bounds.Y);
            Matrix3x2.Invert(corner, out Matrix3x2 toBox);
            path = PathTransform.Transform(path, toBox);
            builder.PushTransform(corner);
            toPage = corner * toPage;
        }

        var size = new SizeF(bounds.Width, bounds.Height);
        StrokeStyle? stroke = style.Line is { Fill: not (null or NoFill) } line ? MapStroke(line) : null;
        if (style.Effects is { } effects)
        {
            OpenEffects(effects, path, size, toPage, stroke, style.Line);
        }

        if (style.Fill is { } fill and not NoFill)
        {
            using ColorModeFilter.ColorModeScope role = ColorModeFilter.OpenRole(builder, PaintRole.Fill);
            _ = _page.Components.TryFill(_page, new FillArea(fill, path, size, _page.Colors.Theme, element.Ref) { ToPage = toPage, Shape = element.Shape, FillRule = fillRule });
            if (style.Overlay is { } overlay && fill is not PictureFill)
            {
                _ = _page.Components.TryFill(_page, new FillArea(overlay.GetFill(fill, _page.Colors.Resolve), path, size, _page.Colors.Theme, element.Ref) { ToPage = toPage, Shape = element.Shape, FillRule = fillRule });
            }
        }

        if (stroke is not null)
        {
            Path outline = path;
            float half = stroke.Width / 2;
            if (LinePaintMapper.Map(style.Line!, _page, element.Ref, toPage, () => new RectangleF(0, 0, size.Width, size.Height).Inflate(half, half)) is { } paint)
            {
                LineEmitter.Draw(builder, style.Line!, stroke, paint, [outline], !_page.Options.DisableLineEndCropping);
            }
        }
    }

    // The layer of effects is measured on the page.
    private void OpenEffects(EffectProperties effects, Path path, SizeF size, Matrix3x2 toPage, StrokeStyle? stroke, LineProperties? line)
    {
        DisplayListBuilder builder = _page.Builder;
        Matrix3x2.Invert(toPage, out Matrix3x2 fromPage);
        builder.PushTransform(fromPage);
        var scope = new EffectScope(_page, new EffectPlacement(toPage, size, (stroke?.Width ?? 0) / 2), () => path, element.Ref);
        _ = scope.Open(effects, hasBounds: line is not ({ Head: not null } or { Tail: not null }));
        builder.PushTransform(toPage);
    }

    /// <summary>What a format without gradients, pictures, effects and arrowheads is drawn with.</summary>
    private sealed record PlainFormat(ChartElementStyle Style, EffectiveTheme Theme, SolidPaint? Fill, SolidPaint? Line, StrokeStyle? Stroke);
}
