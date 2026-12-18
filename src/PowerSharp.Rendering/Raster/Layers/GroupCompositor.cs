// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Layers;
using PowerSharp.Rendering.Raster.Clipping;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Layers;

/// <summary>
/// Isolated, non-isolated and pass-through groups (spec 25 section 6.6, FR-RAS-201, FR-RAS-204, RR-RAS-003, T25.05.02): which layers draw
/// straight into their parent, how a non-isolated layer starts with its backdrop and gives it back before it is composited, and the
/// general W3C formula that composites a layer with a blend function.
/// </summary>
/// <remarks>
/// <para>
/// <b>Pass-through.</b> A non-isolated layer of opacity 1 with the blend mode <see cref="BlendMode.Normal"/>, the operator
/// <see cref="CompositeOperator.SourceOver"/>, no soft mask and no effects (<see cref="IsPassThrough"/>) changes nothing that drawing its
/// content into the parent would not change, so it rents no surface: its content draws straight into the parent, and its clip
/// (<see cref="LayerParams.ClipPathId"/>) is a clip pushed around that content, as a <c>PushClip</c> of the same path would be
/// (FR-RAS-201, FR-DLS-045). Its pixels are therefore those of direct drawing, byte for byte.
/// </para>
/// <para>
/// <b>Isolated layers</b> start transparent: the pool clears every surface it rents.
/// </para>
/// <para>
/// <b>Non-isolated layers</b> start with their backdrop (<see cref="InitializeBackdrop"/>). The surface of such a layer holds, in its colour
/// channels, the premultiplied colour of the content composited over the backdrop (n), and in its alpha channel the alpha of the
/// content alone, the group alpha α_g, which starts at 0. Source-over onto that pixel is the same kernel as onto any other:
/// n' = s + n (1 − α_s) and α_g' = α_s + α_g (1 − α_s) are both the source-over of spec 25 section 6.4, so every drawing handler and
/// every nested layer draws into it unchanged and the backdrop alpha is never needed for <see cref="BlendMode.Normal"/>. A blend function
/// that needs the backdrop sees the full alpha of the backdrop, α_g united with the alpha of what lies under the layer
/// (<see cref="LayerStack.BackdropAlpha"/>).
/// </para>
/// <para>
/// At <c>PopLayer</c> the backdrop is removed before the effects, the soft mask, the opacity and the blend mode apply
/// (<see cref="RemoveBackdrop"/>): with b the premultiplied backdrop, which is still the parent's pixel because drawing went to the layer,
/// the group colour is c = n − b (1 − α_g) (W3C Compositing and Blending Level 1, section 3.3, the non-isolated group formula
/// C = C_n + (C_n − C_0)(α_0 ÷ α_g − α_0) written for premultiplied colours), so that the backdrop is not counted twice. For one source-over
/// element c = s exactly, because the removal subtracts the very product the kernel added; for several elements the result agrees with
/// an isolated group of <see cref="BlendMode.Normal"/> content within the rounding of the kernels, as the W3C model says it must.
/// </para>
/// <para>
/// <b>Blend functions.</b> <see cref="BlendMode.Normal"/> keeps the integer source-over of <see cref="LayerCompositor.SourceOver"/>. A mode
/// with a blend function (<see cref="HasBlendFunction"/>) is composited by <see cref="Blend"/> with the general formula
/// c_o = c_s (1 − α_b) + c_b (1 − α_s) + α_s α_b B(C_b, C_s), α_o = α_s + α_b (1 − α_s) (spec 25 section 6.4) in float32 on the gamma-encoded
/// values, in a fixed order without fused multiply-add, rounded half up. This task gives <see cref="BlendMode.Multiply"/> its function;
/// T25.05.03 and T25.05.04 add the other separable and the non-separable functions, and until then those modes composite as
/// <see cref="BlendMode.Normal"/>.
/// </para>
/// <para>
/// Compositing never converts to linear light (RR-RAS-003): 50% white over black is 128, not the 188 of a linear-light blend.
/// </para>
/// </remarks>
internal static class GroupCompositor
{
    // The pixels of a stack-allocated segment of backdrop alpha.
    private const int SegmentPixels = 1024;

