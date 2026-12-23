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

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// Draws the shapes of a chart with the fills, lines and effects of the scene (T17.02.02, RR-CHR-004, RR-CHR-012). A gradient, a picture and an effect are
/// relative to the bounds of the shape. A line lies on the edge of the shape, half of it inside: it never changes the shape, so not the value that a bar shows.
/// </summary>
/// <param name="element">The frame of the chart.</param>
internal sealed class ChartElementPainter(ElementContext element)
{
    private readonly PageBuildState _page = element.Page;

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

        DisplayListBuilder builder = _page.Builder;
        using var scope = EmissionScope.Open(builder);
        RectangleF bounds = path.Bounds;
        bool isPlain = style is { Fill: null or NoFill or SolidFill, Line.Fill: null or NoFill or SolidFill, Effects: null or EffectList { IsEmpty: true } };
        if (!isPlain && (bounds.X != 0 || bounds.Y != 0))
        {
            // The box of the shape is the space that everything but plain colors is measured in.
            var corner = Matrix3x2.CreateTranslation(bounds.X, bounds.Y);
            Matrix3x2.Invert(corner, out Matrix3x2 toBox);
            path = PathTransform.Transform(path, toBox);
            builder.PushTransform(corner);
            toPage = corner * toPage;
        }

        var size = new SizeF(bounds.Width, bounds.Height);
        StrokeStyle? stroke = style.Line is { Fill: not (null or NoFill) } line ? StrokeStyleMapper.Map(line.Width is null ? line with { Width = LineDefaults.Width } : line) : null;
        if (!isPlain && style.Effects is { } effects)
        {
            OpenEffects(effects, path, size, toPage, stroke, style.Line);
        }

        if (style.Fill is { } fill and not NoFill)
        {
            using ColorModeFilter.ColorModeScope role = ColorModeFilter.OpenRole(builder, PaintRole.Fill);
            _ = _page.Components.TryFill(_page, new FillArea(fill, path, size, _page.Colors.Theme, element.Ref) { ToPage = toPage, Shape = element.Shape, FillRule = fillRule });
        }

        if (stroke is not null)
        {
            Path outline = path;
            float half = stroke.Width / 2;
            if (LinePaintMapper.Map(style.Line!, _page, element.Ref, toPage, () => new RectangleF(0, 0, size.Width, size.Height).Inflate(half, half), () => outline) is { } paint)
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
}
