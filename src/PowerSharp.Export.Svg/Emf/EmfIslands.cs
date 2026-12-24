// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Threading;
using PowerSharp.Export.Svg.Diagnostics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Export.Svg.Emf;

/// <summary>A rendered part of the page.</summary>
/// <param name="Picture">Its pixels.</param>
/// <param name="Placement">The matrix from the unit square to its place on the page.</param>
internal sealed record EmfIsland(EmfPicture Picture, Matrix3x2 Placement);

/// <summary>Renders what the records cannot express (spec 29 FR-SVG-125, FR-SVG-128) with the managed backend, within the limit of the pixels.</summary>
internal sealed class EmfIslands
{
    private readonly ManagedRasterBackend _backend;
    private readonly float _dpi;
    private readonly long _pixelLimit;
    private readonly DiagnosticsReporter? _reporter;

    /// <summary>Creates a renderer.</summary>
    /// <param name="backend">The backend.</param>
    /// <param name="dpi">The resolution on the page.</param>
    /// <param name="pixelLimit">The most pixels of an island; below <see cref="IslandResolution.MinimumPixelLimit"/> the backend refuses the island.</param>
    /// <param name="reporter">Reports <c>PS2905</c>.</param>
    public EmfIslands(ManagedRasterBackend backend, float dpi, long pixelLimit, DiagnosticsReporter? reporter)
    {
        ArgumentNullException.ThrowIfNull(backend);
        _backend = backend;
        _dpi = dpi;
        _pixelLimit = pixelLimit;
        _reporter = reporter;
    }

    /// <summary>Gets the number of islands with visible pixels.</summary>
    public int Count { get; private set; }

    /// <summary>Renders all commands of a page that holds the content of the island.</summary>
    /// <param name="content">The page, without a background.</param>
    /// <param name="ct">Cancels the work.</param>
    /// <param name="tileWidth">The width on the page of the tile of the pattern that the content is painted with, in points, or 0.</param>
    /// <returns>The island, or <see langword="null"/> when nothing can be seen.</returns>
    public EmfIsland? Render(DisplayList content, CancellationToken ct, double tileWidth = 0)
    {
        ArgumentNullException.ThrowIfNull(content);
        RectangleF? bounds = null;
        if (content.HasCommandBounds)
        {
            foreach (RectangleF command in content.CommandBounds)
            {
                bounds = command.IsEmpty ? bounds : bounds is { } known ? RectangleF.Union(known, command) : command;
            }

            if (bounds is null)
            {
                return null;
            }
        }

        return Render(content, 0, content.CommandCount, bounds, IslandBackground.Transparent, ct, tileWidth);
    }

    /// <summary>Renders commands of a page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="first">The first command.</param>
    /// <param name="count">The number of commands.</param>
    /// <param name="bounds">Their bounds on the page, or <see langword="null"/> when they are not known.</param>
    /// <param name="background">Whether the picture includes what lies under the commands.</param>
    /// <param name="ct">Cancels the work.</param>
    /// <param name="tileWidth">The width on the page of the tile of the pattern that the commands are painted with, in points, or 0.</param>
    /// <returns>The island, or <see langword="null"/> when nothing can be seen.</returns>
    public EmfIsland? Render(DisplayList page, int first, int count, RectangleF? bounds, IslandBackground background, CancellationToken ct, double tileWidth = 0)
    {
        ArgumentNullException.ThrowIfNull(page);
        var sheet = new RectangleF(0f, 0f, page.PageSize.Width, page.PageSize.Height);
        if ((bounds is { } known ? RectangleF.Intersect(known, sheet) : sheet) is not { Width: > 0f, Height: > 0f } area)
        {
            return null;
        }

        float dpi = tileWidth > 0 ? PatternDpi(area, tileWidth) : _dpi;
        var resolution = IslandResolution.Choose(area, dpi, Math.Max(_pixelLimit, IslandResolution.MinimumPixelLimit));
        if (resolution.PixelSize.IsEmpty)
        {
            return null;
        }

        if (resolution.IsReduced && _reporter is { } reporter && reporter.IsEnabled(DiagnosticDescriptors.RasterIslandResolutionReducedToPixel3))
        {
            reporter.Report(DiagnosticDescriptors.RasterIslandResolutionReducedToPixel3);
        }

        using RasterIsland island = _backend.Render(IslandRequest.ForCommandRange(page, first, count, area, resolution.IsReduced ? resolution.Dpi : dpi, background), ct);
        var picture = EmfPicture.From(island.Image);
        if (picture.IsEmpty)
        {
            return null;
        }

        Count++;
        RectangleF place = island.Placement;
        return new EmfIsland(picture, new Matrix3x2(place.Width, 0f, 0f, place.Height, place.X, place.Y));
    }

    /// <summary>Renders the tile of a pattern onto whole pixels.</summary>
    /// <param name="tile">A page of the size of the tile.</param>
    /// <param name="toPage">The matrix from the space of the tile to the page.</param>
    /// <param name="ct">Cancels the work.</param>
    /// <returns>The pixels.</returns>
    public EmfPicture RenderTile(DisplayList tile, Matrix3x2 toPage, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tile);
        int width = Pixels(tile.PageSize.Width * Length(toPage.M11, toPage.M12));
        int height = Pixels(tile.PageSize.Height * Length(toPage.M21, toPage.M22));
        using Imaging.RasterImage pixels = _backend.Rasterize(tile, new Imaging.PixelSize(width, height), ct);
        return EmfPicture.From(pixels);
    }

    // The backend draws a tile on whole pixels. At another resolution the rounding would change the distance of the tiles, and the pattern would drift from the one on the page
    // the further it goes; so the resolution is one at which the tile has whole pixels, the smallest that is not below the wanted one, or a smaller one within the limit.
    private float PatternDpi(RectangleF area, double tileWidth)
    {
        for (int pixels = Pixels(tileWidth); pixels >= 8; pixels -= 8)
        {
            float dpi = (float)(pixels * 72.0 / tileWidth);
            if (!IslandResolution.Choose(area, dpi, Math.Max(_pixelLimit, IslandResolution.MinimumPixelLimit)).IsReduced)
            {
                return dpi;
            }
        }

        return _dpi;
    }

    /// <summary>Gets the length of an axis.</summary>
    /// <param name="x">Its horizontal part.</param>
    /// <param name="y">Its vertical part.</param>
    public static double Length(float x, float y)
    {
        return Math.Sqrt(((double)x * x) + ((double)y * y));
    }

    // Preset patterns have tiles of 8 by 8 cells, which stay sharp on a multiple of 8 pixels.
    private int Pixels(double points)
    {
        const int MaxTilePixels = 2048;
        double pixels = Math.Ceiling(points * _dpi / 72.0 / 8.0) * 8.0;
        return (int)Math.Clamp(pixels, 8, MaxTilePixels);
    }
}
