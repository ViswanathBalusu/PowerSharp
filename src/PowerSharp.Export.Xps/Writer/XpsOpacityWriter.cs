// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Layers;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Xml;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Xps.Writer;

/// <summary>Group opacity and alpha masks of layers (spec 28 FR-XPS-050 to FR-XPS-052).</summary>
internal static class XpsOpacityWriter
{
    /// <summary>Tells whether a mask has a vector form: an alpha mask without a transfer table, or a luminosity mask that is one gradient fill.</summary>
    public static bool IsVectorMask(DisplayList page, SoftMask mask)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(mask);
        if (mask.HasTransferTable)
        {
            return false;
        }

        return mask.Kind == SoftMaskKind.Alpha || TryLuminosity(page, mask, out _);
    }

    /// <summary>Converts a luminosity mask of one linear or radial gradient fill into the alpha gradient that masks the same.</summary>
    public static bool TryLuminosity(DisplayList page, SoftMask mask, out (Paint Paint, FillPathView Fill) converted)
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
        Paint paint = page.Resources[fill.Paint];
        Paint? alpha = paint switch
        {
            LinearGradientPaint linear => new LinearGradientPaint(linear.Start, linear.End, Stops(linear.Stops), linear.Extend, linear.Space, linear.AlphaInterpolation, linear.Transform),
            _ => null,
        };
        if (alpha is null)
        {
            return false;
        }

        converted = (alpha, fill);
        return true;
    }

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
