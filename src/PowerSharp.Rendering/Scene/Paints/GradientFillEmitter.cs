// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Diagnostics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws gradients in shapes and backgrounds (FR-SCN-094, FR-SCN-095).</summary>
internal sealed class GradientFillEmitter : IFillEmitter
{
    public bool TryFill(PageBuildState page, FillArea area)
    {
        if (area.Fill is not GradientFill gradient)
        {
            return false;
        }

        if (GradientStopMapper.Map(gradient, area.Colors, area.Mode) is not { } stops)
        {
            page.ReportOnce(DiagnosticDescriptors.GradientWithNoStops, area.Ref, area.Ref);
            return true;
        }

        DisplayListBuilder builder = page.Builder;
        var rotation = new FillRotation(area.Box, area.BoxToPage ?? area.ToPage, area.ToPage) { Outline = area.Boundary };
        if (stops.IsSolid || !PathGradientTiles.TryDraw(builder, area, gradient, stops, rotation))
        {
            builder.FillPath(builder.AddPath(area.Outline), builder.AddPaint(GetPaint(gradient, stops, area, rotation, builder)), area.FillRule);
        }

        return true;
    }

    private static Paint GetPaint(GradientFill gradient, GradientStops stops, FillArea area, in FillRotation rotation, DisplayListBuilder builder)
    {
        if (stops.IsSolid)
        {
            return new SolidPaint(stops[0].Color);
        }

        // Without a boundary the box is the frame of the gradient, but its bands still follow what is filled.
        return gradient.Shading is PathShading shading
            ? PathGradientMapper.Map(gradient, shading, stops, rotation, area.GradientForm, builder.AddPath)
            : LinearGradientMapper.Map(gradient, stops, rotation);
    }
}
