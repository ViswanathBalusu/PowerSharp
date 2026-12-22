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
    /// <summary>Gets the paint, or <see langword="null"/> when the line draws nothing.</summary>
    internal static Paint? Map(LineProperties line, StrokeStyle style, ElementContext element)
    {
        return Map(line, element.Page, element.Ref, element.Transform, () => GetBounds(element, style), () => element.Outline.Boundary);
    }

    /// <summary>Gets the paint of a line that is not the outline of a shape, or <see langword="null"/> when the line draws nothing.</summary>
    /// <param name="line">The line.</param>
    /// <param name="page">The page.</param>
    /// <param name="elementRef">The ref for diagnostics.</param>
    /// <param name="toPage">The matrix from the current space to the page.</param>
    /// <param name="getBounds">Gets the box around the stroke in the current space.</param>
    /// <param name="getBoundary">Gets the outline that a gradient of the kind "shape" follows.</param>
    internal static Paint? Map(LineProperties line, PageBuildState page, string elementRef, Matrix3x2 toPage, Func<RectangleF> getBounds, Func<Path> getBoundary)
    {
        EffectiveTheme colors = page.Colors.Theme;
        return line.Fill switch
        {
            SolidFill solid => SolidPaintMapper.Map(solid.Color, colors),
            GradientFill gradient => MapGradient(gradient, colors, page, elementRef, toPage, getBounds, getBoundary),
            PatternFill pattern => PatternPaintMapper.Map(pattern, page, colors, toPage, role: PaintRole.Line),
            _ => null,
        };
    }

    /// <summary>The gradient of a line spans the outside of the line, not the box of the shape, as measured in PowerPoint.</summary>
    private static Paint? MapGradient(GradientFill gradient, EffectiveTheme colors, PageBuildState page, string elementRef, Matrix3x2 toPage, Func<RectangleF> getBounds, Func<Path> getBoundary)
    {
        if (GradientStopMapper.Map(gradient, colors) is not { } stops)
        {
            page.ReportOnce(DiagnosticDescriptors.GradientWithNoStops, elementRef, elementRef);
            return null;
        }

        if (stops.IsSolid)
        {
            return new SolidPaint(stops[0].Color);
        }

        RectangleF bounds = getBounds();
        Matrix3x2 boxToPage = Matrix3x2.CreateTranslation(bounds.X, bounds.Y) * toPage;
        var rotation = new FillRotation(new SizeF(bounds.Width, bounds.Height), boxToPage, toPage);
        DisplayListBuilder builder = page.Builder;
        return gradient.Shading is PathShading shading
            ? PathGradientMapper.Map(gradient, shading, stops, rotation, () => builder.AddPath(getBoundary()))
            : LinearGradientMapper.Map(gradient, stops, rotation);
    }

    private static RectangleF GetBounds(ElementContext element, StrokeStyle style)
    {
        const float Tolerance = 0.1f;
        ShapeOutline outline = element.Outline;
        StrokeStyle? solid = style.IsHairline ? null : new StrokeStyle(style.Width, style.Cap, style.Join, style.MiterLimit);
        float left = float.PositiveInfinity;
        float top = float.PositiveInfinity;
        float right = float.NegativeInfinity;
        float bottom = float.NegativeInfinity;
        foreach (ShapePath path in outline.Paths)
        {
            Path stroke = solid is null || !path.IsStroked ? path.Path : Stroker.Stroke(PictureLine.GetCenter(element, path.Path, style), solid, Tolerance);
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
