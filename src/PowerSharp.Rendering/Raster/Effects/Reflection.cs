// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Effects;
using PowerSharp.Rendering.Raster.Layers;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Effects;

/// <summary>
/// The reflection of the raster backend (spec 25 section 6.7, FR-RAS-236, T25.05.08), on the 16-bit intermediates of
/// <see cref="EffectPipeline"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Formula.</b> R is the filtered content C multiplied by the alpha ramp, blurred with σ = blur radius ÷ 2 in device pixels
/// (<see cref="GaussianBlur.Blur16"/>) and resampled bilinearly (<see cref="Sampler16"/>) through the inverse of the
/// <see cref="EffectTransform"/>, which scales by (s_x, s_y) and skews by (k_x, k_y) about the alignment point of the content bounds and
/// then moves by the distance along the direction; R is composited source-over onto the effect surface, beneath the layers that come
/// after it in the plan.
/// </para>
/// <para>
/// <b>Mirror.</b> The mirror about the alignment edge is the negative scale of the effect: the display list expresses a mirrored
/// reflection with s_y = −1 about the bottom edge (spec 03 section 4.5, the DrawingML presets), and <see cref="EffectBounds"/> mirrors
/// through the scale as well. The scale therefore is the mirror of spec 25 section 6.7, which is not applied a second time.
/// </para>
/// <para>
/// <b>Ramp.</b> The positions are fractions of the extent of the reflection along the fade direction: a content pixel centre p is
/// placed at t = (f(p) − f_min) ÷ (f_max − f_min) with f(p) = u · L (p − a), u the unit fade direction in the device, L the device form of
/// the scale and skew and a the alignment point, and f_min and f_max the extremes of f over the corners of the content bounds; that is,
/// the ramp runs over the mirrored and scaled reflection, as spec 25 applies it after the mirror. The opacity is the start opacity up to
/// the start position, the end opacity from the end position on and linear between them (either order of the positions); it becomes the
/// factor ⌊opacity × 65,535 + 0.5⌋, which multiplies every channel with <see cref="EffectPipeline.Divide65535"/>. Content bounds without
/// extent along the fade direction put every pixel at t = 0.
/// </para>
/// </remarks>
internal static class Reflection
{
    /// <summary>Gives the pixels that a reflection can reach within a clip; empty when it draws nothing.</summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="effect">The reflection.</param>
    /// <param name="source">The filtered content.</param>
    /// <param name="clip">The rectangle that the result is cut down to.</param>
    /// <returns>The rectangle of the parent that the reflection covers within <paramref name="clip"/>.</returns>
    internal static LayerRect OutputBounds(RenderContext context, ReflectionEffect effect, in EffectSource source, LayerRect clip)
    {
        ArgumentNullException.ThrowIfNull(effect);
        if (!TryPrepare(context, effect, in source, out EffectTransform transform, out _, out int reach))
        {
            return default;
        }

        return transform.Bounds(GaussianBlur.Grow(source.Bounds, reach), clip);
    }

    /// <summary>Gives the opacity of the ramp at a fraction of the extent.</summary>
    /// <param name="t">The fraction along the fade direction.</param>
    /// <param name="startOpacity">The opacity at the start position.</param>
    /// <param name="endOpacity">The opacity at the end position.</param>
    /// <param name="startPosition">The start position.</param>
    /// <param name="endPosition">The end position.</param>
    /// <returns>The start opacity up to the start position, the end opacity from the end position on, linear between them.</returns>
    internal static double RampOpacity(double t, double startOpacity, double endOpacity, double startPosition, double endPosition)
    {
        if (startPosition == endPosition)
        {
            return t < startPosition ? startOpacity : endOpacity;
        }

        double s = (t - startPosition) / (endPosition - startPosition);
        if (!(s > 0.0))
        {
            return startOpacity;
        }

        if (s >= 1.0)
        {
            return endOpacity;
        }

        return startOpacity + ((endOpacity - startOpacity) * s);
    }

    /// <summary>Fades and blurs a reflection and gives the layer that composites it.</summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="effect">The reflection.</param>
    /// <param name="source">The filtered content.</param>
    /// <param name="targetBounds">The rectangle of the parent that is composited.</param>
    /// <returns>The layer, which the caller disposes, or <see langword="null"/> when the reflection draws nothing.</returns>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The intermediates do not fit in the memory budget.</exception>
    internal static EffectLayer? Prepare(RenderContext context, ReflectionEffect effect, in EffectSource source, LayerRect targetBounds)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(effect);
        if (!TryPrepare(context, effect, in source, out EffectTransform transform, out double sigma, out int reach))
        {
            return null;
        }

        LayerRect blurred = GaussianBlur.Grow(source.Bounds, reach);
        LayerRect output = transform.Bounds(blurred, targetBounds);
        if (output.IsEmpty)
        {
            return null;
        }

