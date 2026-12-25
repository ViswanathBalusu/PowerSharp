// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Threading;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Transparency;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Pdf.Images;

/// <summary>
/// Vector pictures (spec 27 FR-PDF-155). The page emitter writes their sub-lists as Form XObjects; this writer draws EMF and WMF pictures as
/// pixels when the options ask for it (<c>MetafilesAsPng</c>).
/// </summary>
internal sealed class VectorImageWriter
{
    private readonly RasterIslandWriter _islands;
    private readonly IRasterIslandRenderer _renderer;
    private readonly float? _metafileDpi;
    private readonly long _pixelLimit;

    /// <summary>Creates the writer.</summary>
    /// <param name="islands">The writer of the pixels; equal pixels are written once.</param>
    /// <param name="renderer">The rasterizer.</param>
    /// <param name="metafileDpi"><c>MetafileRasterDpi</c>, or <see langword="null"/> to keep metafiles as vectors.</param>
    /// <param name="pixelLimit">The most pixels of one picture.</param>
    public VectorImageWriter(RasterIslandWriter islands, IRasterIslandRenderer renderer, float? metafileDpi, long pixelLimit)
    {
        _islands = islands;
        _renderer = renderer;
        _metafileDpi = metafileDpi;
        _pixelLimit = pixelLimit;
    }

    /// <summary>Gets the number of pictures written as pixels.</summary>
    public int RasterCount { get; private set; }

    /// <summary>Tells whether a picture is drawn as pixels.</summary>
    public bool IsRasterized(ImageResource image)
    {
        return _metafileDpi is not null && image.Format is ImageFormat.Emf or ImageFormat.Wmf;
    }

    /// <summary>Renders the visible part of a metafile at its placed size and draws it.</summary>
    /// <param name="content">The content stream.</param>
    /// <param name="page">The page that holds the sub-list.</param>
    /// <param name="image">The picture.</param>
    /// <param name="transform">The matrix from the unit square to the current space.</param>
    /// <param name="source">The part of the picture that fills the unit square.</param>
    /// <param name="opacity">The opacity, above 0.</param>
    /// <param name="userUnit">The size of one unit of the page in points.</param>
    /// <param name="resources">The resources of the content stream.</param>
    /// <param name="states">The opacity states.</param>
    /// <param name="ct">A token that cancels the work.</param>
    /// <returns><see langword="false"/> when the graphics states nest too deeply for the profile.</returns>
    public bool TryDrawRaster(
        PdfContentWriter content,
        DisplayList page,
        ImageResource image,
        Matrix3x2 transform,
        RectangleF source,
        float opacity,
        double userUnit,
        PdfResourceScope resources,
        ExtGStateRegistry states,
        CancellationToken ct)
    {
        RectangleF visible = VectorImage.VisibleBounds(image);
        var region = new RectangleF(
            visible.X + (source.X * visible.Width),
            visible.Y + (source.Y * visible.Height),
            source.Width * visible.Width,
            source.Height * visible.Height);
        PdfMatrix placed = PdfMatrix.From(transform).Then(content.CurrentTransform);
        double inchesPerWidth = DeterministicMath.Hypot(placed.A, placed.B) * userUnit / 72;
        double inchesPerHeight = DeterministicMath.Hypot(placed.C, placed.D) * userUnit / 72;
        float dpi = (float)(_metafileDpi!.Value * 72 * Math.Max(inchesPerWidth / region.Width, inchesPerHeight / region.Height));
        if (!(dpi > 0f && float.IsFinite(dpi)))
        {
            return true;
        }

        var resolution = IslandResolution.Choose(region, dpi, _pixelLimit, pageIndex: null);
        if (resolution.PixelSize.IsEmpty)
        {
            return true;
        }

        var request = IslandRequest.ForSubList(page, image.VectorContent!.Value, region, resolution.Dpi);
        int number;
        RectangleF placement;
        using (RasterIsland raster = _renderer.Render(request, ct))
        {
            placement = raster.Placement;
            if (!_islands.TryWriteImage(raster.Image.Pixels, raster.PixelSize, raster.Image.Stride, out number, out bool isNew))
            {
                return true;
            }

            RasterCount += isNew ? 1 : 0;
        }

        // The rendered pixels cover the placement, which holds the region; the region fills the unit square.
        var unitToPlacement = new Matrix3x2(
            placement.Width / region.Width,
            0f,
            0f,
            placement.Height / region.Height,
            (placement.X - region.X) / region.Width,
            (placement.Y - region.Y) / region.Height);
        return ImagePlacementWriter.TryDraw(content, number, unitToPlacement * transform, new RectangleF(0f, 0f, 1f, 1f), opacity, resources, states);
    }
}
