// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Formats;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Imaging;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Images;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Import.Pdf.Conversion.Picture;

/// <summary>A drawn page.</summary>
/// <param name="Data">The PNG or JPEG file.</param>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
/// <param name="Dpi">The resolution it was drawn at.</param>
internal sealed record PagePicture(ReadOnlyMemory<byte> Data, int Width, int Height, double Dpi);

/// <summary>Draws marks with the rasterizer of the import (spec 31 section 7).</summary>
/// <param name="rasterizer">The rasterizer. It must read images from the blob store of <paramref name="images"/>.</param>
/// <param name="images">The images of the document.</param>
/// <param name="guard">Receives diagnostics and cancels.</param>
/// <param name="options">The options.</param>
internal sealed class PageRenderer(IRasterIslandRenderer rasterizer, ImageStore images, LimitGuard guard, PagePictureOptions options)
{
    private const double PointsPerInch = 72;

    // The longest side that JPEG can have.
    private const int MaxSide = 65_500;

    /// <summary>Draws a page on white.</summary>
    /// <param name="marks">The marks.</param>
    /// <param name="toSlide">The matrix from the page to the slide in points.</param>
    /// <param name="bounds">The page on the slide.</param>
    /// <returns>The picture.</returns>
    public PagePicture Render(IReadOnlyList<PageMark> marks, in PdfMatrix toSlide, in PdfRectangle bounds)
    {
        (RasterIsland drawn, (int Width, int Height) size, double dpi) = Draw(marks, toSlide, bounds, options, new ColorF(1, 1, 1, 1));
        using RasterIsland island = drawn;
        using RasterImage image = ToOpaque(island, size);
        EncoderOptions encoder = options.Format == PagePictureFormat.Jpeg
            ? new JpegEncoderOptions(options.JpegQuality, Dpi: dpi)
            : new PngEncoderOptions(PngColorMode.Rgb, Dpi: dpi);
        return new PagePicture(Encode(image, encoder), image.Width, image.Height, dpi);
    }

    /// <summary>Draws marks alone in a rectangle that is not cropped, on a transparent background.</summary>
    /// <param name="marks">The marks.</param>
    /// <param name="toSlide">The matrix from the page to the slide in points.</param>
    /// <param name="area">The rectangle on the slide; it is not empty.</param>
    /// <param name="leastDpi">The resolution when that of the options is lower.</param>
    /// <returns>The picture.</returns>
    public PagePicture RenderArea(IReadOnlyList<PageMark> marks, in PdfMatrix toSlide, in PdfRectangle area, double leastDpi)
    {
        (RasterIsland drawn, (int Width, int Height) size, double dpi) = Draw(marks, toSlide, area, options with { Dpi = Math.Max(options.Dpi, (int)Math.Ceiling(leastDpi)) }, null);
        using RasterIsland island = drawn;
        using RasterImage image = ToStraight(island, (0, 0, size.Width, size.Height));
        return new PagePicture(Encode(image, new PngEncoderOptions(PngColorMode.Rgba, Dpi: dpi)), image.Width, image.Height, dpi);
    }

    /// <summary>Draws marks alone on a transparent background, cropped to what they show.</summary>
    /// <param name="marks">The marks.</param>
    /// <param name="toSlide">The matrix from the page to the slide in points.</param>
    /// <param name="slide">The size of the slide; nothing outside of it is drawn.</param>
    /// <returns>A PNG file with alpha and its place on the slide, or <see langword="null"/> when the marks show nothing.</returns>
    public (PagePicture Picture, PdfRectangle Bounds)? RenderCropped(IReadOnlyList<PageMark> marks, in PdfMatrix toSlide, SizeF slide)
    {
        DisplayList list = new DisplayListAdapter(images, guard).Convert(marks, toSlide, slide, options.Dpi);
        PdfRectangle bounds = GetBounds(list).Intersect(new PdfRectangle(0, 0, slide.Width, slide.Height));
        if (bounds.IsEmpty)
        {
            return null;
        }

        double dpi = GetSize(bounds.Width, bounds.Height, options).Dpi;
        using RasterIsland island = rasterizer.Render(
            IslandRequest.ForCommandRange(
                list, 0, list.CommandCount, new RectangleF((float)bounds.X0, (float)bounds.Y0, (float)bounds.Width, (float)bounds.Height), (float)dpi),
            guard.CancellationToken);
        if (FindVisible(island) is not { } visible)
        {
            return null;
        }

        using RasterImage image = ToStraight(island, visible);
        double unit = PointsPerInch / island.Dpi;
        double x = island.Placement.X + (visible.X * unit);
        double y = island.Placement.Y + (visible.Y * unit);
        return (
            new PagePicture(Encode(image, new PngEncoderOptions(PngColorMode.Rgba, Dpi: dpi)), image.Width, image.Height, dpi),
            new PdfRectangle(x, y, x + (visible.Width * unit), y + (visible.Height * unit)));
    }

