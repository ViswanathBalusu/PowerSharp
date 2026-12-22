// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Layers;
using PowerSharp.Rendering.Raster.Clipping;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Layers;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Blending;

/// <summary>
/// Composites a layer onto its parent with a blend function and the general formula of W3C Compositing and Blending Level 1 (spec 25
/// section 6.4, FR-RAS-202, FR-RAS-203, FR-RAS-204, RR-RAS-009, T25.05.03, T25.05.04).
/// </summary>
/// <remarks>
/// <para>
/// Every pixel is premultiplied 8-bit, gamma-encoded sRGB (RR-RAS-003). For each colour channel the unpremultiplied colours
/// C_s = c_s ÷ α_s and C_b = c_b ÷ α_b (0 when α_b = 0) are formed in float32 and clamped to 1 against a channel that rounding left
/// above its alpha, the blend function B(C_b, C_s) is evaluated (per channel by <see cref="SeparableBlend"/>, on the three channels
/// together by <see cref="NonSeparableBlend"/>), and on each channel the result is combined with
/// c_o = c_s (1 − α_b) + c_b (1 − α_s) + α_s α_b B(C_b, C_s): the three products, each formed left to right, are summed left to right in
/// float32 without fused multiply-add, scaled by 255 and rounded half up (⌊x × 255 + 0.5⌋). The alpha is
/// α_o = α_s + α_b (1 − α_s), computed exactly on integers as α_s + div255(α_b × (255 − α_s)), which is that value rounded to the nearest
/// 8-bit step (never a tie). A colour channel is finally limited to the full alpha of the result, α_s + div255(α_b × (255 − α_s)) with
/// the full backdrop alpha α_b, so the pixel stays a valid premultiplied colour; for valid inputs the limit never changes a value.
/// </para>
/// <para>
/// <see cref="BlendMode.Normal"/> keeps the integer source-over of <see cref="LayerCompositor.SourceOver"/> and never comes here; every
/// other mode, the 11 separable and the 4 non-separable ones, has a blend function (<see cref="HasBlendFunction"/>).
/// </para>
/// <para>
/// There is one kernel, a scalar one, for every SIMD width of <see cref="RenderContext.Simd"/>: the bytes therefore do not depend on the
/// width the backend selected.
/// </para>
/// </remarks>
internal static class BlendCompositor
{
    // The pixels of a stack-allocated segment of backdrop alpha.
    private const int SegmentPixels = 1024;

    /// <summary>Tells whether a blend mode is composited with the general formula and its blend function rather than by integer source-over.</summary>
    /// <param name="mode">The blend mode.</param>
    /// <returns><see langword="true"/> for the 11 separable and the 4 non-separable modes, every mode but <see cref="BlendMode.Normal"/>.</returns>
    internal static bool HasBlendFunction(BlendMode mode)
    {
        return SeparableBlend.IsSeparable(mode) || NonSeparableBlend.IsNonSeparable(mode);
    }

