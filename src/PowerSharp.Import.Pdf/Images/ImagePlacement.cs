// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats;
using PowerSharp.Imaging;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Import.Pdf.Images;

/// <summary>Where a picture lies on the slide (spec 31 FR-IMP-164 and section 6.6.4). Lengths are in points of the slide, whose y axis points down.</summary>
/// <param name="X">The left edge before the rotation.</param>
/// <param name="Y">The top edge before the rotation.</param>
/// <param name="Width">The width before the rotation.</param>
/// <param name="Height">The height before the rotation.</param>
/// <param name="Rotation">The clockwise rotation around the center in degrees, from 0 up to but not including 360.</param>
/// <param name="FlipHorizontal">Whether the picture is mirrored left to right before the rotation.</param>
/// <param name="IsSheared">Whether the image has to be resampled into these bounds, because a picture cannot be sheared.</param>
/// <param name="Matrix">The matrix from the image, whose corners are (0, 0) at the top left and (1, 1), to the slide.</param>
internal readonly record struct ImagePlacement(
    double X, double Y, double Width, double Height, double Rotation, bool FlipHorizontal, bool IsSheared, PdfMatrix Matrix)
{
    // The cosine between the edges up to which the image counts as not sheared.
    private const double MaxShear = 0.001;

    // DrawingML counts angles in this part of a degree.
    private const double AngleUnits = 60_000;

    // The most pixels of a resampled image for each pixel of the image, which an almost flat image would exceed without end.
    private const int MaxGrowth = 4;

    /// <summary>Finds the placement of an image.</summary>
    /// <param name="unitToSlide">The matrix from the unit square, whose y axis points up as in PDF, to the slide.</param>
    /// <returns>The placement.</returns>
    public static ImagePlacement Create(in PdfMatrix unitToSlide)
    {
        PdfMatrix matrix = new PdfMatrix(1, 0, 0, -1, 0, 1) * unitToSlide;
        double width = DeterministicMath.Hypot(matrix.A, matrix.B);
        double height = DeterministicMath.Hypot(matrix.C, matrix.D);
        if (Math.Abs((matrix.A * matrix.C) + (matrix.B * matrix.D)) > MaxShear * width * height)
        {
            PdfRectangle bounds = matrix.TransformBounds(new PdfRectangle(0, 0, 1, 1));
            return new ImagePlacement(bounds.X0, bounds.Y0, bounds.Width, bounds.Height, 0, false, true, matrix);
        }

        bool flip = matrix.Determinant < 0;
        double units = Math.Round(DeterministicMath.Atan2(matrix.B, matrix.A) * 180 / Math.PI * AngleUnits) + (flip ? 180 * AngleUnits : 0);
        double rotation = ((units % (360 * AngleUnits)) + (360 * AngleUnits)) % (360 * AngleUnits) / AngleUnits;
        PdfPoint center = matrix.Transform(0.5, 0.5);
        return new ImagePlacement(center.X - (width / 2), center.Y - (height / 2), width, height, rotation, flip, false, matrix);
    }

    /// <summary>Draws a sheared image into its bounds, transparent around it.</summary>
    /// <param name="image">The image in <see cref="PixelFormat.Rgba32"/>.</param>
    /// <param name="maxPixels">The most pixels of the result.</param>
    /// <param name="guard">The guard of the import.</param>
    /// <returns>A new image that the caller disposes.</returns>
    public RasterImage Resample(RasterImage image, long maxPixels, LimitGuard guard)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(guard);
        (int width, int height) = SizeFor(image.Width, image.Height, maxPixels);
        var result = RasterImage.Create(width, height, PixelFormat.Rgba32);
        try
        {
            if (!Matrix.TryInvert(out PdfMatrix inverse))
            {
                return result;
            }

            for (int y = 0; y < height; y++)
            {
                guard.Tick();
                Span<byte> row = result.GetRowSpan(y);
                double slideY = Y + ((y + 0.5) * Height / height);
                for (int x = 0; x < width; x++)
                {
                    PdfPoint point = inverse.Transform(X + ((x + 0.5) * Width / width), slideY);
                    Interpolate(image, (point.X * image.Width) - 0.5, (point.Y * image.Height) - 0.5, row.Slice(4 * x, 4));
                }
            }

            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }

    // As many pixels as keep the density of the image, in the proportions of the bounds.
    private (int Width, int Height) SizeFor(int width, int height, long maxPixels)
    {
        double source = (double)width * height;
        double most = Math.Max(1, Math.Min(maxPixels, source * MaxGrowth));
        double pixels = Math.Min(most, source * (Width * Height) / Math.Abs(Matrix.Determinant));
        pixels = pixels >= 1 ? pixels : 1;
        double across = Math.Clamp(Math.Sqrt(pixels * Width / Height), 1, pixels);
        return ((int)across, (int)Math.Clamp(pixels / (int)across, 1, pixels));
    }

    // Bilinear, with colors weighted by their opacity. Outside of the image everything is transparent.
    private static void Interpolate(RasterImage image, double x, double y, Span<byte> target)
    {
        if (!(x > -1 && y > -1 && x < image.Width && y < image.Height))
        {
            target.Clear();
            return;
        }

        int left = (int)Math.Floor(x);
        int top = (int)Math.Floor(y);
        double red = 0;
        double green = 0;
        double blue = 0;
        double alpha = 0;
        for (int i = 0; i < 4; i++)
        {
            int column = left + (i & 1);
            int line = top + (i >> 1);
            if (column < 0 || line < 0 || column >= image.Width || line >= image.Height)
            {
                continue;
            }

            Span<byte> pixel = image.GetRowSpan(line).Slice(4 * column, 4);
            double weight = (1 - Math.Abs(x - column)) * (1 - Math.Abs(y - line)) * pixel[3];
            red += pixel[0] * weight;
            green += pixel[1] * weight;
            blue += pixel[2] * weight;
            alpha += weight;
        }

        if (alpha <= 0)
        {
            target.Clear();
            return;
        }

        target[0] = (byte)Math.Min(255, (red / alpha) + 0.5);
        target[1] = (byte)Math.Min(255, (green / alpha) + 0.5);
        target[2] = (byte)Math.Min(255, (blue / alpha) + 0.5);
        target[3] = (byte)Math.Min(255, alpha + 0.5);
    }
}
