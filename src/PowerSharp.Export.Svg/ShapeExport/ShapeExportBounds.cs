// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering;

namespace PowerSharp.Export.Svg.ShapeExport;

/// <summary>
/// What the page of a single shape shows (spec 29 FR-SVG-100, FR-SVG-101): the visual bounds of the shape with its line and effects, or with
/// <see cref="SvgShapeExportOptions.UseFrameSize"/> its frame, outside of which nothing is drawn; without <see cref="SvgShapeExportOptions.UseFrameRotation"/> the shape is not turned and keeps its flips.
/// The size of the page is the <c>viewBox</c> of the document.
/// </summary>
internal static class ShapeExportBounds
{
    public static ShapePageOptions PageOptions(SvgShapeExportOptions options)
    {
        return new ShapePageOptions(options.UseFrameSize ? ShapeImageBounds.Frame : ShapeImageBounds.Appearance, IncludeBackground: false, ApplyRotation: options.UseFrameRotation);
    }
}
