// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Rendering.Native.Rendering;

/// <summary>
/// The pages that the core is not asked to draw (T26.09.06, FR-NAT-072). What sets them apart is no feature that the core could refuse, but a limit of the managed rasterizer that
/// ABI 1.0 has no field for, or a report that only the managed rasterizer can make.
/// </summary>
internal static class ManagedOnlyFeatures
{
    /// <summary>The longest side of an image or a tile that the core assumes, which is the default of <see cref="RasterLimits.MaxRenderDimension"/>.</summary>
    internal const int CoreRenderDimension = 32_768;

    /// <summary>Tells whether the managed rasterizer has to draw a page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="limits">The limits of the render.</param>
    /// <param name="hasMaterializer">Whether there is a materializer for raster images.</param>
    /// <returns><see langword="true"/> for a page with a raster image that nothing supplies, whose place is a reported placeholder; with an effect whose radius is above
    /// <see cref="RasterLimits.MaxEffectRadiusPoints"/>, which is cut in points and reported with its command (<c>PS2502</c>); and with an image, a pattern or a shape gradient under
    /// another <see cref="RasterLimits.MaxRenderDimension"/> than the core assumes.</returns>
    internal static bool IsNeeded(DisplayList page, RasterLimits limits, bool hasMaterializer)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(limits);
        bool hasOtherDimension = limits.MaxRenderDimension != CoreRenderDimension;
        foreach (object resource in page.Resources.Images.AsSpan())
        {
            if (hasOtherDimension || (!hasMaterializer && resource is ImageResource { IsVector: false }))
            {
                return true;
            }
        }

        if (hasOtherDimension)
        {
            foreach (object resource in page.Resources.Paints.AsSpan())
            {
                if (resource is PatternPaint or ShapeGradientPaint)
                {
                    return true;
                }
            }
        }

        if (HasLargeRadius(page.Commands, page.Payloads, limits.MaxEffectRadiusPoints))
        {
            return true;
        }

        foreach (SubList list in page.Resources.SubLists.AsSpan())
        {
            if (HasLargeRadius(list.Commands, list.Payloads, limits.MaxEffectRadiusPoints))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasLargeRadius(ReadOnlySpan<Command> commands, CommandPayloads payloads, float most)
    {
        if (payloads.LayerCount == 0)
        {
            return false;
        }

        foreach (Command command in commands)
        {
            if (command.Opcode != Opcode.PushLayer || command.AsPushLayer(payloads).Parameters.Effects is not { } effects)
            {
                continue;
            }

            foreach (Effect effect in effects.AsSpan())
            {
                float radius = effect switch
                {
                    OuterShadowEffect shadow => shadow.BlurRadius,
                    InnerShadowEffect shadow => shadow.BlurRadius,
                    ReflectionEffect reflection => reflection.BlurRadius,
                    GlowEffect glow => glow.Radius,
                    SoftEdgeEffect edge => edge.Radius,
                    BlurEffect blur => blur.Radius,
                    _ => 0f,
                };
                if (radius > most)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
