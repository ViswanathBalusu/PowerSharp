// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Diagnostics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The placeholder of a picture that cannot be drawn (FR-SCN-215, RR-IMG-040): a #F2F2F2 fill with a #A6A6A6 hairline and a broken-picture icon
/// in the middle, a quarter of the shorter side in size, all inside of the outline of the element.
/// </summary>
internal static class MissingImageEmitter
{
    private static readonly SolidPaint s_background = new(new ColorF(0xF2 / 255f, 0xF2 / 255f, 0xF2 / 255f, 1f));
    private static readonly SolidPaint s_line = new(new ColorF(0xA6 / 255f, 0xA6 / 255f, 0xA6 / 255f, 1f));
    private static readonly StrokeStyle s_hairline = new(0f);

    /// <summary>Draws the placeholder of an element.</summary>
    internal static void Emit(ElementContext element)
    {
        DisplayListBuilder builder = element.Builder;
        using BuilderScope transform = builder.Transform(element.Transform);
        foreach (ShapePath path in element.Outline.Paths)
        {
            if (path.Fill == PathFillMode.None || path.Path.IsEmpty)
            {
                continue;
            }

            builder.FillPath(builder.AddPath(path.Path), builder.AddPaint(s_background), ShapeOutline.FillRule);
            builder.StrokePath(builder.AddPath(path.Path), builder.AddStroke(s_hairline), builder.AddPaint(s_line));
        }

        DrawIcon(builder, element.Size);
    }

    /// <summary>Reports why a picture is not drawn. A link that could not be resolved was reported when it was tried.</summary>
    internal static void Report(PageBuildState page, Blip blip, string elementRef)
    {
        if (blip.Image is null && blip.Link is not null)
        {
            return;
        }

        bool isUnsupported = blip.Image is { } reference
            && reference.TryResolve(page.Snapshot.Presentation, out PresentationImage? image)
            && image.Format is ImageFormat.Emf or ImageFormat.Wmf or ImageFormat.Svg or ImageFormat.Pict;
        if (isUnsupported)
        {
            page.ReportFallback("picture", "picture " + elementRef, elementRef);
        }
        else
        {
            page.ReportOnce(PowerSharp.Diagnostics.DiagnosticDescriptors.ImageUndecodable, "picture " + elementRef, elementRef);
        }
    }

    private static void DrawIcon(DisplayListBuilder builder, SizeF size)
    {
        float side = MathF.Min(size.Width, size.Height) / 4f;
        if (!(side > 0f))
        {
            return;
        }

        var origin = new Vector2((size.Width - side) / 2f, (size.Height - side) / 2f);
        var icon = new PathBuilder();

        // The pieces of the icon of the raster placeholder: the two halves of a broken frame, a mountain and a sun, in a unit square.
        Add(icon, origin, side, [new(0f, 0f), new(0.6f, 0f), new(0.55f, 0.1f), new(0.1f, 0.1f), new(0.1f, 0.9f), new(0.35f, 0.9f), new(0.3f, 1f), new(0f, 1f)]);
        Add(icon, origin, side, [new(0.75f, 0f), new(1f, 0f), new(1f, 1f), new(0.45f, 1f), new(0.5f, 0.9f), new(0.9f, 0.9f), new(0.9f, 0.1f), new(0.7f, 0.1f)]);
        Add(icon, origin, side, [new(0.15f, 0.85f), new(0.35f, 0.5f), new(0.55f, 0.85f)]);
        Add(icon, origin, side, [new(0.7f, 0.2f), new(0.8f, 0.3f), new(0.7f, 0.4f), new(0.6f, 0.3f)]);
        builder.FillPath(builder.AddPath(icon.ToPath()), builder.AddPaint(s_line));
    }

    private static void Add(PathBuilder path, Vector2 origin, float side, ReadOnlySpan<Vector2> points)
    {
        _ = path.MoveTo(origin + (points[0] * side));
        for (int i = 1; i < points.Length; i++)
        {
            _ = path.LineTo(origin + (points[i] * side));
        }

        _ = path.Close();
    }
}
