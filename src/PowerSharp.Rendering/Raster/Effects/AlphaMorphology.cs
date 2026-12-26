// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Common;
using PowerSharp.Rendering.Raster.Layers;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Effects;

/// <summary>
/// The erosion and dilation of a layer's alpha by an exact Euclidean distance, shared by <see cref="SoftEdge"/> and <see cref="Glow"/>
/// (spec 25 section 6.7, FR-RAS-232, FR-RAS-233, T25.05.07), and the constants of their formulas.
/// </summary>
/// <remarks>
/// <para>
/// <b>Constants.</b> The threshold and the factors of the soft edge are measured in pictures that PowerPoint 16.0 build 20625 exported at
/// three resolutions; the factors of the glow are measured there at five radii. They live here,
/// and only here, so that a calibration changes this class alone.
/// </para>
/// <para>
/// <b>Distances.</b> A distance is the one between pixel centres: the exact squared distance of
/// <see cref="EuclideanDistanceTransform"/>, an integer, compared with the square of the threshold distance in <see cref="double"/>. Both
/// sides are exact or correctly rounded IEEE values, so the masks are the same bytes on every platform.
/// </para>
/// <para>
/// <b>Masks.</b> A mask is a <see cref="Surface"/> whose alpha is 255 where the condition holds and 0 elsewhere, with colour channels of 0,
/// so that <see cref="GaussianBlur.Blur"/> feathers it like any premultiplied surface and
/// the feathered value is its alpha. The squared distances are a grid of <see cref="long"/> values rented from the buffer pool of the
/// budget, so they count against <c>MemoryBudgetBytes</c>, and returned before the method ends.
/// They are computed tile by tile (<see cref="EffectTiler"/>), so a grid holds a tile and its border and not the whole surface.
/// </para>
/// </remarks>
internal static class AlphaMorphology
{
    /// <summary>The alpha from which a pixel counts as inside the content: every pixel that is drawn at all does, so that translucent shapes keep their effects.</summary>
    internal const int AlphaThreshold = 1;

    /// <summary>The soft edge erodes the alpha by this share of its radius.</summary>
    internal const double SoftEdgeErosionFactor = 0.885;

    /// <summary>The distance from the centre of a pixel to its edge, where the content starts that a soft edge erodes.</summary>
    internal const double PixelEdge = 0.5;

    /// <summary>The soft edge feathers the eroded alpha with a Gaussian of σ = this share of its radius: r ÷ 3.</summary>
    internal const double SoftEdgeSigmaFactor = 1.0 / 3.0;

    /// <summary>The glow dilates the alpha by this share of its radius, measured in PowerPoint at 5, 10, 20, 40 and 60 pt: 0.45 to 0.467.</summary>
    internal const double GlowDilationFactor = 0.46;

    /// <summary>The glow blurs the dilated alpha with a Gaussian of σ = this share of its radius: r ÷ 6, measured at the same radii.</summary>
    internal const double GlowSigmaFactor = 1.0 / 6.0;

    /// <summary>The value of a mask pixel where its condition holds.</summary>
    internal const byte Opaque = 255;

    /// <summary>
    /// Writes the eroded mask of a surface: 255 where the distance from the pixel centre to the centre of the nearest pixel with
    /// A &lt; <see cref="AlphaThreshold"/> exceeds <paramref name="distance"/>, 0 elsewhere. The pixels outside the surface are
    /// transparent, so they are such pixels.
    /// </summary>
    /// <param name="context">The context of the render: buffers and cancellation.</param>
    /// <param name="content">The premultiplied pixels whose alpha is eroded.</param>
    /// <param name="mask">Receives the mask; it has the size of <paramref name="content"/>.</param>
    /// <param name="distance">The distance in device pixels; 0 keeps every pixel that is not transparent.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The surfaces differ in size.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The grid does not fit in the memory budget.</exception>
    internal static void Erode(RenderContext context, Surface content, Surface mask, double distance)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(mask);
        if (mask.Width != content.Width || mask.Height != content.Height)
        {
            throw new ArgumentException("The mask does not have the size of the content.", nameof(mask));
        }

