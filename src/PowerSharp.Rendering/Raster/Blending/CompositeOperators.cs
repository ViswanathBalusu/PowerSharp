// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Layers;
using PowerSharp.Rendering.Raster.Clipping;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Layers;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Blending;

/// <summary>
/// Composites a layer whose <see cref="LayerParams.Composite"/> is not source-over (spec 25 section 4.9, FR-RAS-208, FR-DLS-047,
/// FR-DLS-048, T25.21.02): the layer is blended with <see cref="LayerParams.Blend"/> and then combined with the parent by the W3C general
/// formula c_o = c_s F_a + c_b F_b, α_o = α_s F_a + α_b F_b on premultiplied colours.
/// </summary>
/// <remarks>
/// <para>
/// Without a blend function the arithmetic is integer (<see cref="Div255"/>); with one it is float32, rounded half up. Every pixel of the
/// layer's rectangle within the clip is visited, so an operator that changes the backdrop where the source is transparent does so over
/// the whole layer bounds; for the other operators a transparent source leaves the pixel as it is.
/// </para>
/// <para>
/// The clip coverage c limits the effect of the operator: the result is div255(r × c + d × (255 − c)). In a non-isolated parent the
/// operator sees the group alone: the backdrop is removed from the pixel before and put back after.
/// </para>
/// </remarks>
internal static class CompositeOperators
{
    private const int SegmentPixels = 1024;

