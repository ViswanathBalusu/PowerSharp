// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Rendering.Raster.Blending;
using PowerSharp.Rendering.Raster.Clipping;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Effects;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Layers;

/// <summary>The content of a layer at one step of <c>PopLayer</c>: a surface and the rectangle, in the device space of the parent, that its pixel (0, 0) is at.</summary>
/// <param name="Surface">The premultiplied pixels.</param>
/// <param name="Bounds">The rectangle in the device space of the parent that the surface covers.</param>
internal readonly record struct LayerContent(Surface Surface, LayerRect Bounds);

/// <summary>
/// Composites a layer onto its parent when <c>PopLayer</c> runs (spec 25 section 6.6, FR-RAS-200, FR-RAS-206, RR-RAS-004, T25.05.01): the
/// backdrop of a non-isolated layer is removed, then the effects, the soft mask, the opacity and the blend mode apply, in that order,
/// within the clip.
/// </summary>
/// <remarks>
/// <para>
/// <b>Order.</b> <see cref="Composite"/> first gives a non-isolated layer its group colour back (<see cref="GroupCompositor.RemoveBackdrop"/>,
/// T25.05.02), so that what follows sees the group result alone, and then runs <see cref="ApplyEffects"/> (T25.05.06 to T25.05.08),
/// <see cref="ApplySoftMask"/> (<see cref="SoftMaskRenderer"/>, T25.05.05), the opacity, and the composite of the blend mode, as spec 25
/// section 6.6 orders them. The effects hook applies blurs (T25.05.06), soft edges and glows (T25.05.07); a blur that grows the bounds
/// and a glow give a surface of their own, which <see cref="Composite"/> returns to the pool after the composite.
/// </para>
/// <para>
/// <b>Opacity.</b> The opacity is the 8-bit factor round(opacity × 255) (<see cref="LayerStack.OpacityFactor"/>), applied to the four
/// premultiplied channels of every layer pixel with <see cref="Div255"/> before the pixel is combined with the clip and the parent:
/// s' = div255(s × opacity). Two overlapping opaque squares drawn into one layer therefore have the same alpha in the overlap as outside
/// it, which per-command alpha would not give (RR-RAS-004).
/// </para>
/// <para>
/// <b>Clip.</b> Only the pixels inside the rectangle of the layer and the box of the clip are visited. The coverage of the clip's mask,
/// when it has one, is applied as the coverage of a run of equal values, with the same kernels as a fill: s'' = div255(s' × coverage),
/// d = s'' + div255(d × (255 − α(s''))) on every channel (spec 25 section 6.4). Scalar and vector kernels give the same bytes.
/// </para>
/// <para>
/// <b>Blend mode.</b> <c>Normal</c> is the integer source-over of <see cref="SourceOver"/>; a mode with a blend function is composited by
/// <see cref="BlendCompositor.Blend"/> with the general W3C formula (FR-RAS-204): the 11 separable modes (T25.05.03) and the four
/// non-separable ones (T25.05.04). The Porter–Duff operators are filled in by FR-RAS-208; until then those layers composite source-over.
/// </para>
/// </remarks>
internal static class LayerCompositor
{
    // The pixels of a stack-allocated segment: opacity is applied one segment at a time.
    private const int SegmentPixels = 1024;

