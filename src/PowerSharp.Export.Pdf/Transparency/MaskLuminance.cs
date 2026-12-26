// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Export.Pdf.Shading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Export.Pdf.Transparency;

/// <summary>
/// Turns the content of a luminosity mask into grays of its BT.709 luminance (spec 27 RR-PDF-008, D-177). A viewer takes 0.30 R + 0.59 G +
/// 0.11 B of a DeviceRGB color, the raster backend the weights 54, 183 and 19 of 256 (spec 25 section 6.4). The three weights of a viewer sum to
/// 1, so it gives a gray back as it is, and the mask of the file is that of the raster backend.
/// </summary>
/// <remarks>
/// <para>
/// <b>Exactness.</b> Luminance is linear in the channels, so mapping the colors of a solid paint or the stops of a gradient that is interpolated in
/// sRGB gives the same value as mapping the painted pixels, also where paints with an alpha lie over each other. A gradient that is
/// interpolated in linear light is not linear in the encoded channels; it is first given the stops that approximate it in sRGB
/// (FR-PDF-116). Pictures get the gray effect, whose weights are those of BT.709. A mask has no raster islands, because the planner makes one
/// island of the whole layer that has it. Only a blend mode other than Normal inside of a mask that mixes two colors is not linear, and gives
/// the luminance of the grays instead of that of the colors.
/// </para>
/// </remarks>
internal sealed class MaskLuminance : DisplayListColorFilter
{
    // Spec 25 section 6.4: the weights of the raster backend, which sum to 256.
    private const int RedWeight = 54;
    private const int GreenWeight = 183;
    private const int BlueWeight = 19;

    private static readonly GrayscaleEffect s_gray = new();

    private bool _hasColors;

    private MaskLuminance()
    {
    }

    /// <inheritdoc/>
    internal override bool DrawsEffects => true;

    /// <summary>Gets a page with the content of a luminosity mask in grays.</summary>
    /// <param name="page">The page that holds the sub-list of the mask.</param>
    /// <param name="content">The sub-list of the mask.</param>
    /// <returns>The page and the sub-list to write; the given ones when the content has no color, so that it stays shared.</returns>
    public static (DisplayList Page, SubListId Content) Convert(DisplayList page, SubListId content)
    {
        // The page was within the limits of its operation, and the copy has no more than it.
        var filter = new MaskLuminance();
        var builder = new DisplayListBuilder(page.PageSize, page.Info, limits: ResourceLimits.TrustedDesktop);
        SubListId copy = new DisplayListBuilder.SubListImporter(builder, page) { Colors = filter }.MapSubList(content);
        return filter._hasColors ? (builder.Build(), copy) : (page, content);
    }

    /// <summary>Gets the luminance of a color.</summary>
    /// <param name="red">The red channel.</param>
    /// <param name="green">The green channel.</param>
    /// <param name="blue">The blue channel.</param>
    /// <returns>The luminance in the scale of the channels.</returns>
    public static double Of(double red, double green, double blue)
    {
        return ((RedWeight * red) + (GreenWeight * green) + (BlueWeight * blue)) / 256;
    }

    /// <inheritdoc/>
    internal override ColorF Map(ColorF color, PaintRole role)
    {
        if (color.R == color.G && color.G == color.B)
        {
            return color;
        }

        _hasColors = true;
        float gray = (float)Of(Math.Clamp(color.R, 0f, 1f), Math.Clamp(color.G, 0f, 1f), Math.Clamp(color.B, 0f, 1f));
        return new ColorF(gray, gray, gray, color.A);
    }

    /// <inheritdoc/>
    internal override ImageEffect? GetImageEffect(PaintRole role)
    {
        _hasColors = true;
        return s_gray;
    }

    /// <inheritdoc/>
    internal override (GradientStops Stops, GradientSpace Space, AlphaInterpolation Alpha) PrepareGradient(GradientStops stops, GradientSpace space, AlphaInterpolation alpha)
    {
        if (space == GradientSpace.Srgb || !HasColors(stops))
        {
            return (stops, space, alpha);
        }

        // The stops of the expansion are those of straight interpolation. A stop without alpha that is premultiplied has the color of its neighbor on each side.
        GradientStops expanded = LinearSrgbStopExpander.Expand(stops, space, alpha);
        if (alpha == AlphaInterpolation.Straight)
        {
            return (expanded, GradientSpace.Srgb, alpha);
        }

        var result = new List<GradientStop>(expanded.Count + 2);
        for (int i = 0; i < expanded.Count; i++)
        {
            GradientStop stop = expanded[i];
            if (stop.Color.A > 0f)
            {
                result.Add(stop);
                continue;
            }

            result.Add(new GradientStop(stop.Offset, Transparent(expanded[Math.Max(i - 1, 0)].Color)));
            result.Add(new GradientStop(stop.Offset, Transparent(expanded[Math.Min(i + 1, expanded.Count - 1)].Color)));
        }

        return (GradientStops.Create([.. result]), GradientSpace.Srgb, AlphaInterpolation.Straight);
    }

    private static ColorF Transparent(ColorF color)
    {
        return new ColorF(color.R, color.G, color.B, 0f);
    }

    private static bool HasColors(GradientStops stops)
    {
        foreach (GradientStop stop in stops.AsSpan())
        {
            if (stop.Color.R != stop.Color.G || stop.Color.G != stop.Color.B)
            {
                return true;
            }
        }

        return false;
    }
}