        // The grid has a ring of seeds around the surface: the transparent pixels next to it are the nearest of all the pixels outside,
        // because any pixel further out has a pixel of the ring between it and the surface on the same row or column.
        var bounds = new LayerRect(0, 0, content.Width, content.Height);
        var ringed = new LayerRect(-1, -1, content.Width + 1, content.Height + 1);
        int reach = checked((int)Math.Ceiling(Math.Clamp(distance, 0.0, EffectRadius.MaxDeviceRadius))) + 1;
        double limit = distance * distance;
        RunTiles(context, bounds, reach, ringed, mask, bounds, limit, inside: false, (grid, area) =>
        {
            for (int y = area.Top; y < area.Bottom; y++)
            {
                Span<long> line = grid.Slice((y - area.Top) * area.Width, area.Width);
                if (y < 0 || y >= bounds.Bottom)
                {
                    line.Clear();
                    continue;
                }

                ReadOnlySpan<byte> row = content.GetRow(y);
                for (int x = area.Left; x < area.Right; x++)
                {
                    line[x - area.Left] = x < 0 || x >= bounds.Right || row[(x * Surface.BytesPerPixel) + 3] < AlphaThreshold ? 0 : EuclideanDistanceTransform.Infinity;
                }
            }
        });
    }

    /// <summary>
    /// Writes the dilated mask of a surface over a rectangle: 255 where the distance from the pixel centre to the centre of the nearest
    /// pixel of <paramref name="content"/> with A ≥ <see cref="AlphaThreshold"/> is below <paramref name="distance"/>, 0 elsewhere.
    /// </summary>
    /// <param name="context">The context of the render: buffers and cancellation.</param>
    /// <param name="content">The premultiplied pixels whose alpha is dilated.</param>
    /// <param name="contentBounds">The rectangle that <paramref name="content"/> covers; its size is that of the surface.</param>
    /// <param name="mask">Receives the mask.</param>
    /// <param name="maskBounds">The rectangle, in the space of <paramref name="contentBounds"/>, that <paramref name="mask"/> covers.</param>
    /// <param name="distance">The distance in device pixels; 0 gives an empty mask.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A surface does not have the size of its rectangle.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The grid does not fit in the memory budget.</exception>
    internal static void Dilate(RenderContext context, Surface content, LayerRect contentBounds, Surface mask, LayerRect maskBounds, double distance)
    {
        ArgumentNullException.ThrowIfNull(context);
        GaussianBlur.CheckSurfaces(content, contentBounds, mask, maskBounds);
        if (ReferenceEquals(content, mask))
        {
            throw new ArgumentException("The mask must be a surface of its own.", nameof(mask));
        }

        double limit = distance * distance;
        RunTiles(context, maskBounds, DilationReach(distance), maskBounds, mask, maskBounds, limit, inside: true, (grid, area) =>
        {
            grid.Fill(EuclideanDistanceTransform.Infinity);
            LayerRect overlap = GaussianBlur.Intersect(contentBounds, area);
            for (int y = overlap.Top; y < overlap.Bottom; y++)
            {
                ReadOnlySpan<byte> row = content.GetRow(y - contentBounds.Top);
                Span<long> line = grid.Slice((y - area.Top) * area.Width, area.Width);
                for (int x = overlap.Left; x < overlap.Right; x++)
                {
                    if (row[((x - contentBounds.Left) * Surface.BytesPerPixel) + 3] >= AlphaThreshold)
                    {
                        line[x - area.Left] = 0;
                    }
                }
            }
        });
    }

    /// <summary>
    /// Gives how far a dilation by a distance reaches, in whole pixels along a row or a column: a pixel k columns away from a seed is at
    /// least k away, so it is below the distance only when k &lt; distance, that is k ≤ ⌈distance⌉ − 1.
    /// </summary>
    /// <param name="distance">The distance in device pixels, at most <see cref="EffectRadius.MaxDeviceRadius"/>.</param>
    /// <returns>The reach, 0 for a distance of at most 1.</returns>
    internal static int DilationReach(double distance)
    {
        if (!(distance > 1.0))
        {
            return 0;
        }

        return checked((int)Math.Ceiling(Math.Min(distance, EffectRadius.MaxDeviceRadius))) - 1;
    }

    // Writes the seeds of an area into its grid: 0 for a seed, infinity for the others.
    private delegate void SeedWriter(Span<long> grid, LayerRect area);

    // The mask of each tile from the distances in the tile and in the border that the compared distance reaches: a seed farther away cannot
    // change a pixel, and one that is near enough is in the border.
    private static void RunTiles(RenderContext context, LayerRect output, int reach, LayerRect input, Surface mask, LayerRect maskBounds, double limit, bool inside, SeedWriter seeds)
    {
        int side = EffectTiler.SideFor(context.EffectTileSize, reach);
        long widest = Math.Min(input.Width, side + (2L * reach));
        long highest = Math.Min(input.Height, side + (2L * reach));
        using RentedBuffer<long> rented = context.Budget.Buffers.Rent<long>(checked((int)(widest * highest)));
        foreach (LayerRect tile in EffectTiler.Cut(output, side))
        {
            context.ThrowIfCancellationRequested();
            LayerRect area = EffectTiler.WithBorder(tile, reach, input);
            Span<long> grid = rented.Span[..(area.Width * area.Height)];
            seeds(grid, area);
            EuclideanDistanceTransform.Transform(grid, area.Width, area.Height, context.Budget, context.ThrowIfCancellationRequested);
            for (int y = tile.Top; y < tile.Bottom; y++)
            {
                GaussianBlur.CheckCancellation(context, y - tile.Top);
                Span<byte> row = mask.GetRow(y - maskBounds.Top).Slice((tile.Left - maskBounds.Left) * Surface.BytesPerPixel, tile.Width * Surface.BytesPerPixel);
                WriteMask(row, grid.Slice(((y - area.Top) * area.Width) + tile.Left - area.Left, tile.Width), limit, inside);
            }
        }
    }

    // One row of a mask from its squared distances: 255 where D < limit (inside, the dilation) or D > limit (the erosion), 0 elsewhere.
    // A squared distance is an exact integer below 2^53, so its conversion to double is exact.
    private static void WriteMask(Span<byte> row, ReadOnlySpan<long> squared, double limit, bool inside)
    {
        row.Clear();
        for (int x = 0; x < squared.Length; x++)
        {
            long value = squared[x];
            bool set = inside
                ? value != EuclideanDistanceTransform.Infinity && value < limit
                : value > limit;
            if (set)
            {
                row[(x * Surface.BytesPerPixel) + 3] = Opaque;
            }
        }
    }
}