    /// <summary>Calculates the size of a picture (RR-IMP-002).</summary>
    /// <param name="width">The width on the slide in points.</param>
    /// <param name="height">The height on the slide in points.</param>
    /// <param name="options">The options.</param>
    /// <returns>The size in pixels and the resolution, which is lower than that of the options when the picture would have too many pixels.</returns>
    public static (int Width, int Height, double Dpi) GetSize(double width, double height, PagePictureOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        double w = Math.Max(1, Math.Round(width * options.Dpi / PointsPerInch));
        double h = Math.Max(1, Math.Round(height * options.Dpi / PointsPerInch));
        double scale = Math.Min(1, Math.Min(Math.Sqrt(options.MaxPixels / (w * h)), MaxSide / Math.Max(w, h)));
        return scale < 1
            ? ((int)Math.Max(1, Math.Floor(w * scale)), (int)Math.Max(1, Math.Floor(h * scale)), Math.Max(1, options.Dpi * scale))
            : ((int)w, (int)h, options.Dpi);
    }

    private static PdfRectangle GetBounds(DisplayList list)
    {
        double x0 = double.PositiveInfinity;
        double y0 = double.PositiveInfinity;
        double x1 = double.NegativeInfinity;
        double y1 = double.NegativeInfinity;
        foreach (RectangleF command in list.CommandBounds)
        {
            if (command.Width > 0 && command.Height > 0)
            {
                x0 = Math.Min(x0, command.Left);
                y0 = Math.Min(y0, command.Top);
                x1 = Math.Max(x1, command.Right);
                y1 = Math.Max(y1, command.Bottom);
            }
        }

        return x0 < x1 ? new PdfRectangle(x0, y0, x1, y1) : default;
    }

    private static (int X, int Y, int Width, int Height)? FindVisible(RasterIsland island)
    {
        int width = island.PixelSize.Width;
        int height = island.PixelSize.Height;
        (int left, int top, int right, int bottom) = (width, height, -1, -1);
        for (int y = 0; y < height; y++)
        {
            ReadOnlySpan<byte> row = island.Image.Pixels.Slice(y * island.Image.Stride, width * 4);
            for (int x = 0; x < width; x++)
            {
                if (row[(4 * x) + 3] != 0)
                {
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = y;
                }
            }
        }

        return right < 0 ? null : (left, top, right - left + 1, bottom - top + 1);
    }

    // The pixels are premultiplied, so what is missing to an opaque pixel is white.
    private static RasterImage ToOpaque(RasterIsland island, (int Width, int Height) size)
    {
        var image = RasterImage.Create(size.Width, size.Height, PixelFormat.Rgb24);
        for (int y = 0; y < image.Height; y++)
        {
            ReadOnlySpan<byte> source = island.Image.Pixels.Slice(y * island.Image.Stride, image.Width * 4);
            Span<byte> target = image.GetRowSpan(y);
            for (int x = 0; x < image.Width; x++)
            {
                int white = 255 - source[(4 * x) + 3];
                for (int channel = 0; channel < 3; channel++)
                {
                    target[(3 * x) + channel] = (byte)Math.Min(255, source[(4 * x) + channel] + white);
                }
            }
        }

        return image;
    }

    private static RasterImage ToStraight(RasterIsland island, (int X, int Y, int Width, int Height) part)
    {
        var image = RasterImage.Create(part.Width, part.Height, PixelFormat.Rgba32);
        for (int y = 0; y < part.Height; y++)
        {
            ReadOnlySpan<byte> source = island.Image.Pixels.Slice(((part.Y + y) * island.Image.Stride) + (4 * part.X), part.Width * 4);
            Span<byte> target = image.GetRowSpan(y);
            for (int x = 0; x < part.Width; x++)
            {
                int alpha = source[(4 * x) + 3];
                for (int channel = 0; channel < 3; channel++)
                {
                    target[(4 * x) + channel] = alpha == 0 ? (byte)0 : (byte)Math.Min(255, ((source[(4 * x) + channel] * 255) + (alpha / 2)) / alpha);
                }

                target[(4 * x) + 3] = (byte)alpha;
            }
        }

        return image;
    }

    private (RasterIsland Island, (int Width, int Height) Size, double Dpi) Draw(
        IReadOnlyList<PageMark> marks, in PdfMatrix toSlide, in PdfRectangle bounds, PagePictureOptions size, ColorF? background)
    {
        (int width, int height, double dpi) = GetSize(bounds.Width, bounds.Height, size);
        double unit = PointsPerInch / dpi;
        var area = new SizeF((float)(width * unit), (float)(height * unit));

        // The content is stretched by less than a pixel so that it fills the picture.
        PdfMatrix toList = toSlide * new PdfMatrix(1, 0, 0, 1, -bounds.X0, -bounds.Y0)
            * new PdfMatrix(width * unit / bounds.Width, 0, 0, height * unit / bounds.Height, 0, 0);
        DisplayList list = new DisplayListAdapter(images, guard).Convert(marks, toList, area, dpi, background);
        RasterIsland island = rasterizer.Render(IslandRequest.ForPage(list, new RectangleF(0, 0, area.Width, area.Height), (float)dpi), guard.CancellationToken);

        // The points of the area are rounded, so the rasterizer can add a row or a column in which nothing is drawn.
        return (island, (Math.Min(width, island.PixelSize.Width), Math.Min(height, island.PixelSize.Height)), dpi);
    }

    private ReadOnlyMemory<byte> Encode(RasterImage image, EncoderOptions encoder)
    {
        using var stream = new MemoryStream();
        image.Encode(stream, encoder, guard.CancellationToken);
        return stream.ToArray();
    }
}
