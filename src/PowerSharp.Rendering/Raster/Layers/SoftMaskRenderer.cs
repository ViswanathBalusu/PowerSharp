// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Layers;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Layers;

/// <summary>
/// Alpha and luminosity soft masks (spec 25 section 6.6, FR-RAS-205, FR-DLS-042, T25.05.05): at <c>PopLayer</c> the sub-list of the mask is
/// rendered over the bounds of the layer with the layer's transform, reduced to one 8-bit value per pixel, passed through the transfer
/// table of the mask when it has one, and multiplied into every premultiplied channel of the layer.
/// </summary>
/// <remarks>
/// <para>
/// <b>Rendering.</b> The sub-list is executed by the executor of the render into a surface as large as the layer content, in the device
/// space of the layer: the transform is the layer's own (the one its content was drawn with, which <c>PushLayer</c> moved to the origin of
/// the layer surface), the clips around the layer do not apply, and the sub-list draws with its <c>DrawList</c> semantics, nested layers,
/// clips and soft masks included. A sub-list nested deeper than <c>MaxRasterLayerDepth</c> is skipped with <c>PS2502</c> as a
/// <c>DrawList</c> would be, which leaves the mask as an empty sub-list makes it.
/// </para>
/// <para>
/// <b>Values.</b> An <see cref="SoftMaskKind.Alpha"/> mask starts transparent and takes the alpha of each pixel. A
/// <see cref="SoftMaskKind.Luminosity"/> mask starts with its backdrop colour (opaque black when none was given, FR-DLS-042), premultiplied
/// and rounded half up to 8 bits, so the sub-list is composited on it by the ordinary source-over; its value is the BT.709 luminance
/// Y = (54 R + 183 G + 19 B + 128) >> 8 (spec 25 section 6.4) of the premultiplied pixel, which is the luminance of the colour times its
/// alpha with one rounding. Over an opaque backdrop the alpha is 1 and the value is the luminance itself.
/// </para>
/// <para>
/// <b>Multiplication.</b> The value v (after <see cref="SoftMask.TransferTable"/>, entry v replacing v) scales every premultiplied channel of
/// the layer: c' = div255(c × v). A mask whose sub-list draws nothing therefore removes an alpha-masked layer, and the effects, opacity and
/// blend mode that follow see the masked content (spec 25 section 6.6).
/// </para>
/// </remarks>
internal static class SoftMaskRenderer
{
    /// <summary>The BT.709 weight of red, scaled to 256 (spec 25 section 6.4).</summary>
    internal const int RedWeight = 54;

    /// <summary>The BT.709 weight of green, scaled to 256.</summary>
    internal const int GreenWeight = 183;

    /// <summary>The BT.709 weight of blue, scaled to 256.</summary>
    internal const int BlueWeight = 19;

    /// <summary>Gives the 8-bit luminance of a premultiplied pixel: (54 R + 183 G + 19 B + 128) >> 8.</summary>
    /// <param name="red">The red channel.</param>
    /// <param name="green">The green channel.</param>
    /// <param name="blue">The blue channel.</param>
    /// <returns>The luminance from 0 to 255.</returns>
    internal static byte Luminance(byte red, byte green, byte blue)
    {
        return (byte)(((RedWeight * red) + (GreenWeight * green) + (BlueWeight * blue) + 128) >> 8);
    }

    /// <summary>Gives the premultiplied 8-bit backdrop of a luminosity mask: each component times the alpha, rounded half up.</summary>
    /// <param name="color">The straight backdrop colour, every component in [0, 1].</param>
    /// <returns>The red, green, blue and alpha bytes.</returns>
    internal static (byte Red, byte Green, byte Blue, byte Alpha) PremultipliedBackdrop(ColorF color)
    {
        double alpha = Math.Clamp((double)color.A, 0.0, 1.0);
        return (ToByte(color.R * alpha), ToByte(color.G * alpha), ToByte(color.B * alpha), ToByte(alpha));
    }

