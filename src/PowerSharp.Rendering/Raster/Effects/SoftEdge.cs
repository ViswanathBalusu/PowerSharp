// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Effects;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Layers;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Effects;

/// <summary>
/// The soft edge of the raster backend (spec 25 section 6.7, FR-RAS-232, T25.05.07): the content's shape eroded by 0.885 of the radius
/// with the exact distance transform, feathered with a Gaussian of σ = radius ÷ 3, and multiplied into the content.
/// </summary>
/// <remarks>
/// <para>
/// <b>Formula.</b> With r the radius in device pixels (<see cref="EffectRadius"/>), M = 1 where the exact Euclidean distance from the pixel
/// centre to the nearest pixel with A = 0 exceeds 0.885 r + 0.5 and 0 elsewhere (<see cref="AlphaMorphology.Erode"/>); M' = G_{r÷3}(M) with
/// <see cref="GaussianBlur.Blur"/>, the pixels outside the content being 0; and every premultiplied channel c of the content becomes
/// div255(c × M'), M' as an 8-bit value. The factors are the constants of <see cref="AlphaMorphology"/>.
/// </para>
/// <para>
/// <b>Bounds.</b> The soft edge draws only inside the content (spec 03 section 4.5), so it changes the content surface in place and keeps
/// its bounds. The pixels outside the surface count as transparent: a layer surface that the clip has cut (the allocator sizes it from the
/// bounds hint and the clip, T25.05.08) fades at the cut as well. A radius of 0 is the identity.
/// </para>
/// </remarks>
internal static class SoftEdge
{
    /// <summary>Applies a <see cref="SoftEdgeEffect"/> to the content of a layer, in place.</summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="effect">The soft edge.</param>
    /// <param name="content">The content of the layer; its surface is changed in place.</param>
    /// <returns>The content, with the same surface and bounds.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="effect"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The mask or the grid does not fit in the memory budget.</exception>
    internal static LayerContent Apply(RenderContext context, SoftEdgeEffect effect, LayerContent content)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(effect);
        double radius = EffectRadius.ToDevicePixels(context, effect.Radius, "soft edge");
        if (!(radius > 0.0) || content.Bounds.IsEmpty)
        {
            return content;
        }

        Apply(context, content.Surface, radius, content.Bounds);
        return content;
    }

    /// <summary>Applies a soft edge of a device radius to a surface, in place.</summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="surface">The premultiplied pixels.</param>
    /// <param name="radius">The radius in device pixels; 0 or less changes nothing.</param>
    /// <param name="place">Where the surface lies on the one around the layer, or <see langword="null"/> for its corner.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="surface"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The mask or the grid does not fit in the memory budget.</exception>
    internal static void Apply(RenderContext context, Surface surface, double radius, LayerRect? place = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(surface);
        if (!(radius > 0.0) || surface.Width == 0 || surface.Height == 0)
        {
            return;
        }

        LayerRect bounds = place ?? new LayerRect(0, 0, surface.Width, surface.Height);
        using Surface mask = context.Surfaces.Rent(surface.Width, surface.Height);
        AlphaMorphology.Erode(context, surface, mask, (radius * AlphaMorphology.SoftEdgeErosionFactor) + AlphaMorphology.PixelEdge);
        GaussianBlur.Blur(context, mask, bounds, mask, bounds, radius * AlphaMorphology.SoftEdgeSigmaFactor);
        Multiply(context, surface, mask);
    }

    // C ← C × M': every premultiplied channel times the alpha of the feathered mask, divided by 255.
    private static void Multiply(RenderContext context, Surface surface, Surface mask)
    {
        int width = surface.Width;
        SimdKernelSet kernels = context.Simd.Kernels;
        Span<byte> values = stackalloc byte[256];
        for (int y = 0; y < surface.Height; y++)
        {
            GaussianBlur.CheckCancellation(context, y);
            Span<byte> row = surface.GetRow(y);
            ReadOnlySpan<byte> factors = mask.GetRow(y);
            for (int x = 0; x < width; x += values.Length)
            {
                int count = Math.Min(values.Length, width - x);
                for (int i = 0; i < count; i++)
                {
                    values[i] = factors[((x + i) * Surface.BytesPerPixel) + 3];
                }

                SpanKernels.MultiplyMask(kernels, row.Slice(x * Surface.BytesPerPixel, count * Surface.BytesPerPixel), values[..count]);
            }
        }
    }
}
