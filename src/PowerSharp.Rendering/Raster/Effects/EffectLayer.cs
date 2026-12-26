// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Rendering.Raster.Layers;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Effects;

/// <summary>
/// An output layer of an effect stack (a shadow, a reflection, a glow or the content), which composites itself one row of a tile (<see cref="EffectTiler"/>) at a time. The stack needs one row of 16-bit samples for its
/// result then, and not a surface.
/// </summary>
internal abstract class EffectLayer : IDisposable
{
    /// <summary>Composites the row of the layer source-over onto a row of 16-bit pixels.</summary>
    /// <param name="y">The row in the device space of the parent.</param>
    /// <param name="row">The premultiplied pixels of a part of the row, four samples each.</param>
    /// <param name="left">The column of the parent of the first pixel of <paramref name="row"/>.</param>
    internal abstract void CompositeRow(int y, Span<ushort> row, int left);

    /// <summary>Returns the surfaces of the layer.</summary>
    public abstract void Dispose();
}

/// <summary>An 8-bit surface as an output layer: a glow, which it owns, or the content, which it does not.</summary>
/// <param name="content">The surface and the rectangle of the parent that it covers.</param>
/// <param name="owned">Whether the layer returns the surface.</param>
internal sealed class SurfaceEffectLayer(LayerContent content, bool owned) : EffectLayer
{
    /// <inheritdoc/>
    internal override void CompositeRow(int y, Span<ushort> row, int left)
    {
        LayerRect bounds = content.Bounds;
        if (y < bounds.Top || y >= bounds.Bottom)
        {
            return;
        }

        ReadOnlySpan<byte> from = content.Surface.GetRow(y - bounds.Top);
        int end = Math.Min(bounds.Right, left + (row.Length / Surface16.SamplesPerPixel));
        for (int x = Math.Max(bounds.Left, left); x < end; x++)
        {
            int s = (x - bounds.Left) * Surface.BytesPerPixel;
            EffectPipeline.SourceOver(
                row.Slice((x - left) * Surface16.SamplesPerPixel, Surface16.SamplesPerPixel),
                Surface16.Widen(from[s]),
                Surface16.Widen(from[s + 1]),
                Surface16.Widen(from[s + 2]),
                Surface16.Widen(from[s + 3]));
        }
    }

    /// <inheritdoc/>
    public override void Dispose()
    {
        if (owned)
        {
            content.Surface.Dispose();
        }
    }
}

/// <summary>The 16-bit content as an output layer. The surface belongs to the caller.</summary>
/// <param name="content">The premultiplied samples.</param>
/// <param name="bounds">The rectangle of the parent that they cover.</param>
internal sealed class Surface16EffectLayer(Surface16 content, LayerRect bounds) : EffectLayer
{
    /// <inheritdoc/>
    internal override void CompositeRow(int y, Span<ushort> row, int left)
    {
        if (y < bounds.Top || y >= bounds.Bottom)
        {
            return;
        }

        ReadOnlySpan<ushort> from = content.GetRow(y - bounds.Top);
        int end = Math.Min(bounds.Right, left + (row.Length / Surface16.SamplesPerPixel));
        for (int x = Math.Max(bounds.Left, left); x < end; x++)
        {
            int s = (x - bounds.Left) * Surface16.SamplesPerPixel;
            EffectPipeline.SourceOver(row.Slice((x - left) * Surface16.SamplesPerPixel, Surface16.SamplesPerPixel), from[s], from[s + 1], from[s + 2], from[s + 3]);
        }
    }

    /// <inheritdoc/>
    public override void Dispose()
    {
    }
}