    /// <summary>
    /// Tells whether a layer draws straight into its parent without a surface of its own (FR-RAS-201): not isolated, opacity 1,
    /// <see cref="BlendMode.Normal"/>, <see cref="CompositeOperator.SourceOver"/>, no soft mask and no effect. A clip is allowed; it becomes
    /// a clip pushed around the content.
    /// </summary>
    /// <param name="layer">The parameters of the layer.</param>
    /// <returns><see langword="true"/> when the layer needs no surface.</returns>
    internal static bool IsPassThrough(in LayerParams layer)
    {
        return !layer.Isolated
            && layer.Opacity == 1f
            && layer.Blend == BlendMode.Normal
            && layer.Composite == CompositeOperator.SourceOver
            && layer.Mask is null
            && (layer.Effects is null || layer.Effects.IsEmpty);
    }

    /// <summary>Tells whether a blend mode is composited with the general formula and its blend function rather than by integer source-over.</summary>
    /// <param name="mode">The blend mode.</param>
    /// <returns><see langword="true"/> for the modes whose blend function is implemented.</returns>
    internal static bool HasBlendFunction(BlendMode mode)
    {
        return mode == BlendMode.Multiply;
    }

    /// <summary>
    /// Starts a non-isolated layer with its backdrop: copies the colour channels of the parent's pixels under the layer and sets the
    /// alpha channel, the group alpha, to 0.
    /// </summary>
    /// <param name="layer">The surface of the layer, as wide and high as <paramref name="bounds"/>.</param>
    /// <param name="parent">The surface the layer composites onto.</param>
    /// <param name="bounds">The rectangle of the layer in the device space of <paramref name="parent"/>, inside it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="layer"/> or <paramref name="parent"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The rectangle does not match the layer or is not inside the parent.</exception>
    internal static void InitializeBackdrop(Surface layer, Surface parent, LayerRect bounds)
    {
        RequireGeometry(layer, parent, bounds);
        int bytes = bounds.Width * Surface.BytesPerPixel;
        for (int y = 0; y < bounds.Height; y++)
        {
            Span<byte> row = layer.GetRow(y);
            parent.GetRow(bounds.Top + y).Slice(bounds.Left * Surface.BytesPerPixel, bytes).CopyTo(row);
            for (int i = 3; i < bytes; i += Surface.BytesPerPixel)
            {
                row[i] = 0;
            }
        }
    }

    /// <summary>
    /// Removes the backdrop from the surface of a non-isolated layer: every colour channel becomes c = n − div255(b × (255 − α_g)),
    /// clamped to [0, α_g], where n is the channel of the layer, b that of the parent under it and α_g the alpha of the layer.
    /// </summary>
    /// <param name="context">The context of the render; its cancellation is checked every <see cref="SpanCompositor.CancellationCheckRows"/> rows.</param>
    /// <param name="layer">The surface of the layer, as wide and high as <paramref name="bounds"/>.</param>
    /// <param name="parent">The surface the layer composites onto, unchanged since the layer was opened.</param>
    /// <param name="bounds">The rectangle of the layer in the device space of <paramref name="parent"/>.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The rectangle does not match the layer or is not inside the parent.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    internal static void RemoveBackdrop(RenderContext context, Surface layer, Surface parent, LayerRect bounds)
    {
        ArgumentNullException.ThrowIfNull(context);
        RequireGeometry(layer, parent, bounds);
        int bytes = bounds.Width * Surface.BytesPerPixel;
        for (int y = 0; y < bounds.Height; y++)
        {
            if (y % SpanCompositor.CancellationCheckRows == 0)
            {
                context.ThrowIfCancellationRequested();
            }

            Span<byte> row = layer.GetRow(y);
            ReadOnlySpan<byte> backdrop = parent.GetRow(bounds.Top + y).Slice(bounds.Left * Surface.BytesPerPixel, bytes);
            for (int i = 0; i < bytes; i += Surface.BytesPerPixel)
            {
                int alpha = row[i + 3];
                int inverse = 255 - alpha;
                row[i] = Remove(row[i], backdrop[i], inverse, alpha);
                row[i + 1] = Remove(row[i + 1], backdrop[i + 1], inverse, alpha);
                row[i + 2] = Remove(row[i + 2], backdrop[i + 2], inverse, alpha);
            }
        }
    }

