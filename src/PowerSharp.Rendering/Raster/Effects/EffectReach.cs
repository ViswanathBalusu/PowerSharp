// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Rendering.Raster.Strokes;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Effects;

/// <summary>
/// How far the effects of a layer carry its pixels: what a surface that keeps a part of its pixels only (<see cref="Surface.Window"/>)
/// must keep around that part, so that the effects give the same pixels in it as on the whole layer.
/// </summary>
internal static class EffectReach
{
    /// <summary>
    /// Tells whether the result of the effects in a rectangle depends on nothing but the content within a distance of it. A blur, a glow, an
    /// inner shadow, a soft edge, a fill overlay and an outer shadow that is only moved do, the last with a bounds hint, which its anchor
    /// needs; a scaled or skewed shadow and a reflection depend on the extent of the whole content. An effect whose result starts to
    /// depend on the extent of the content must be taken out here.
    /// </summary>
    /// <param name="layer">The parameters of the layer.</param>
    /// <returns><see langword="true"/> for effects that <see cref="Grow"/> can bound, also when the layer has none.</returns>
    internal static bool IsLocal(in LayerParams layer)
    {
        if (layer.Effects is not { IsEmpty: false } effects)
        {
            return true;
        }

        bool hinted = layer.Bounds is not null;
        foreach (Effect effect in effects.AsSpan())
        {
            bool local = effect switch
            {
                BlurEffect or SoftEdgeEffect or GlowEffect or InnerShadowEffect or FillOverlayEffect => true,
                OuterShadowEffect shadow => hinted && shadow.ScaleX == 1f && shadow.ScaleY == 1f && shadow.SkewX == 0f && shadow.SkewY == 0f,
                _ => false,
            };
            if (!local)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Grows a rectangle by a bound of the distance that local effects (<see cref="IsLocal"/>) carry a pixel: for each one 2.1 times
    /// its device radius and 8 pixels, and its offset. A soft edge reaches 2.3 radii, with an erosion of 0.885 radii and a blur of σ = r ÷ 3.
    /// </summary>
    /// <param name="context">The context of the render, whose current transform is that of the layer.</param>
    /// <param name="rect">The rectangle.</param>
    /// <param name="effects">The effects.</param>
    /// <returns>The grown rectangle; at most 2^30 pixels are added on a side.</returns>
    internal static LayerRect Grow(RenderContext context, LayerRect rect, EffectStack effects)
    {
        ArgumentNullException.ThrowIfNull(context);
        int pixels = Of(context.State.Transform, context.Limits.MaxEffectRadiusPoints, effects);
        return new LayerRect(Less(rect.Left, pixels), Less(rect.Top, pixels), More(rect.Right, pixels), More(rect.Bottom, pixels));
    }

    /// <summary>Gives the bound of the distance that local effects carry a pixel, at most 2^30.</summary>
    /// <param name="m">The transform of the layer to the device.</param>
    /// <param name="maxRadius">The largest radius of an effect, <see cref="RasterLimits.MaxEffectRadiusPoints"/>.</param>
    /// <param name="effects">The effects.</param>
    internal static int Of(Matrix3x2 m, float maxRadius, EffectStack effects)
    {
        ArgumentNullException.ThrowIfNull(effects);
        double scale = ThinStrokePolicy.DeviceScale(m);
        double norm = Math.Sqrt(((double)m.M11 * m.M11) + ((double)m.M12 * m.M12) + ((double)m.M21 * m.M21) + ((double)m.M22 * m.M22));
        double reach = 0.0;
        foreach (Effect effect in effects.AsSpan())
        {
            // How many device radii an effect reads: what it dilates or erodes and what its blur reads, at most 4.15 σ (BlurPlan.Support).
            double factor = effect is SoftEdgeEffect ? 2.3 : 2.1;
            (double radius, double distance) = effect switch
            {
                BlurEffect blur => (blur.Radius, 0.0),
                SoftEdgeEffect softEdge => (softEdge.Radius, 0.0),
                GlowEffect glow => (glow.Radius, 0.0),
                FillOverlayEffect => (0.0, 0.0),
                InnerShadowEffect inner => (inner.BlurRadius, inner.Distance),
                OuterShadowEffect outer => (outer.BlurRadius, (double)outer.Distance),
                _ => (double.PositiveInfinity, double.PositiveInfinity),
            };
            double device = double.IsInfinity(radius) ? radius : Math.Min(Math.Min(radius, maxRadius) * scale, EffectRadius.MaxDeviceRadius);
            reach += (factor * device) + (Math.Abs(distance) * norm) + 8.0;
        }

        return reach < 1 << 30 ? (int)Math.Ceiling(reach) : 1 << 30;
    }

    private static int Less(int value, int amount)
    {
        return (int)Math.Max((long)value - amount, int.MinValue / 2);
    }

    private static int More(int value, int amount)
    {
        return (int)Math.Min((long)value + amount, int.MaxValue / 2);
    }
}