    /// <summary>Renders the soft mask of a layer and multiplies it into the layer content.</summary>
    /// <param name="context">The context of the render, with the state of the layer scope that closes.</param>
    /// <param name="executor">The executor of the render, which draws the sub-list of the mask.</param>
    /// <param name="mask">The soft mask.</param>
    /// <param name="content">The content of the layer; its surface is changed in place.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The mask surface does not fit in the memory budget.</exception>
    /// <param name="placement">The rectangle of the layer, whose corner the current transform maps to, or <see langword="null"/> for that of <paramref name="content"/>.</param>
    internal static void Apply(RenderContext context, CommandExecutor executor, SoftMask mask, LayerContent content, LayerRect? placement = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(executor);
        ArgumentNullException.ThrowIfNull(mask);
        Surface layer = content.Surface;
        ArgumentNullException.ThrowIfNull(layer);

        // The pixels that the mask is needed for. Inside the layer the mask is drawn as on a surface of the size of the layer; content
        // that an effect grew beyond the layer gets a mask over its own rectangle.
        LayerRect whole = placement ?? content.Bounds;
        LayerRect kept = layer.Window.Offset(content.Bounds.Left, content.Bounds.Top);
        bool inside = kept.Intersect(whole) == kept;
        using Surface rendered = inside
            ? context.Surfaces.Rent(whole.Width, whole.Height, kept.Offset(-whole.Left, -whole.Top))
            : context.Surfaces.Rent(layer.Width, layer.Height, layer.Window);
        if (mask.Kind == SoftMaskKind.Luminosity)
        {
            (byte red, byte green, byte blue, byte alpha) = PremultipliedBackdrop(mask.BackdropColor ?? new ColorF(0f, 0f, 0f, 1f));
            rendered.Fill(red, green, blue, alpha);
        }

        LayerRect corner = inside ? whole : content.Bounds;
        (int X, int Y) origin = context.GridOrigin;
        context.GridOrigin = unchecked((origin.X + corner.Left, origin.Y + corner.Top));
        try
        {
            executor.ExecuteSubList(context, mask.SubList.Index, rendered, inside ? null : (corner.Left - whole.Left, corner.Top - whole.Top));
        }
        finally
        {
            context.GridOrigin = origin;
        }

        Multiply(context, layer, rendered, mask);
    }

    /// <summary>
    /// Multiplies the values of a rendered mask into a layer: the alpha or the luminance of each mask pixel, mapped through the transfer
    /// table, scales the four premultiplied channels of the layer pixel at the same place.
    /// </summary>
    /// <param name="context">The context of the render; its cancellation is checked every <see cref="SpanCompositor.CancellationCheckRows"/> rows.</param>
    /// <param name="layer">The layer content, changed in place.</param>
    /// <param name="rendered">The rendered mask, as large as <paramref name="layer"/>.</param>
    /// <param name="mask">The soft mask, for its kind and transfer table.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The two surfaces differ in size.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    internal static void Multiply(RenderContext context, Surface layer, Surface rendered, SoftMask mask)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(layer);
        ArgumentNullException.ThrowIfNull(rendered);
        ArgumentNullException.ThrowIfNull(mask);
        LayerRect window = layer.Window;
        LayerRect maskWindow = rendered.Window;
        if (window.Width != maskWindow.Width || window.Height != maskWindow.Height)
        {
            throw new ArgumentException("The mask must be as large as the layer.", nameof(rendered));
        }

        bool luminosity = mask.Kind == SoftMaskKind.Luminosity;
        ReadOnlySpan<byte> table = mask.TransferTable;
        SimdKernelSet kernels = context.Simd.Kernels;
        Span<byte> values = stackalloc byte[256];
        for (int y = 0; y < window.Height; y++)
        {
            if (y % SpanCompositor.CancellationCheckRows == 0)
            {
                context.ThrowIfCancellationRequested();
            }

            Span<byte> row = layer.GetPixels(window.Left, window.Top + y, window.Width);
            ReadOnlySpan<byte> maskRow = rendered.GetPixels(maskWindow.Left, maskWindow.Top + y, window.Width);
            for (int x = 0; x < window.Width; x += values.Length)
            {
                int count = Math.Min(values.Length, window.Width - x);
                for (int i = 0; i < count; i++)
                {
                    int p = (x + i) * Surface.BytesPerPixel;
                    byte value = luminosity ? Luminance(maskRow[p], maskRow[p + 1], maskRow[p + 2]) : maskRow[p + 3];
                    values[i] = table.IsEmpty ? value : table[value];
                }

                SpanKernels.MultiplyMask(kernels, row.Slice(x * Surface.BytesPerPixel, count * Surface.BytesPerPixel), values[..count]);
            }
        }
    }

    private static byte ToByte(double value)
    {
        return (byte)Math.Floor((Math.Clamp(value, 0.0, 1.0) * 255.0) + 0.5);
    }
}
