// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Layers;
using PowerSharp.Rendering.Raster.Blending;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Layers;

/// <summary>
/// Isolated, non-isolated and pass-through groups (spec 25 section 6.6, FR-RAS-201, FR-RAS-204, RR-RAS-003, T25.05.02): which layers draw
/// straight into their parent, and how a non-isolated layer starts with its backdrop and gives it back before it is composited.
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
/// with a blend function (<see cref="BlendCompositor.HasBlendFunction"/>) is composited by <see cref="BlendCompositor.Blend"/> with the
/// general formula c_o = c_s (1 − α_b) + c_b (1 − α_s) + α_s α_b B(C_b, C_s), α_o = α_s + α_b (1 − α_s) (spec 25 section 6.4), where the
/// backdrop alpha α_b is the full alpha of <see cref="LayerStack.BackdropAlpha"/> (T25.05.03).
/// </para>
/// <para>
/// Compositing never converts to linear light (RR-RAS-003): 50% white over black is 128, not the 188 of a linear-light blend.
/// </para>
/// </remarks>
internal static class GroupCompositor
{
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
        LayerRect window = layer.Window;
        int bytes = window.Width * Surface.BytesPerPixel;
        for (int y = window.Top; y < window.Bottom; y++)
        {
            Span<byte> row = layer.GetPixels(window.Left, y, window.Width);
            parent.GetPixels(bounds.Left + window.Left, bounds.Top + y, window.Width).CopyTo(row);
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
        LayerRect window = layer.Window;
        int bytes = window.Width * Surface.BytesPerPixel;
        for (int y = window.Top; y < window.Bottom; y++)
        {
            if ((y - window.Top) % SpanCompositor.CancellationCheckRows == 0)
            {
                context.ThrowIfCancellationRequested();
            }

            Span<byte> row = layer.GetPixels(window.Left, y, window.Width);
            ReadOnlySpan<byte> backdrop = parent.GetPixels(bounds.Left + window.Left, bounds.Top + y, window.Width);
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

    internal static byte Remove(byte composite, byte backdrop, int inverse, int alpha)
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
