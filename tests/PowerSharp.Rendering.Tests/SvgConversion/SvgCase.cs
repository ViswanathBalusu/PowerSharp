// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering.Images;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.SvgConversion;
using PowerSharp.Rendering.Tests.Images.Compression;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Tests.SvgConversion;

/// <summary>Converts an image of 200 by 200 pixels onto a slide, one pixel of the image to 9,525 EMU, and compares pictures of the two.</summary>
internal sealed class SvgCase : IDisposable
{
    public const long Px = 9_525;
    public const int Side = 200;

    private readonly CompressionDeck _deck = new();

    public SvgCase(string body, SvgToShapesOptions? options = null)
    {
        Svg = SvgImage.FromText("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"200\" height=\"200\">" + body + "</svg>");
        var bounds = new Rect2D(new Length(0), new Length(0), new Length(Side * Px), new Length(Side * Px));
        Group = PowerSharp.Rendering.SvgConversion.SvgConversion.ToShapes(Svg, _deck.Slide.Shapes.Shapes, bounds, options);
    }

    public SvgImage Svg { get; }

    public GroupShape Group { get; }

    /// <summary>Gets every shape that is not a group, in paint order.</summary>
    public List<Shape> Leaves => [.. Walk(Group)];

    // The structural similarity of the gray pictures over white, the mean over windows of 8 by 8 pixels.
    public double Similarity()
    {
        using RasterImage expected = SvgFallbackRenderer.Draw(Svg.Data, Side, Side, null, default);
        SizeF size = new((float)(_deck.Presentation.SlideSize.Width.Emu / (double)Px), (float)(_deck.Presentation.SlideSize.Height.Emu / (double)Px));
        using RenderedImage slide = _deck.Slide.RenderToImage(new RasterOptions { Width = (int)size.Width, Height = (int)size.Height, Backend = RasterBackendKind.Managed });
        return Similarity(expected, slide.Pixels, Side, Side);
    }

    // The same for the upper left part of two pictures.
    public static double Similarity(RasterImage first, RasterImage second, int width, int height)
    {
        double[] expected = Gray(first, width, height);
        double[] actual = Gray(second, width, height);
        const double C1 = 6.5025;
        const double C2 = 58.5225;
        double sum = 0;
        int windows = 0;
        for (int top = 0; top + 8 <= height; top += 8)
        {
            for (int left = 0; left + 8 <= width; left += 8)
            {
                double a = 0;
                double b = 0;
                double aa = 0;
                double bb = 0;
                double ab = 0;
                for (int y = top; y < top + 8; y++)
                {
                    for (int x = left; x < left + 8; x++)
                    {
                        double p = expected[(y * width) + x];
                        double q = actual[(y * width) + x];
                        (a, b, aa, bb, ab) = (a + p, b + q, aa + (p * p), bb + (q * q), ab + (p * q));
                    }
                }

                (a, b) = (a / 64, b / 64);
                double va = (aa / 64) - (a * a);
                double vb = (bb / 64) - (b * b);
                double cov = (ab / 64) - (a * b);
                sum += ((2 * a * b) + C1) * ((2 * cov) + C2) / (((a * a) + (b * b) + C1) * (va + vb + C2));
                windows++;
            }
        }

        return sum / windows;
    }

    public void Dispose()
    {
        _deck.Dispose();
    }

    public static IEnumerable<Shape> Walk(GroupShape group)
    {
        return group.Shapes.SelectMany(static shape => shape is GroupShape nested ? Walk(nested) : [shape]);
    }

    private static double[] Gray(RasterImage image, int width, int height)
    {
        using RasterImage straight = PixelConverter.Convert(image, PixelFormat.Rgba32);
        double[] result = new double[width * height];
        for (int y = 0; y < height; y++)
        {
            ReadOnlySpan<byte> row = straight.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                ReadOnlySpan<byte> p = row.Slice(x * 4, 4);
                double alpha = p[3] / 255.0;
                double gray = (0.299 * p[0]) + (0.587 * p[1]) + (0.114 * p[2]);
                result[(y * width) + x] = (gray * alpha) + (255 * (1 - alpha));
            }
        }

        return result;
    }
}