    /// <summary>
    /// Composites the content of a layer onto its parent within the clip with a blend function and the general W3C formula (FR-RAS-204):
    /// the source is div255(div255(s × opacity) × coverage) on every channel, and colour and alpha follow spec 25 section 6.4.
    /// </summary>
    /// <param name="context">The context of the render; its cancellation is checked every <see cref="SpanCompositor.CancellationCheckRows"/> rows.</param>
    /// <param name="layers">The open layers, which give the full alpha of the backdrop.</param>
    /// <param name="content">The content of the layer and its rectangle in the parent.</param>
    /// <param name="parent">The parent surface.</param>
    /// <param name="opacity">The 8-bit opacity; 0 changes nothing.</param>
    /// <param name="clip">The clip of the parent.</param>
    /// <param name="mode">The blend mode; one for which <see cref="HasBlendFunction"/> is <see langword="true"/>.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> has no blend function.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    internal static void Blend(
        RenderContext context,
        LayerStack layers,
        LayerContent content,
        Surface parent,
        byte opacity,
        in ClipView clip,
        BlendMode mode)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(layers);
        ArgumentNullException.ThrowIfNull(parent);
        if (!HasBlendFunction(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "The blend mode has no blend function.");
        }

        context.ThrowIfCancellationRequested();
        if (opacity == 0)
        {
            return;
        }

        LayerRect bounds = content.Bounds;
        RectClip region = new RectClip(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom)
            .Intersect(clip.Box)
            .Intersect(RectClip.Of(parent.Window))
            .Intersect(RectClip.Of(content.Surface.Window.Offset(bounds.Left, bounds.Top)));
        if (region.IsEmpty)
        {
            return;
        }

        ClipMask? mask = clip.Mask;
        Surface source = content.Surface;
        Span<byte> backdropAlpha = stackalloc byte[SegmentPixels];
        for (int y = region.Top; y < region.Bottom; y++)
        {
            if ((y - region.Top) % SpanCompositor.CancellationCheckRows == 0)
            {
                context.ThrowIfCancellationRequested();
            }

            if (mask is not null && (y < mask.Top || y >= mask.Bottom))
            {
                continue;
            }

            ReadOnlySpan<byte> sourceRow = source.GetPixels(region.Left - bounds.Left, y - bounds.Top, region.Width);
            Span<byte> parentRow = parent.GetPixels(region.Left, y, region.Width);
            for (int x = region.Left; x < region.Right; x += SegmentPixels)
            {
                int end = Math.Min(x + SegmentPixels, region.Right);
                Span<byte> alpha = backdropAlpha[..(end - x)];
                layers.BackdropAlpha(parent, x, y, alpha);
                for (int px = x; px < end; px++)
                {
                    byte coverage = mask is null ? (byte)255 : mask.CoverageAt(px, y);
                    if (coverage == 0)
                    {
                        continue;
                    }

                    int s = (px - region.Left) * Surface.BytesPerPixel;
                    int d = (px - region.Left) * Surface.BytesPerPixel;
                    BlendPixel(
                        mode,
                        parentRow.Slice(d, Surface.BytesPerPixel),
                        alpha[px - x],
                        Scale(sourceRow[s], opacity, coverage),
                        Scale(sourceRow[s + 1], opacity, coverage),
                        Scale(sourceRow[s + 2], opacity, coverage),
                        Scale(sourceRow[s + 3], opacity, coverage));
                }
            }
        }
    }

    /// <summary>
    /// Composites one premultiplied source pixel onto a backdrop pixel with a blend function: the colour by the general formula in
    /// float32 and the alpha by source-over, both rounded half up.
    /// </summary>
    /// <param name="mode">The blend mode; one for which <see cref="HasBlendFunction"/> is <see langword="true"/>.</param>
    /// <param name="destination">The four bytes of the backdrop pixel, which receive the result.</param>
    /// <param name="backdropAlpha">The full alpha of the backdrop, which the blend function sees; the alpha byte of <paramref name="destination"/> for a surface that is not a non-isolated layer.</param>
    /// <param name="red">The premultiplied red of the source.</param>
    /// <param name="green">The premultiplied green of the source.</param>
    /// <param name="blue">The premultiplied blue of the source.</param>
    /// <param name="alpha">The alpha of the source.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> has no blend function.</exception>
    internal static void BlendPixel(BlendMode mode, Span<byte> destination, byte backdropAlpha, byte red, byte green, byte blue, byte alpha)
    {
        if (alpha == 0)
        {
            return;
        }

        float alphaS = alpha / 255f;
        float alphaB = backdropAlpha / 255f;
        float keepS = 1f - alphaB;
        float keepB = 1f - alphaS;
        float both = alphaS * alphaB;
        int inverse = 255 - alpha;

        // The colour of a non-isolated layer's surface is relative to the full backdrop alpha, its alpha byte is the group alpha alone:
        // the colour is limited by the full alpha of the result.
        byte limit = (byte)(alpha + Div255.Divide(backdropAlpha * inverse));
        byte backdropRed = destination[0];
        byte backdropGreen = destination[1];
        byte backdropBlue = destination[2];

        // C = c ÷ α (0 when α = 0), clamped to 1 against a colour channel that rounding left above its alpha.
        var cs = new BlendColor(Unpremultiply(red, alpha), Unpremultiply(green, alpha), Unpremultiply(blue, alpha));
        var cb = new BlendColor(
            Unpremultiply(backdropRed, backdropAlpha),
            Unpremultiply(backdropGreen, backdropAlpha),
            Unpremultiply(backdropBlue, backdropAlpha));
        BlendColor blended = NonSeparableBlend.IsNonSeparable(mode)
            ? NonSeparableBlend.Evaluate(mode, cb, cs)
            : new BlendColor(
                SeparableBlend.Evaluate(mode, cb.R, cs.R),
                SeparableBlend.Evaluate(mode, cb.G, cs.G),
                SeparableBlend.Evaluate(mode, cb.B, cs.B));

        destination[0] = Combine(red, backdropRed, blended.R, keepS, keepB, both, limit);
        destination[1] = Combine(green, backdropGreen, blended.G, keepS, keepB, both, limit);
        destination[2] = Combine(blue, backdropBlue, blended.B, keepS, keepB, both, limit);
        destination[3] = (byte)(alpha + Div255.Divide(destination[3] * inverse));
    }

    private static float Unpremultiply(byte value, byte alpha)
    {
        return alpha == 0 ? 0f : Math.Min(1f, value / (float)alpha);
    }

    private static byte Combine(byte source, byte backdrop, float blended, float keepS, float keepB, float both, byte limit)
    {
        // c_o = c_s (1 − α_b) + c_b (1 − α_s) + α_s α_b B, three products summed left to right.
        float first = (source / 255f) * keepS;
        float second = (backdrop / 255f) * keepB;
        float third = both * blended;
        float result = (first + second) + third;
        float scaled = MathF.Floor((result * 255f) + 0.5f);
        int value = scaled <= 0f ? 0 : scaled >= 255f ? 255 : (int)scaled;
        return value > limit ? limit : (byte)value;
    }

    private static byte Scale(byte value, byte opacity, byte coverage)
    {
        int scaled = opacity == 255 ? value : Div255.Divide(value * opacity);
        return coverage == 255 ? (byte)scaled : (byte)Div255.Divide(scaled * coverage);
    }
}