    /// <summary>
    /// Composites the content of a layer onto its parent within the clip with a blend function and the general W3C formula (FR-RAS-204):
    /// the source is div255(div255(s × opacity) × coverage) on every channel, and colour and alpha follow spec 25 section 6.4 in float32,
    /// rounded half up.
    /// </summary>
    /// <param name="context">The context of the render.</param>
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
            .Intersect(new RectClip(0, 0, parent.Width, parent.Height));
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

            ReadOnlySpan<byte> sourceRow = source.GetRow(y - bounds.Top);
            Span<byte> parentRow = parent.GetRow(y);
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

                    int s = (px - bounds.Left) * Surface.BytesPerPixel;
                    int d = px * Surface.BytesPerPixel;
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
    /// <param name="mode">The blend mode.</param>
    /// <param name="destination">The four bytes of the backdrop pixel, which receive the result.</param>
    /// <param name="backdropAlpha">The full alpha of the backdrop, which the blend function sees; the alpha byte of <paramref name="destination"/> for a surface that is not a non-isolated layer.</param>
    /// <param name="red">The premultiplied red of the source.</param>
    /// <param name="green">The premultiplied green of the source.</param>
    /// <param name="blue">The premultiplied blue of the source.</param>
    /// <param name="alpha">The alpha of the source.</param>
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
        destination[0] = BlendChannel(mode, red, alpha, destination[0], backdropAlpha, keepS, keepB, both);
        destination[1] = BlendChannel(mode, green, alpha, destination[1], backdropAlpha, keepS, keepB, both);
        destination[2] = BlendChannel(mode, blue, alpha, destination[2], backdropAlpha, keepS, keepB, both);
        destination[3] = (byte)(alpha + Div255.Divide(destination[3] * (255 - alpha)));
    }

    /// <summary>Evaluates a separable blend function B(C_b, C_s) on unpremultiplied colours in [0, 1].</summary>
    /// <param name="mode">The blend mode.</param>
    /// <param name="backdrop">The backdrop colour C_b.</param>
    /// <param name="source">The source colour C_s.</param>
    /// <returns>The blended colour.</returns>
    internal static float Function(BlendMode mode, float backdrop, float source)
    {
        return mode switch
        {
            BlendMode.Multiply => backdrop * source,
            _ => source,
        };
    }

    private static byte BlendChannel(BlendMode mode, byte source, byte sourceAlpha, byte backdrop, byte backdropAlpha, float keepS, float keepB, float both)
    {
        // C = c ÷ α (0 when α = 0), clamped to 1 against a colour channel that rounding left above its alpha.
        float cs = Math.Min(1f, source / (float)sourceAlpha);
        float cb = backdropAlpha == 0 ? 0f : Math.Min(1f, backdrop / (float)backdropAlpha);
        float blended = Function(mode, cb, cs);

        // c_o = c_s (1 − α_b) + c_b (1 − α_s) + α_s α_b B, three products summed left to right.
        float first = (source / 255f) * keepS;
        float second = (backdrop / 255f) * keepB;
        float third = both * blended;
        float result = (first + second) + third;
        float scaled = MathF.Floor((result * 255f) + 0.5f);
        return scaled <= 0f ? (byte)0 : scaled >= 255f ? (byte)255 : (byte)scaled;
    }

    private static byte Scale(byte value, byte opacity, byte coverage)
    {
        int scaled = opacity == 255 ? value : Div255.Divide(value * opacity);
        return coverage == 255 ? (byte)scaled : (byte)Div255.Divide(scaled * coverage);
    }

    private static byte Remove(byte composite, byte backdrop, int inverse, int alpha)
    {
        int value = composite - Div255.Divide(backdrop * inverse);
        return value <= 0 ? (byte)0 : value >= alpha ? (byte)alpha : (byte)value;
    }

    private static void RequireGeometry(Surface layer, Surface parent, LayerRect bounds)
    {
        ArgumentNullException.ThrowIfNull(layer);
        ArgumentNullException.ThrowIfNull(parent);
        if (bounds.IsEmpty || bounds.Width != layer.Width || bounds.Height != layer.Height
            || bounds.Left < 0 || bounds.Top < 0 || bounds.Right > parent.Width || bounds.Bottom > parent.Height)
        {
            throw new ArgumentException("The rectangle of the layer must match its surface and lie inside the parent.", nameof(bounds));
        }
    }
}