        LayerRect needed = reach == 0 ? blurred : transform.SourceBounds(output, blurred);
        return needed.IsEmpty ? null : new ReflectionLayer(Fade(context, effect, in source, transform, needed, sigma), needed, blurred, output, transform);
    }

    // The device transform, σ and the kernel reach of a reflection; false when it draws nothing.
    private static bool TryPrepare(RenderContext context, ReflectionEffect effect, in EffectSource source, out EffectTransform transform, out double sigma, out int reach)
    {
        sigma = EffectRadius.ToDevicePixels(context, effect.BlurRadius, "reflection") / 2.0;
        reach = GaussianBlur.HalfWidth(sigma);
        return EffectTransform.TryCreate(
            source.Frame,
            effect.Alignment,
            effect.ScaleX,
            effect.ScaleY,
            effect.SkewX,
            effect.SkewY,
            effect.Distance,
            effect.Direction,
            out transform);
    }

    // C times the alpha ramp, blurred over a part of the content rectangle grown by the reach, in a 16-bit surface that the caller disposes.
    private static Surface16 Fade(RenderContext context, ReflectionEffect effect, in EffectSource source, EffectTransform transform, LayerRect blurred, double sigma)
    {
        LayerRect bounds = source.Bounds;
        (double ux, double uy) = source.Frame.MapDirection(effect.FadeDirection);

        // f(p) = u · L (p − a) = gx (x − a_x) + gy (y − a_y), with (gx, gy) = Lᵀ u.
        Linear2 l = transform.Forward;
        double gx = (ux * l.A) + (uy * l.C);
        double gy = (ux * l.B) + (uy * l.D);
        double low = double.PositiveInfinity;
        double high = double.NegativeInfinity;
        for (int corner = 0; corner < 4; corner++)
        {
            (double cx, double cy) = source.Frame.Corner(corner);
            double f = (gx * (cx - transform.AnchorX)) + (gy * (cy - transform.AnchorY));
            low = Math.Min(low, f);
            high = Math.Max(high, f);
        }

        double extent = high - low;
        Surface16 faded = context.Surfaces.Rent16(bounds.Width, bounds.Height);
        try
        {
            for (int y = 0; y < bounds.Height; y++)
            {
                GaussianBlur.CheckCancellation(context, y);
                ReadOnlySpan<ushort> from = source.Content.GetRow(y);
                Span<ushort> to = faded.GetRow(y);
                double py = bounds.Top + y + 0.5 - transform.AnchorY;
                for (int x = 0; x < bounds.Width; x++)
                {
                    int p = x * Surface16.SamplesPerPixel;
                    if (from[p + 3] == 0)
                    {
                        continue;
                    }

                    double px = bounds.Left + x + 0.5 - transform.AnchorX;
                    double t = extent > 0.0 && double.IsFinite(extent) ? (((gx * px) + (gy * py)) - low) / extent : 0.0;
                    double opacity = RampOpacity(t, effect.StartOpacity, effect.EndOpacity, effect.StartPosition, effect.EndPosition);
                    uint factor = (uint)Math.Floor((opacity * EffectPipeline.One16) + 0.5);
                    to[p] = (ushort)EffectPipeline.Divide65535(from[p] * factor);
                    to[p + 1] = (ushort)EffectPipeline.Divide65535(from[p + 1] * factor);
                    to[p + 2] = (ushort)EffectPipeline.Divide65535(from[p + 2] * factor);
                    to[p + 3] = (ushort)EffectPipeline.Divide65535(from[p + 3] * factor);
                }
            }

            if (GaussianBlur.HalfWidth(sigma) == 0)
            {
                return faded;
            }

            Surface16 result = context.Surfaces.Rent16(blurred.Width, blurred.Height);
            try
            {
                GaussianBlur.Blur16(context, faded, bounds, result, blurred, sigma);
            }
            catch
            {
                result.Dispose();
                throw;
            }

            faded.Dispose();
            return result;
        }
        catch
        {
            faded.Dispose();
            throw;
        }
    }

    private sealed class ReflectionLayer(Surface16 faded, LayerRect needed, LayerRect blurred, LayerRect output, EffectTransform transform) : EffectLayer
    {
        internal override void CompositeRow(int y, Span<ushort> row, int left)
        {
            if (y < output.Top || y >= output.Bottom)
            {
                return;
            }

            var sampler = new Sampler16(faded, needed, blurred);
            int end = Math.Min(output.Right, left + (row.Length / Surface16.SamplesPerPixel));
            for (int x = Math.Max(output.Left, left); x < end; x++)
            {
                (double sx, double sy) = transform.MapBack(x + 0.5, y + 0.5);
                if (!sampler.Locate(sx, sy, out int x0, out int y0, out uint wx, out uint wy))
                {
                    continue;
                }

                uint alpha = sampler.Sample(x0, y0, wx, wy, 3);
                if (alpha == 0)
                {
                    continue;
                }

                EffectPipeline.SourceOver(
                    row.Slice((x - left) * Surface16.SamplesPerPixel, Surface16.SamplesPerPixel),
                    sampler.Sample(x0, y0, wx, wy, 0),
                    sampler.Sample(x0, y0, wx, wy, 1),
                    sampler.Sample(x0, y0, wx, wy, 2),
                    alpha);
            }
        }

        public override void Dispose()
        {
            faded.Dispose();
        }
    }
}
