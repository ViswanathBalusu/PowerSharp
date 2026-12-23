// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The contour of a shape with 3D formatting (RR-FMT-036). Measured in PowerPoint 16.0 build 20625: a line of the contour width with round corners, centered on
/// the outer edge of the shape and its line, in the color of the contour whatever the light and the material. A bevel covers its inner half; without a bevel all of it shows, and a
/// shape without a fill has it too.
/// </summary>
internal static class ContourBuilder
{
    /// <summary>Gets how far the contour reaches beyond the shape in points; 0 when it has none.</summary>
    internal static float GetReach(Shape3D? shape)
    {
        return shape is { ContourWidth: { } width, ContourColor: not null } && width.ToPagePoints() is > 0 and var points ? points / 2 : 0;
    }

    /// <summary>Gets the stroke that draws the contour along the silhouette.</summary>
    internal static StrokeStyle GetStroke(float reach)
    {
        return new StrokeStyle(2 * reach, StrokeCap.Round, StrokeJoin.Round);
    }

    internal static void Draw(DisplayListBuilder builder, Path silhouette, float reach, ColorF color)
    {
        builder.StrokePath(builder.AddPath(silhouette), builder.AddStroke(GetStroke(reach)), builder.AddPaint(new SolidPaint(color)));
    }
}
