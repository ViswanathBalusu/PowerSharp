// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>Outlines shapes that a grayscale or black-and-white page fills with white (FR-SCN-340, spec 24 section 6.15).</summary>
/// <remarks>Measured in PowerPoint: a shape without a line whose solid fill becomes white gets a thin black outline; one with a gradient, a pattern or a picture does not.</remarks>
internal static class WhiteShapeOutline
{
    private static readonly StrokeStyle s_hairline = new(0);
    private static readonly SolidPaint s_black = new(new ColorF(0, 0, 0, 1));

    internal static void Emit(ElementContext element, Fill fill)
    {
        DisplayListBuilder builder = element.Builder;
        if (ColorModeFilter.Of(builder) is not { OutlinesWhite: true } filter
            || fill is not SolidFill solid
            || element.Format.Line.IsVisible
            || filter.Map(element.Page.Colors.Resolve(solid.Color), PaintRole.Fill) is not { R: >= 1, A: > 0 })
        {
            return;
        }

        // The color of the outline does not depend on the mode.
        builder.ColorFilter = null;
        try
        {
            using BuilderScope transform = builder.Transform(element.Transform);
            foreach (ShapePath path in element.Outline.Paths.Where(static path => path.Fill != PathFillMode.None && !path.Path.IsEmpty))
            {
                builder.StrokePath(builder.AddPath(path.Path), builder.AddStroke(s_hairline), builder.AddPaint(s_black));
            }
        }
        finally
        {
            builder.ColorFilter = filter;
        }
    }
}
