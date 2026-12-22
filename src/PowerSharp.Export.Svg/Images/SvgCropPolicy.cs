// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg.Images;

/// <summary>What is written for the draw of a raster image.</summary>
/// <param name="Image">The image whose pixels are written, with the crop that is applied to them.</param>
/// <param name="Transform">The matrix that maps the unit square of the written pixels to the space of the draw.</param>
/// <param name="Clip">The destination of the draw, which cuts the pixels off, or <see langword="null"/> when they end there.</param>
internal readonly record struct SvgImagePlacement(ImageResource Image, Matrix3x2 Transform, Path? Clip);

/// <summary>
/// Decides what happens to the cropped parts of a picture (spec 29 FR-SVG-054): they are cut from the pixels, or, when
/// <see cref="SvgExportOptions.DeleteCroppedAreas"/> is off, the whole image is written and clipped.
/// </summary>
internal static class SvgCropPolicy
{
    /// <summary>Resolves the crop of an image and the source rectangle of its draw.</summary>
    /// <param name="image">A raster image.</param>
    /// <param name="sourceRect">The part of the cropped image that is drawn, as fractions of it.</param>
    /// <param name="transform">The matrix of the draw, from the unit square to its destination.</param>
    /// <param name="deleteCroppedAreas">Whether the hidden parts are cut from the pixels.</param>
    /// <returns>The pixels to write and their placement.</returns>
    public static SvgImagePlacement Resolve(ImageResource image, RectangleF sourceRect, Matrix3x2 transform, bool deleteCroppedAreas)
    {
        ArgumentNullException.ThrowIfNull(image);
        RectangleF crop = image.Crop;
        var visible = new RectangleF(
            crop.X + (sourceRect.X * crop.Width),
            crop.Y + (sourceRect.Y * crop.Height),
            sourceRect.Width * crop.Width,
            sourceRect.Height * crop.Height);
        if (deleteCroppedAreas || IsWhole(visible))
        {
            return new SvgImagePlacement(WithCrop(image, visible), transform, null);
        }

        // The whole image reaches beyond the destination: u' = (u - x) / width.
        var whole = new Matrix3x2(1f / visible.Width, 0f, 0f, 1f / visible.Height, -visible.X / visible.Width, -visible.Y / visible.Height);
        return new SvgImagePlacement(WithCrop(image, new RectangleF(0f, 0f, 1f, 1f)), whole * transform, UnitSquare(transform));
    }

    /// <summary>Gets the destination parallelogram of a draw: the unit square under its matrix.</summary>
    /// <param name="transform">The matrix.</param>
    /// <returns>The path.</returns>
    public static Path UnitSquare(Matrix3x2 transform)
    {
        return new PathBuilder()
            .MoveTo(Vector2.Transform(new Vector2(0f, 0f), transform))
            .LineTo(Vector2.Transform(new Vector2(1f, 0f), transform))
            .LineTo(Vector2.Transform(new Vector2(1f, 1f), transform))
            .LineTo(Vector2.Transform(new Vector2(0f, 1f), transform))
            .Close()
            .ToPath();
    }

    private static ImageResource WithCrop(ImageResource image, RectangleF crop)
    {
        return crop == image.Crop
            ? image
            : ImageResource.CreateRaster(image.Source, image.Format, image.PixelSize, image.DpiX, image.DpiY, image.ColorSpace, image.IccProfile, crop, image.Effects);
    }

    private static bool IsWhole(RectangleF crop)
    {
        return crop.X == 0f && crop.Y == 0f && crop.Width == 1f && crop.Height == 1f;
    }
}
