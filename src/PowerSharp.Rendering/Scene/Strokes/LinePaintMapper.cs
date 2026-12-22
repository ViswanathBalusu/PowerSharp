// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Diagnostics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Scene;

/// <summary>Makes the paint of a line (FR-SCN-105).</summary>
internal static class LinePaintMapper
{
    /// <summary>Adds the paint, or returns <see langword="null"/> when the line draws nothing.</summary>
    internal static PaintId? Add(LineProperties line, StrokeStyle style, ElementContext element)
    {
        EffectiveTheme colors = element.Page.Colors.Theme;
        Paint? paint = line.Fill switch
        {
            SolidFill solid => SolidPaintMapper.Map(solid.Color, colors),
            GradientFill gradient => MapGradient(gradient, colors, style, element),
            PatternFill pattern => PatternPaintMapper.Map(pattern, element.Page, colors, element.Transform),
            _ => null,
        };
        return paint is null ? null : element.Builder.AddPaint(paint);
    }

    /// <summary>The gradient of a line spans the outside of the line, not the box of the shape, as measured in PowerPoint.</summary>
    private static Paint? MapGradient(GradientFill gradient, EffectiveTheme colors, StrokeStyle style, ElementContext element)
    {
        if (GradientStopMapper.Map(gradient, colors) is not { } stops)
        {
            element.Page.ReportOnce(DiagnosticDescriptors.GradientWithNoStops, element.Ref, element.Ref);
            return null;
        }

        if (stops.IsSolid)
        {
            return new SolidPaint(stops[0].Color);
        }

        RectangleF bounds = GetBounds(element.Outline, style);
        Matrix3x2 boxToPage = Matrix3x2.CreateTranslation(bounds.X, bounds.Y) * element.Transform;
        var rotation = new FillRotation(new SizeF(bounds.Width, bounds.Height), boxToPage, element.Transform);
        DisplayListBuilder builder = element.Builder;
        return gradient.Shading is PathShading shading
            ? PathGradientMapper.Map(gradient, shading, stops, rotation, () => builder.AddPath(element.Outline.Boundary))
            : LinearGradientMapper.Map(gradient, stops, rotation);
    }

    private static RectangleF GetBounds(ShapeOutline outline, StrokeStyle style)
    {
        const float Tolerance = 0.1f;
        StrokeStyle? solid = style.IsHairline ? null : new StrokeStyle(style.Width, style.Cap, style.Join, style.MiterLimit);
        float left = float.PositiveInfinity;
        float top = float.PositiveInfinity;
        float right = float.NegativeInfinity;
        float bottom = float.NegativeInfinity;
        foreach (ShapePath path in outline.Paths)
        {
            Path stroke = solid is null || !path.IsStroked ? path.Path : Stroker.Stroke(path.Path, solid, Tolerance);
            if (!path.IsStroked || stroke.IsEmpty)
            {
                continue;
            }

            RectangleF bounds = stroke.Bounds;
            left = Math.Min(left, bounds.X);
            top = Math.Min(top, bounds.Y);
            right = Math.Max(right, bounds.X + bounds.Width);
            bottom = Math.Max(bottom, bounds.Y + bounds.Height);
        }

        return left <= right ? new RectangleF(left, top, right - left, bottom - top) : new RectangleF(0, 0, outline.Size.Width, outline.Size.Height);
    }
}