    /// <summary>Composites the surface of a layer onto its parent.</summary>
    /// <param name="context">The context of the render; its cancellation is checked every <see cref="SpanCompositor.CancellationCheckRows"/> rows.</param>
    /// <param name="executor">The executor of the render, which draws the sub-list of a soft mask.</param>
    /// <param name="layers">The layers that are still open, which give the backdrop alpha of a blend function.</param>
    /// <param name="layer">The parameters of the layer.</param>
    /// <param name="allocation">The surface of the layer and its rectangle in the parent.</param>
    /// <param name="parent">The surface that the layer composites onto.</param>
    /// <param name="backdrop">Whether the surface is that of a non-isolated layer, which started with its backdrop.</param>
    /// <param name="opacity">The 8-bit opacity of the composite: the factor of the layer, times that of the flattened layers around it.</param>
    /// <param name="clip">The clip of the parent: the pixels the composite may change and their coverage.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="executor"/>, <paramref name="layers"/>, <paramref name="allocation"/> or <paramref name="parent"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="allocation"/> has no surface.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    internal static void Composite(
        RenderContext context,
        CommandExecutor executor,
        LayerStack layers,
        in LayerParams layer,
        LayerAllocation allocation,
        Surface parent,
        bool backdrop,
        byte opacity,
        in ClipView clip)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(executor);
        ArgumentNullException.ThrowIfNull(layers);
        ArgumentNullException.ThrowIfNull(allocation);
        ArgumentNullException.ThrowIfNull(parent);
        if (allocation.Surface is not { } surface)
        {
            throw new ArgumentException("The layer has no surface to composite.", nameof(allocation));
        }

        var content = new LayerContent(surface, allocation.Bounds);
        if (backdrop)
        {
            GroupCompositor.RemoveBackdrop(context, surface, parent, allocation.Bounds);
        }

        content = ApplyEffects(context, in layer, content, Visible(parent, in clip));
        try
        {
            content = ApplySoftMask(context, executor, in layer, content);
            if (BlendCompositor.HasBlendFunction(layer.Blend))
            {
                BlendCompositor.Blend(context, layers, content, parent, opacity, in clip, layer.Blend);
            }
            else
            {
                SourceOver(context, content, parent, opacity, in clip);
            }
        }
        finally
        {
            // An effect that grows the content renders it into a surface of its own; the layer's surface is returned by its allocation.
            if (!ReferenceEquals(content.Surface, surface))
            {
                content.Surface.Dispose();
            }
        }
    }

    /// <summary>
    /// The first step of <c>PopLayer</c>: the effects of the layer (blur, soft edge, glow, shadows, reflection and fill overlay,
    /// FR-RAS-220 to FR-RAS-240) are applied to its content, into a surface whose bounds include their extents. Blurs
    /// (<see cref="GaussianBlur.Apply"/>, T25.05.06), soft edges (<see cref="SoftEdge.Apply(RenderContext, SoftEdgeEffect, LayerContent)"/>)
    /// and glows (<see cref="Glow.Apply(RenderContext, GlowEffect, LayerContent, LayerRect)"/>, T25.05.07) are applied in the order of the
    /// stack; the other effects and the composition order of spec 03 section 4.5 follow with T25.05.08.
    /// </summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="layer">The parameters of the layer.</param>
    /// <param name="content">The content of the layer.</param>
    /// <param name="visible">The rectangle of the parent that the composite can reach; an effect that grows the content is cut down to it.</param>
    /// <returns>
    /// The content after the effects: the given surface, or a surface rented from the pool when an effect grew the bounds, which the
    /// caller disposes.
    /// </returns>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    internal static LayerContent ApplyEffects(RenderContext context, in LayerParams layer, LayerContent content, LayerRect visible)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (layer.Effects is not { IsEmpty: false } effects)
        {
            return content;
        }

        LayerContent current = content;
        try
        {
            foreach (Effect effect in effects.AsSpan())
            {
                LayerContent next = effect switch
                {
                    BlurEffect blur => GaussianBlur.Apply(context, blur, current, visible),
                    SoftEdgeEffect softEdge => SoftEdge.Apply(context, softEdge, current),
                    GlowEffect glow => Glow.Apply(context, glow, current, visible),
                    _ => current,
                };
                if (!ReferenceEquals(next.Surface, current.Surface) && !ReferenceEquals(current.Surface, content.Surface))
                {
                    current.Surface.Dispose();
                }

                current = next;
            }
        }
        catch
        {
            if (!ReferenceEquals(current.Surface, content.Surface))
            {
                current.Surface.Dispose();
            }

            throw;
        }

        return current;
    }

    // The rectangle of the parent that a composite can change: the parent surface within the box of the clip.
    private static LayerRect Visible(Surface parent, in ClipView clip)
    {
        RectClip box = new RectClip(0, 0, parent.Width, parent.Height).Intersect(clip.Box);
        return box.IsEmpty ? default : new LayerRect(box.Left, box.Top, box.Right, box.Bottom);
    }

    /// <summary>
    /// The second step of <c>PopLayer</c>: the soft mask of the layer, rendered over the content's bounds, multiplies its content in place
    /// (FR-RAS-205, <see cref="SoftMaskRenderer"/>). A layer without a mask is returned as it is.
    /// </summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="executor">The executor of the render, which draws the sub-list of the mask.</param>
    /// <param name="layer">The parameters of the layer.</param>
    /// <param name="content">The content of the layer after the effects.</param>
    /// <returns>The content after the mask.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="executor"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    internal static LayerContent ApplySoftMask(RenderContext context, CommandExecutor executor, in LayerParams layer, LayerContent content)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(executor);
        if (layer.Mask is { } mask)
        {
            SoftMaskRenderer.Apply(context, executor, mask, content);
        }

        return content;
    }

    /// <summary>
    /// The last steps of <c>PopLayer</c>: multiplies the content by the opacity and composites it onto the parent within the clip,
    /// source-over, on premultiplied 8-bit pixels.
    /// </summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="content">The content to composite and its rectangle in the parent.</param>
    /// <param name="parent">The parent surface.</param>
    /// <param name="opacity">The 8-bit opacity; 0 changes nothing.</param>
    /// <param name="clip">The clip of the parent.</param>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    internal static void SourceOver(RenderContext context, LayerContent content, Surface parent, byte opacity, in ClipView clip)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(parent);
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

        bool vector = context.Simd.Kernels == SimdKernelSet.Vector128;
        ClipMask? mask = clip.Mask;
        Surface source = content.Surface;
        Span<byte> scaled = stackalloc byte[SegmentPixels * Surface.BytesPerPixel];
        int sinceCheck = 0;
        for (int y = region.Top; y < region.Bottom; y++)
        {
            if (sinceCheck == 0)
            {
                context.ThrowIfCancellationRequested();
            }

            sinceCheck = (sinceCheck + 1) % SpanCompositor.CancellationCheckRows;
            ReadOnlySpan<byte> maskRow = default;
            if (mask is not null)
            {
                if (y < mask.Top || y >= mask.Bottom)
                {
                    continue;
                }

                maskRow = mask.GetRow(y);
            }

            Span<byte> sourceRow = source.GetRow(y - bounds.Top);
            Span<byte> parentRow = parent.GetRow(y);
            for (int x = region.Left; x < region.Right; x += SegmentPixels)
            {
                int end = Math.Min(x + SegmentPixels, region.Right);
                ReadOnlySpan<byte> segment = scaled[..0];
                segment = sourceRow.Slice((x - bounds.Left) * Surface.BytesPerPixel, (end - x) * Surface.BytesPerPixel);
                if (opacity != 255)
                {
                    // Over zero pixels, source-over gives the source scaled by the coverage: div255(s × opacity) on every channel.
                    int length = segment.Length;
                    scaled[..length].Clear();
                    SourceOverRow(vector, scaled[..length], segment, opacity);
                    segment = scaled[..length];
                }

                CompositeSegment(vector, parentRow, segment, x, end, maskRow, mask?.Left ?? 0);
            }
        }
    }

    // Composites the pixels [x, end) of a row: where the mask has a value, in runs of equal coverage.
    private static void CompositeSegment(bool vector, Span<byte> parentRow, ReadOnlySpan<byte> segment, int x, int end, ReadOnlySpan<byte> maskRow, int maskLeft)
    {
        if (maskRow.IsEmpty)
        {
            SourceOverRow(vector, parentRow.Slice(x * Surface.BytesPerPixel, segment.Length), segment, 255);
            return;
        }

        int start = x;
        int position = x;
        while (position < end)
        {
            byte coverage = CoverageAt(maskRow, maskLeft, position);
            int runEnd = position + 1;
            while (runEnd < end && CoverageAt(maskRow, maskLeft, runEnd) == coverage)
            {
                runEnd++;
            }

            if (coverage != 0)
            {
                SourceOverRow(
                    vector,
                    parentRow.Slice(position * Surface.BytesPerPixel, (runEnd - position) * Surface.BytesPerPixel),
                    segment.Slice((position - start) * Surface.BytesPerPixel, (runEnd - position) * Surface.BytesPerPixel),
                    coverage);
            }

            position = runEnd;
        }
    }

    private static byte CoverageAt(ReadOnlySpan<byte> maskRow, int maskLeft, int x)
    {
        int index = x - maskLeft;
        return (uint)index < (uint)maskRow.Length ? maskRow[index] : (byte)0;
    }

    private static void SourceOverRow(bool vector, Span<byte> destination, ReadOnlySpan<byte> source, byte coverage)
    {
        if (vector)
        {
            SpanKernels.SourceOverRowVector128(destination, source, coverage);
        }
        else
        {
            SpanKernels.SourceOverRowScalar(destination, source, coverage);
        }
    }
}
