// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Effects;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Layers;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Effects;

/// <summary>
/// The outer and inner shadows of the raster backend (spec 25 section 6.7, FR-RAS-234, FR-RAS-235, T25.05.08), on the 16-bit
/// intermediates of <see cref="EffectPipeline"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Outer shadow.</b> S = colourize(transform(G_{blur÷2}(A))): the 16-bit alpha A of the filtered content is blurred with σ = blur radius ÷ 2
/// in device pixels (<see cref="AlphaBlur"/>) over the content rectangle grown by the kernel reach; the result is resampled
/// bilinearly (<see cref="Sampler16"/>) through the inverse of the <see cref="EffectTransform"/>, which scales by (s_x, s_y) and skews by
/// (k_x, k_y) about the alignment point of the content bounds and then moves by the distance along the direction; each sample a becomes the
/// shadow colour k, quantized with <see cref="ColorFExtensions.ToRgba8"/>, premultiplied as a solid paint is and widened, times a ÷ 65,535;
/// and the shadow is composited source-over onto the effect surface, beneath the layers that come after it in the plan.
/// </para>
/// <para>
/// <b>Inner shadow.</b> S = G_{blur÷2}(shift(1 − A, distance, direction)) × colour, composited source-atop inside A: the inverted alpha
/// 65,535 − A, which is 65,535 outside the content, is sampled bilinearly at the pixel centre minus the offset wherever the kernel reaches, blurred back onto the content rectangle and colourized like the outer shadow; every content pixel becomes
/// c ← S × A ÷ 65,535 + c × (65,535 − α_S) ÷ 65,535, each product rounded, limited to A, and its alpha A stays exactly as it was. Pixels where
/// A is 0 do not change, so the shadow never leaves the content.
/// </para>
/// <para>
/// Lengths are device pixels: radii through <see cref="EffectRadius"/>, which clamps them with <c>PS2502</c>, and the offset is the vector
/// of the distance along the direction mapped with the layer transform. A colour whose alpha quantizes to 0, or a transform that is
/// singular, draws nothing.
/// </para>
/// </remarks>
internal static class ShadowEffects
{
    /// <summary>Gives the pixels that an outer shadow can reach within a clip; empty when it draws nothing.</summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="effect">The outer shadow.</param>
    /// <param name="source">The filtered content.</param>
    /// <param name="clip">The rectangle that the result is cut down to.</param>
    /// <returns>The rectangle of the parent that the shadow covers within <paramref name="clip"/>.</returns>
    internal static LayerRect OuterBounds(RenderContext context, OuterShadowEffect effect, in EffectSource source, LayerRect clip)
    {
        ArgumentNullException.ThrowIfNull(effect);
        if (!TryPrepareOuter(context, effect, in source, out EffectTransform transform, out _, out int reach))
        {
            return default;
        }

        return transform.Bounds(GaussianBlur.Grow(source.Bounds, reach), clip);
    }

