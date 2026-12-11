// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;

namespace PowerSharp.Graphics.Backends;

/// <summary>
/// Rasterizes a part of a display list to premultiplied RGBA pixels: the contract that backends and importers use to draw what their
/// format cannot express as vector content (spec 03 section 5.1, FR-DLS-074).
/// </summary>
/// <remarks>
/// <para>
/// A backend that lacks a capability a layer needs (for example <see cref="BackendCapabilities.Effects"/> in PDF) gets the layer as a
/// raster island: the planner asks the renderer to rasterize the layer's commands within their bounds at the island resolution that
/// <see cref="IslandResolution"/> chose, and draws the pixels as an image with an alpha channel at the placement rectangle. The managed rasterizer implements the
/// interface; the native core may replace it.
/// </para>
/// <para>
/// Implementations must be deterministic: the same request yields the same pixels on every platform. An implementation that is safe
/// for concurrent use says so in its own documentation; the contract does not require it.
/// </para>
/// </remarks>
public interface IRasterIslandRenderer
{
    /// <summary>Rasterizes the commands that a request names within its bounds.</summary>
    /// <param name="request">What to render: the source commands, the page-space bounds, the resolution and the background policy.</param>
    /// <param name="ct">The token that asks the renderer to stop; it is honoured between commands.</param>
    /// <returns>
    /// The island: premultiplied sRGB RGBA8 pixels with transparency, and the page-space placement rectangle aligned to the pixel grid of
    /// the resolution (the grid anchored at the page origin). The caller owns the island and disposes it.
    /// </returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
    /// <exception cref="System.ArgumentException">The request does not describe something the renderer can draw, for example a command range that does not start at a layer.</exception>
    /// <exception cref="System.OperationCanceledException">The token was canceled.</exception>
    RasterIsland Render(IslandRequest request, CancellationToken ct);
}