    /// <summary>Composites the content of a layer onto its parent within the clip.</summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="layers">The open layers.</param>
    /// <param name="content">The content of the layer and its rectangle in the parent.</param>
    /// <param name="parent">The parent surface.</param>
    /// <param name="opacity">The 8-bit opacity.</param>
    /// <param name="clip">The clip of the parent.</param>
    /// <param name="blend">The blend mode.</param>
    /// <param name="composite">The operator.</param>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    internal static void Composite(
        RenderContext context,
        LayerStack layers,
        LayerContent content,
        Surface parent,
        byte opacity,
        in ClipView clip,
        BlendMode blend,
        CompositeOperator composite)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(layers);
        ArgumentNullException.ThrowIfNull(parent);
        context.ThrowIfCancellationRequested();
        if (composite == CompositeOperator.Destination)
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

        bool blended = BlendCompositor.HasBlendFunction(blend);
        bool group = layers.TryFindBackdrop(parent, out Surface? under, out LayerRect underBounds);
        ClipMask? mask = clip.Mask;
        Surface source = content.Surface;
        Span<byte> fullAlpha = stackalloc byte[SegmentPixels];
        Span<byte> s = stackalloc byte[4];
        Span<byte> d = stackalloc byte[4];
        Span<byte> result = stackalloc byte[4];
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
                Span<byte> alpha = fullAlpha[..(end - x)];
                if (blended)
                {
                    layers.BackdropAlpha(parent, x, y, alpha);
                }

                for (int px = x; px < end; px++)
                {
                    byte coverage = mask is null ? (byte)255 : mask.CoverageAt(px, y);
                    if (coverage == 0)
                    {
                        continue;
                    }

                    int from = (px - region.Left) * Surface.BytesPerPixel;
                    for (int channel = 0; channel < 4; channel++)
                    {
                        s[channel] = opacity == 255 ? sourceRow[from + channel] : Div255.Multiply(sourceRow[from + channel], opacity);
                    }

                    Span<byte> pixel = parentRow.Slice((px - region.Left) * Surface.BytesPerPixel, Surface.BytesPerPixel);
                    pixel.CopyTo(d);
                    ReadOnlySpan<byte> c0 = default;
                    if (group)
                    {
                        c0 = under!.GetPixels(px + underBounds.Left, y + underBounds.Top, 1);
                        for (int channel = 0; channel < 3; channel++)
                        {
                            d[channel] = GroupCompositor.Remove(pixel[channel], c0[channel], 255 - d[3], d[3]);
                        }
                    }

                    if (blended)
                    {
                        CombineBlended(blend, composite, s, d, pixel, alpha[px - x], result);
                    }
                    else
                    {
                        Combine(composite, s, d, result);
                    }

                    if (group)
                    {
                        for (int channel = 0; channel < 3; channel++)
                        {
                            result[channel] = (byte)Math.Min(255, result[channel] + Div255.Divide(c0[channel] * (255 - result[3])));
                        }
                    }

                    for (int channel = 0; channel < 4; channel++)
                    {
                        pixel[channel] = coverage == 255
                            ? result[channel]
                            : (byte)Div255.Divide((result[channel] * coverage) + (pixel[channel] * (255 - coverage)));
                    }
                }
            }
        }
    }

    /// <summary>Applies an operator to one premultiplied source and backdrop pixel with integer arithmetic.</summary>
    internal static void Combine(CompositeOperator composite, ReadOnlySpan<byte> source, ReadOnlySpan<byte> backdrop, Span<byte> result)
    {
        int alphaS = source[3];
        int alphaB = backdrop[3];
        (int fa, int fb) = Factors(composite, alphaS, alphaB);
        for (int channel = 0; channel < 4; channel++)
        {
            int sum = (source[channel] * fa) + (backdrop[channel] * fb);
            result[channel] = sum >= Div255.MaxProduct ? (byte)255 : (byte)Div255.Divide(sum);
        }
    }

    // The blended source is (1 − α_b) c_s + α_s α_b B(C_b, C_s); the operator then combines it with the backdrop.
    private static void CombineBlended(
        BlendMode blend,
        CompositeOperator composite,
        ReadOnlySpan<byte> source,
        ReadOnlySpan<byte> backdrop,
        ReadOnlySpan<byte> stored,
        byte fullAlpha,
        Span<byte> result)
    {
        float alphaS = source[3] / 255f;
        float alphaB = backdrop[3] / 255f;
        (int fa, int fb) = Factors(composite, source[3], backdrop[3]);
        float a = fa / 255f;
        float b = fb / 255f;
        float full = fullAlpha / 255f;
        Span<float> mixed = stackalloc float[3];
        for (int channel = 0; channel < 3; channel++)
        {
            mixed[channel] = source[channel] / 255f;
        }

        if (source[3] != 0 && fullAlpha != 0)
        {
            var cs = new BlendColor(Straight(source[0], source[3]), Straight(source[1], source[3]), Straight(source[2], source[3]));
            var cb = new BlendColor(Straight(stored[0], fullAlpha), Straight(stored[1], fullAlpha), Straight(stored[2], fullAlpha));
            BlendColor value = NonSeparableBlend.IsNonSeparable(blend)
                ? NonSeparableBlend.Evaluate(blend, cb, cs)
                : new BlendColor(SeparableBlend.Evaluate(blend, cb.R, cs.R), SeparableBlend.Evaluate(blend, cb.G, cs.G), SeparableBlend.Evaluate(blend, cb.B, cs.B));
            float keep = 1f - full;
            float weight = alphaS * full;
            mixed[0] = (keep * mixed[0]) + (weight * value.R);
            mixed[1] = (keep * mixed[1]) + (weight * value.G);
            mixed[2] = (keep * mixed[2]) + (weight * value.B);
        }

        result[3] = Quantize((a * alphaS) + (b * alphaB));
        for (int channel = 0; channel < 3; channel++)
        {
            byte value = Quantize((a * mixed[channel]) + (b * (backdrop[channel] / 255f)));
            result[channel] = Math.Min(value, result[3]);
        }
    }

    private static float Straight(byte value, byte alpha)
    {
        return Math.Min(1f, value / (float)alpha);
    }

    private static byte Quantize(float value)
    {
        return (byte)Math.Clamp(MathF.Floor((value * 255f) + 0.5f), 0f, 255f);
    }

    // F_a and F_b in 255ths.
    private static (int Fa, int Fb) Factors(CompositeOperator composite, int alphaS, int alphaB)
    {
        return composite switch
        {
            CompositeOperator.Clear => (0, 0),
            CompositeOperator.Copy => (255, 0),
            CompositeOperator.Destination => (0, 255),
            CompositeOperator.DestinationOver => (255 - alphaB, 255),
            CompositeOperator.SourceIn => (alphaB, 0),
            CompositeOperator.DestinationIn => (0, alphaS),
            CompositeOperator.SourceOut => (255 - alphaB, 0),
            CompositeOperator.DestinationOut => (0, 255 - alphaS),
            CompositeOperator.SourceAtop => (alphaB, 255 - alphaS),
            CompositeOperator.DestinationAtop => (255 - alphaB, alphaS),
            CompositeOperator.Xor => (255 - alphaB, 255 - alphaS),
            CompositeOperator.PlusLighter => (255, 255),
            _ => (255, 255 - alphaS),
        };
    }
}
