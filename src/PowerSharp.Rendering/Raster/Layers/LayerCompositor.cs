// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Layers;
using PowerSharp.Rendering.Raster.Clipping;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Layers;

/// <summary>The content of a layer at one step of <c>PopLayer</c>: a surface and the rectangle, in the device space of the parent, that its pixel (0, 0) is at.</summary>
/// <param name="Surface">The premultiplied pixels.</param>
/// <param name="Bounds">The rectangle in the device space of the parent that the surface covers.</param>
internal readonly record struct LayerContent(Surface Surface, LayerRect Bounds);

/// <summary>
/// Composites a layer onto its parent when <c>PopLayer</c> runs (spec 25 section 6.6, FR-RAS-200, FR-RAS-206, RR-RAS-004, T25.05.01): the
/// effects, the soft mask, the opacity and the blend mode, in that order, then source-over within the clip.
/// </summary>
/// <remarks>
/// <para>
/// <b>Order.</b> <see cref="Composite"/> runs <see cref="ApplyEffects"/> (T25.05.06 to T25.05.08), <see cref="ApplySoftMask"/> (T25.05.05),
/// the opacity, and the composite of the blend mode, as spec 25 section 6.6 orders them. The two hooks return the content they were given
/// until those tasks fill them in.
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
/// <b>Blend mode.</b> The blend modes other than <c>Normal</c> are filled in by T25.05.03 and T25.05.04, the Porter–Duff operators by
/// FR-RAS-208, and non-isolated groups by T25.05.02; until then <see cref="Composite"/> composites every layer source-over, as an isolated
/// <c>Normal</c> layer.
/// </para>
/// </remarks>
internal static class LayerCompositor
{
    // The pixels of a stack-allocated segment: opacity is applied one segment at a time.
    private const int SegmentPixels = 1024;

    /// <summary>Composites the surface of a layer onto its parent.</summary>
    /// <param name="context">The context of the render; its cancellation is checked every <see cref="SpanCompositor.CancellationCheckRows"/> rows.</param>
    /// <param name="layer">The parameters of the layer.</param>
    /// <param name="allocation">The surface of the layer and its rectangle in the parent.</param>
    /// <param name="parent">The surface that the layer composites onto.</param>
    /// <param name="opacity">The 8-bit opacity of the composite: the factor of the layer, times that of the flattened layers around it.</param>
    /// <param name="clip">The clip of the parent: the pixels the composite may change and their coverage.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="allocation"/> or <paramref name="parent"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="allocation"/> has no surface.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    internal static void Composite(
        RenderContext context,
        in LayerParams layer,
        LayerAllocation allocation,
        Surface parent,
        byte opacity,
        in ClipView clip)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(allocation);
        ArgumentNullException.ThrowIfNull(parent);
        if (allocation.Surface is not { } surface)
        {
            throw new ArgumentException("The layer has no surface to composite.", nameof(allocation));
        }

        var content = new LayerContent(surface, allocation.Bounds);
        content = ApplyEffects(context, in layer, content);
        content = ApplySoftMask(context, in layer, content);
        SourceOver(context, content, parent, opacity, in clip);
    }

    /// <summary>
    /// The first step of <c>PopLayer</c>: the effects of the layer (blur, soft edge, glow, shadows, reflection and fill overlay,
    /// FR-RAS-220 to FR-RAS-240) are applied to its content, into a surface whose bounds include their extents. Returns the content as it
    /// is until T25.05.06 to T25.05.08.
    /// </summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="layer">The parameters of the layer.</param>
    /// <param name="content">The content of the layer.</param>
    /// <returns>The content after the effects.</returns>
    internal static LayerContent ApplyEffects(RenderContext context, in LayerParams layer, LayerContent content)
    {
        ArgumentNullException.ThrowIfNull(context);
        _ = layer;
        return content;
    }

    /// <summary>
    /// The second step of <c>PopLayer</c>: the soft mask of the layer multiplies its content (FR-RAS-205). Returns the content as it is
    /// until T25.05.05.
    /// </summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="layer">The parameters of the layer.</param>
    /// <param name="content">The content of the layer after the effects.</param>
    /// <returns>The content after the mask.</returns>
    internal static LayerContent ApplySoftMask(RenderContext context, in LayerParams layer, LayerContent content)
    {
        ArgumentNullException.ThrowIfNull(context);
        _ = layer;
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
