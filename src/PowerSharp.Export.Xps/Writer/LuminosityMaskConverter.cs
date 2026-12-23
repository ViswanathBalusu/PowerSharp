// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Export.Xps.Writer;

/// <summary>
/// Turns a luminosity mask of one gradient into the alpha gradient that masks the same (spec 28 FR-XPS-052): XPS has opacity masks of alpha
/// only. Other luminosity masks are drawn as raster islands.
/// </summary>
internal static class LuminosityMaskConverter
{
    /// <summary>Converts a mask of one fill with a linear or radial gradient.</summary>
    /// <param name="page">The page of the mask.</param>
    /// <param name="mask">The mask.</param>
    /// <param name="converted">The alpha gradient and the fill that it covers.</param>
    /// <returns>Whether the mask has this form.</returns>
    public static bool TryConvert(DisplayList page, SoftMask mask, out (Paint Paint, FillPathView Fill) converted)
    {
        converted = default;
        if (mask.BackdropColor is { } backdrop && Luminance(backdrop) > 0f && backdrop.A > 0f)
        {
            return false;
        }

        SubList list = page.Resources.SubLists[mask.SubList];
        if (list.Commands.Length != 1 || list.Commands[0].Opcode != Opcode.FillPath)
        {
            return false;
        }

        FillPathView fill = list.Commands[0].AsFillPath();
        Paint? alpha = page.Resources[fill.Paint] switch
        {
            LinearGradientPaint linear => new LinearGradientPaint(linear.Start, linear.End, Stops(linear.Stops), linear.Extend, linear.Space, linear.AlphaInterpolation, linear.Transform),
            RadialGradientPaint radial => new RadialGradientPaint(radial.FocalCenter, radial.FocalRadius, radial.Center, radial.Radius, Stops(radial.Stops), radial.Extend, radial.Space, radial.AlphaInterpolation, radial.Transform),
            _ => null,
        };

        // A radial gradient that XPS cannot express is drawn with the rest of the layer.
        if (alpha is null || XpsBrushWriter.Plan(alpha).Outcome == XpsBrushOutcome.Island)
        {
            return false;
        }

        converted = (alpha, fill);
        return true;
    }

    // The mask value of a colour is its luminosity; the alpha of the stop counts too.
    private static GradientStops Stops(GradientStops stops)
    {
        var converted = new GradientStop[stops.Count];
        for (int i = 0; i < stops.Count; i++)
        {
            ColorF color = stops[i].Color;
            converted[i] = new GradientStop(stops[i].Offset, new ColorF(0f, 0f, 0f, Math.Clamp(Luminance(color) * color.A, 0f, 1f)));
        }

        return GradientStops.Create(converted);
    }

    private static float Luminance(ColorF color)
    {
        return (0.30f * color.R) + (0.59f * color.G) + (0.11f * color.B);
    }
}
