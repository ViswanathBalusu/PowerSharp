// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Threading;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Backends;

/// <summary>
/// The image that a raster island draws: an entry of the image table of a display list that the fallback rewriter made, standing for
/// commands that the backend cannot draw as vector content, which the backend rasterizes through an <see cref="IRasterIslandRenderer"/>
/// (spec 03 sections 5.1 and 5.2, FR-DLS-073, FR-DLS-074).
/// </summary>
/// <remarks>
/// <para>
/// <b>Where it appears.</b> <see cref="FallbackRewriter"/> replaces a construct that needs a raster island by a <c>DrawImage</c> command
/// whose image ID names an instance of this type in <see cref="DisplayList.Resources"/>; the command maps the unit square to
/// <see cref="Bounds"/> in page space, with the source rectangle (0, 0, 1, 1) and opacity 1. A backend that finds this type behind a
/// <c>DrawImage</c> (<c>list.Resources[id] is IslandImageResource island</c>) calls <see cref="Render"/>, draws the pixels of the returned
/// <see cref="RasterIsland"/> at its <see cref="RasterIsland.Placement"/> and disposes it. The pixels already contain everything the
/// construct paints, its opacity, effects, mask and (for a blend-mode fallback) the backdrop it is composited with.
/// </para>
/// <para>
/// <b>What it references.</b> <see cref="Request"/> names the commands to rasterize: for a layer, its <c>PushLayer</c> up to its
/// <c>PopLayer</c> in the page that was planned (<see cref="FallbackPlan.List"/>), not in the rewritten list; for a fill that must be
/// rasterized apart from the stroke of the same command, a small list of its own that draws the fill alone in page space. The bounds,
/// resolution and background of the request come from <see cref="IslandBounds"/>, so the island is confined to the construct within its
/// clip and the page and is aligned to the pixel grid of its resolution (FR-DLS-071, FR-DLS-075, FR-DLS-076).
/// </para>
/// <para>
/// An instance is immutable and compares by reference: every island is its own image, and the builder does not merge two of them.
/// </para>
/// </remarks>
public sealed class IslandImageResource
{
    internal IslandImageResource(IslandRequest request, BackendCapabilities capabilities, Size2I pixelSize, float requestedDpi)
    {
        Request = request;
        Capabilities = capabilities;
        PixelSize = pixelSize;
        RequestedDpi = requestedDpi;
    }

    /// <summary>Gets what the renderer rasterizes: the source commands, the page-space bounds, the resolution and the background.</summary>
    public IslandRequest Request { get; }

    /// <summary>Gets the missing capabilities that the island stands in for, for example <see cref="BackendCapabilities.Effects"/>.</summary>
    public BackendCapabilities Capabilities { get; }

    /// <summary>Gets the page-space rectangle in points that the island covers, aligned to its pixel grid: the bounds of <see cref="Request"/>.</summary>
    public RectangleF Bounds => Request.Bounds;

    /// <summary>Gets the resolution in dots per inch of page space at which the island is rendered.</summary>
    public float Dpi => Request.Dpi;

    /// <summary>Gets the resolution that was asked for before the pixel limit lowered it (<c>PS0301</c>).</summary>
    public float RequestedDpi { get; }

    /// <summary>Gets the size of the island in pixels at <see cref="Dpi"/>.</summary>
    public Size2I PixelSize { get; }

    /// <summary>Rasterizes the island.</summary>
    /// <param name="renderer">The renderer of the backend.</param>
    /// <param name="ct">The token that stops the renderer between commands.</param>
    /// <returns>The pixels and their placement; the caller owns the island and disposes it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="renderer"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public RasterIsland Render(IRasterIslandRenderer renderer, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(renderer);
        return renderer.Render(Request, ct);
    }

    /// <summary>Formats the capabilities, the pixel size and the request with the invariant culture, for debugging.</summary>
    /// <returns>For example <c>IslandImageResource Effects, 600 x 300 px: IslandRequest commands 3..8 of ...</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"IslandImageResource {Capabilities}, {PixelSize} px: {Request}");
    }
}