    /// <summary>Blurs an outer shadow and gives the layer that composites it.</summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="effect">The outer shadow.</param>
    /// <param name="source">The filtered content.</param>
    /// <param name="targetBounds">The rectangle of the parent that is composited.</param>
    /// <returns>The layer, which the caller disposes, or <see langword="null"/> when the shadow draws nothing.</returns>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The intermediates do not fit in the memory budget.</exception>
    internal static EffectLayer? PrepareOuter(RenderContext context, OuterShadowEffect effect, in EffectSource source, LayerRect targetBounds)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(effect);
        Rgba32 color = effect.Color.ToRgba8();
        if (color.A == 0 || !TryPrepareOuter(context, effect, in source, out EffectTransform transform, out double sigma, out int reach))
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
        return needed.IsEmpty ? null : new OuterShadowLayer(BlurredAlpha(context, in source, needed, sigma), needed, blurred, output, transform, color);
    }

    /// <summary>Applies an inner shadow to the 16-bit content in place.</summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="effect">The inner shadow.</param>
    /// <param name="source">The content, which is changed in place.</param>
    /// <returns><see langword="true"/> when the content was changed; <see langword="false"/> for a colour whose alpha quantizes to 0.</returns>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The intermediates do not fit in the memory budget.</exception>
    internal static bool ApplyInner(RenderContext context, InnerShadowEffect effect, in EffectSource source)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(effect);
        Rgba32 color = effect.Color.ToRgba8();
        if (color.A == 0 || source.Bounds.IsEmpty)
        {
            return false;
        }

        double sigma = EffectRadius.ToDevicePixels(context, effect.BlurRadius, "inner shadow") / 2.0;
        int reach = GaussianBlur.HalfWidth(sigma);
        (double sin, double cos) = DeterministicMath.SinCos(effect.Direction);
        double distance = effect.Distance;
        (double offsetX, double offsetY) = source.Frame.MapVector(distance * cos, distance * sin);
        if (!double.IsFinite(offsetX) || !double.IsFinite(offsetY))
        {
            return false;
        }

        LayerRect bounds = source.Bounds;
        LayerRect grown = GaussianBlur.Grow(bounds, reach);
        ushort outside = 0;
        if (GaussianBlur.UsesBoxApproximation(sigma))
        {
            // The reach is large. Only the pixels that the shifted content touches differ from 65,535, and the blur takes that value for the others.
            grown = Shifted(bounds, offsetX, offsetY, grown);
            outside = ushort.MaxValue;
        }

        // M0 = shift(1 − A): the inverted alpha at the pixel centre minus the offset, 65,535 outside the content.
        var shadow = AlphaPlane.Rent(context, grown.Width, grown.Height);
        try
        {
            var sampler = new Sampler16(source.Content, bounds);
            for (int y = 0; y < grown.Height; y++)
            {
                GaussianBlur.CheckCancellation(context, y);
                Span<ushort> row = shadow.GetRow(y);
                double cy = grown.Top + y + 0.5 - offsetY;
                for (int x = 0; x < grown.Width; x++)
                {
                    double cx = grown.Left + x + 0.5 - offsetX;
                    uint a = sampler.Locate(cx, cy, out int x0, out int y0, out uint wx, out uint wy) ? sampler.Sample(x0, y0, wx, wy, 3) : 0u;
                    row[x] = (ushort)(EffectPipeline.One16 - a);
                }
            }

            if (reach > 0)
            {
                var blurred = AlphaPlane.Rent(context, bounds.Width, bounds.Height);
                try
                {
                    AlphaBlur.Blur(context, new AlphaRows(shadow), grown, blurred, bounds, sigma, outside);
                }
                catch
                {
                    blurred.Dispose();
                    throw;
                }

                shadow.Dispose();
                shadow = blurred;
            }

            (uint red, uint green, uint blue, uint opacity) = Premultiplied16(color);
            for (int y = 0; y < bounds.Height; y++)
            {
                GaussianBlur.CheckCancellation(context, y);
                Span<ushort> content = source.Content.GetRow(y);
                ReadOnlySpan<ushort> mask = shadow.GetRow(y);
                for (int x = 0; x < bounds.Width; x++)
                {
                    int p = x * Surface16.SamplesPerPixel;
                    uint inside = content[p + 3];
                    uint s = mask[x];
                    if (inside == 0 || s == 0)
                    {
                        continue;
                    }

                    uint shadowAlpha = EffectPipeline.Divide65535(opacity * s);
                    uint keep = EffectPipeline.One16 - shadowAlpha;
                    content[p] = Atop(EffectPipeline.Divide65535(red * s), content[p], inside, keep);
                    content[p + 1] = Atop(EffectPipeline.Divide65535(green * s), content[p + 1], inside, keep);
                    content[p + 2] = Atop(EffectPipeline.Divide65535(blue * s), content[p + 2], inside, keep);
                }
            }
        }
        finally
        {
            shadow.Dispose();
        }

        return true;
    }

    /// <summary>Gives the premultiplied 16-bit colour of an effect: the 8-bit straight colour premultiplied as a solid paint is, widened.</summary>
    /// <param name="color">The 8-bit straight colour.</param>
    /// <returns>The red, green, blue and alpha samples.</returns>
    internal static (uint Red, uint Green, uint Blue, uint Alpha) Premultiplied16(Rgba32 color)
    {
        return (
            Surface16.Widen(Div255.Multiply(color.R, color.A)),
            Surface16.Widen(Div255.Multiply(color.G, color.A)),
            Surface16.Widen(Div255.Multiply(color.B, color.A)),
            Surface16.Widen(color.A));
    }

    // The part of a rectangle that the samples of moved content reach; one pixel of the rectangle when they reach none.
    private static LayerRect Shifted(LayerRect bounds, double offsetX, double offsetY, LayerRect whole)
    {
        double left = Math.Max(whole.Left, Math.Floor(bounds.Left + offsetX) - 1.0);
        double top = Math.Max(whole.Top, Math.Floor(bounds.Top + offsetY) - 1.0);
        double right = Math.Min(whole.Right, Math.Ceiling(bounds.Right + offsetX) + 1.0);
        double bottom = Math.Min(whole.Bottom, Math.Ceiling(bounds.Bottom + offsetY) + 1.0);
        return right > left && bottom > top
            ? new LayerRect((int)left, (int)top, (int)right, (int)bottom)
            : new LayerRect(whole.Left, whole.Top, whole.Left + 1, whole.Top + 1);
    }

    // c ← S × A ÷ 65,535 + c × (65,535 − α_S) ÷ 65,535, limited to A.
    private static ushort Atop(uint shadow, uint content, uint inside, uint keep)
    {
        uint value = EffectPipeline.Divide65535(shadow * inside) + EffectPipeline.Divide65535(content * keep);
        return (ushort)Math.Min(value, inside);
    }

    // The device transform, σ and the kernel reach of an outer shadow; false when it draws nothing.
    private static bool TryPrepareOuter(RenderContext context, OuterShadowEffect effect, in EffectSource source, out EffectTransform transform, out double sigma, out int reach)
    {
        sigma = EffectRadius.ToDevicePixels(context, effect.BlurRadius, "outer shadow") / 2.0;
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

    // G_{σ}(A) over a part of the content rectangle grown by the reach, in a plane that the caller disposes.
    private static AlphaPlane BlurredAlpha(RenderContext context, in EffectSource source, LayerRect blurred, double sigma)
    {
        var alpha = AlphaPlane.Rent(context, blurred.Width, blurred.Height);
        try
        {
            if (GaussianBlur.HalfWidth(sigma) > 0)
            {
                AlphaBlur.Blur(context, source.Alpha, source.Bounds, alpha, blurred, sigma);
            }
            else
            {
                // Without a blur the part is the whole content.
                for (int y = 0; y < alpha.Height; y++)
                {
                    GaussianBlur.CheckCancellation(context, y);
                    source.Alpha.CopyRow(y, alpha.GetRow(y));
                }
            }

            return alpha;
        }
        catch
        {
            alpha.Dispose();
            throw;
        }
    }

    private sealed class OuterShadowLayer(AlphaPlane alpha, LayerRect needed, LayerRect blurred, LayerRect output, EffectTransform transform, Rgba32 color) : EffectLayer
    {
        private readonly (uint Red, uint Green, uint Blue, uint Alpha) _color = Premultiplied16(color);

        internal override void CompositeRow(int y, Span<ushort> row, int left)
        {
            if (y < output.Top || y >= output.Bottom)
            {
                return;
            }

            var sampler = new Sampler16(alpha, needed, blurred);
            for (int x = output.Left; x < output.Right; x++)
            {
                (double sx, double sy) = transform.MapBack(x + 0.5, y + 0.5);
                if (!sampler.Locate(sx, sy, out int x0, out int y0, out uint wx, out uint wy))
                {
                    continue;
                }

                uint a = sampler.Sample(x0, y0, wx, wy, 0);
                if (a == 0)
                {
                    continue;
                }

                EffectPipeline.SourceOver(
                    row.Slice((x - left) * Surface16.SamplesPerPixel, Surface16.SamplesPerPixel),
                    EffectPipeline.Divide65535(_color.Red * a),
                    EffectPipeline.Divide65535(_color.Green * a),
                    EffectPipeline.Divide65535(_color.Blue * a),
                    EffectPipeline.Divide65535(_color.Alpha * a));
            }
        }

        public override void Dispose()
        {
            alpha.Dispose();
        }
    }
}
