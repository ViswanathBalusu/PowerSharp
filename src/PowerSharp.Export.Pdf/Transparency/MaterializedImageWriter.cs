// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Text;
using System.Threading;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Transparency;

/// <summary>
/// Draws pictures from their processed pixels: a color image without loss, and a soft mask when the picture is transparent. Pictures with the
/// same pixels are written once.
/// </summary>
/// <remarks>
/// It stands in for the image XObjects of S27.08, which write JPEG files unchanged, defer the encoding to the end of the document and use the
/// other image options.
/// </remarks>
internal sealed class MaterializedImageWriter
{
    // FR-PDF-149: an image is reduced when it has more than this many times the pixels that suffice.
    private const double Tolerance = 1.1;

    // Image space has the first row at the top of the unit square with y up, a display list has it with y down (spec 27 section 6.4).
    private static readonly Matrix3x2 s_imageFlip = new(1f, 0f, 0f, -1f, 0f, 1f);

    private readonly IImageMaterializer _materializer;
    private readonly RasterIslandWriter _pixels;
    private readonly ExtGStateRegistry _states;
    private readonly float? _resolution;

    public MaterializedImageWriter(IImageMaterializer materializer, RasterIslandWriter pixels, ExtGStateRegistry states, float? resolution)
    {
        _materializer = materializer;
        _pixels = pixels;
        _states = states;
        _resolution = resolution;
    }

    /// <summary>Gets or sets the size of one unit of the current page in points (FR-PDF-013).</summary>
    public double UserUnit { get; set; } = 1;

    /// <summary>Gets the number of image XObjects written, without soft masks.</summary>
    public int ImageCount { get; private set; }

    /// <summary>Gets how many of them have fewer pixels than their source.</summary>
    public int DownsampledCount { get; private set; }

    /// <summary>Gets whether a picture came from a JPEG file.</summary>
    public bool HasJpegSource { get; private set; }

    /// <summary>Draws a picture.</summary>
    /// <param name="content">The content stream.</param>
    /// <param name="image">The picture; not a vector picture.</param>
    /// <param name="transform">The matrix from the unit square, with its origin at the top left of the picture, to the current space.</param>
    /// <param name="source">The part of the picture that fills the unit square.</param>
    /// <param name="opacity">The opacity, above 0.</param>
    /// <param name="resources">The resources of the content stream.</param>
    /// <param name="ct">A token that cancels the work.</param>
    /// <returns><see langword="false"/> when the graphics states nest too deeply for the profile.</returns>
    public bool TryDraw(PdfContentWriter content, ImageResource image, Matrix3x2 transform, RectangleF source, float opacity, PdfResourceScope resources, CancellationToken ct)
    {
        if (!(source.Width > 0f && source.Height > 0f) || transform.GetDeterminant() == 0f)
        {
            return true;
        }

        HasJpegSource |= image.Format == ImageFormat.Jpeg;
        Size2I target = GetTargetSize(content, image, transform, source, out bool reduced);
        int number;
        using (MaterializedImage pixels = _materializer.Materialize(image, target, ct))
        {
            if (!_pixels.TryWriteImage(pixels.Pixels, pixels.Size, pixels.Stride, out number, out bool isNew))
            {
                return true;
            }

            if (isNew)
            {
                ImageCount++;
                DownsampledCount += reduced ? 1 : 0;
            }
        }

        bool translucent = opacity < 1f;
        if (translucent)
        {
            if (!content.TrySaveState())
            {
                return false;
            }

            long units = Math.Max(1L, (long)Math.Round(opacity * (double)GraphicsStateTracker.OpaqueAlphaUnits));
            content.SetExtGState(resources.Use(PdfResourceKind.ExtGState, _states.GetOpacityState(units, units)));
        }

        bool cropped = source != new RectangleF(0f, 0f, 1f, 1f);
        if (cropped && !content.TryPushClip(UnitSquare(transform), FillRule.NonZero))
        {
            return false;
        }

        var sourceToUnit = new Matrix3x2(1f / source.Width, 0f, 0f, 1f / source.Height, -source.X / source.Width, -source.Y / source.Height);
        if (!content.TryPushTransform(s_imageFlip * sourceToUnit * transform))
        {
            return false;
        }

        // Resource names are a few ASCII letters and digits (FR-PDF-031).
        Span<byte> name = stackalloc byte[32];
        content.WriteNameOperand(name[..Encoding.ASCII.GetBytes(resources.Use(PdfResourceKind.Image, number), name)]);
        content.WriteOperator("Do"u8);
        content.PopTransform();
        if (cropped)
        {
            content.PopClip();
        }

        if (translucent)
        {
            content.RestoreState();
        }

        return true;
    }

    /// <summary>Returns the outline of the unit square under a matrix.</summary>
    /// <param name="transform">The matrix.</param>
    /// <returns>The closed path.</returns>
    public static Path UnitSquare(Matrix3x2 transform)
    {
        return new PathBuilder()
            .MoveTo(Vector2.Transform(Vector2.Zero, transform))
            .LineTo(Vector2.Transform(Vector2.UnitX, transform))
            .LineTo(Vector2.Transform(Vector2.One, transform))
            .LineTo(Vector2.Transform(Vector2.UnitY, transform))
            .Close()
            .ToPath();
    }

    // The size that the pixels need: the size of the cropped source, or less when that is more than the resolution needs. Never more.
    private Size2I GetTargetSize(PdfContentWriter content, ImageResource image, Matrix3x2 transform, RectangleF source, out bool reduced)
    {
        double width = Math.Max(1, (double)image.PixelSize.Width * image.Crop.Width);
        double height = Math.Max(1, (double)image.PixelSize.Height * image.Crop.Height);
        double scale = 1;
        if (_resolution is { } resolution)
        {
            PdfMatrix placed = PdfMatrix.From(transform).Then(content.CurrentTransform);
            double perUnit = resolution * UserUnit / 72;
            double neededWidth = double.Hypot(placed.A, placed.B) * perUnit / source.Width;
            double neededHeight = double.Hypot(placed.C, placed.D) * perUnit / source.Height;
            if (width > neededWidth * Tolerance || height > neededHeight * Tolerance)
            {
                scale = Math.Min(1, Math.Max(neededWidth / width, neededHeight / height));
            }
        }

        reduced = scale < 1;
        return new Size2I(Round(width * scale), Round(height * scale));

        static int Round(double value)
        {
            return (int)Math.Clamp(Math.Ceiling(value - 1e-6), 1, int.MaxValue);
        }
    }
}
