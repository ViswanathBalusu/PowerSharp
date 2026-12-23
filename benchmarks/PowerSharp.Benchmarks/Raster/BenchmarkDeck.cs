// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Benchmarks.Raster;

/// <summary>The deck of the throughput benchmark of NFR-RAS-007, built through the public model API (T25.16.05).</summary>
public static class BenchmarkDeck
{
    /// <summary>The shapes of every slide, the pictures among them (NFR-DLS-001).</summary>
    public const int ShapesPerSlide = 40;

    /// <summary>The pictures of every slide.</summary>
    public const int PicturesPerSlide = 2;

    /// <summary>The characters of text of every slide.</summary>
    public const int GlyphsPerSlide = 500;

    private const int TextShapes = 10;

    private static readonly PresetShape[] s_presets =
        [PresetShape.Rectangle, PresetShape.RoundRectangle, PresetShape.Ellipse, PresetShape.Triangle, PresetShape.RightArrow];

    /// <summary>Builds a deck.</summary>
    /// <param name="slideCount">The number of slides.</param>
    /// <param name="seed">The same seed gives the same deck.</param>
    /// <returns>The presentation; the caller disposes it.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="slideCount"/> is below 1.</exception>
    public static Presentation Create(int slideCount, int seed)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(slideCount, 1);
        var presentation = Presentation.Create();
        var random = new Random(seed);
        ImageReference[] pictures = [ presentation.Images.Add(Picture(random, 640, 360)).Reference, presentation.Images.Add(Picture(random, 400, 400)).Reference];
        while (presentation.Slides.Count < slideCount)
        {
            _ = presentation.Slides.Add(presentation.Layouts[0]);
        }

        foreach (Slide slide in presentation.Slides)
        {
            Fill(slide, random, pictures);
        }

        return presentation;
    }

    private static void Fill(Slide slide, Random random, ImageReference[] pictures)
    {
        slide.Shapes.Shapes.Clear();
        for (int i = 0; i < pictures.Length; i++)
        {
            _ = slide.Shapes.Shapes.AddPicture(pictures[i], Box(40 + (i * 480), 300, 400, 200));
        }

        for (int i = 0; i < ShapesPerSlide - PicturesPerSlide; i++)
        {
            string? text = i < TextShapes ? Words(random, GlyphsPerSlide / TextShapes) : null;
            Rect2D bounds = text is null
                ? Box(random.Next(0, 860), random.Next(0, 470), random.Next(30, 100), random.Next(20, 70))
                : Box(30 + ((i % 2) * 460), 20 + ((i / 2) * 55), 440, 50);
            _ = slide.Shapes.Shapes.AddAutoShape(s_presets[i % s_presets.Length], bounds, text);
        }
    }

    // Words of six letters and a space each, so that the glyphs without the spaces are exactly the given number.
    private static string Words(Random random, int glyphs)
    {
        var text = new StringBuilder();
        for (int i = 0; i < glyphs; i++)
        {
            if (i > 0 && i % 6 == 0)
            {
                _ = text.Append(' ');
            }

            _ = text.Append((char)('a' + random.Next(26)));
        }

        return text.ToString();
    }

    // A smooth picture with a little noise, which compresses like a photograph rather than like a flat fill.
    private static ReadOnlyMemory<byte> Picture(Random random, int width, int height)
    {
        using var image = RasterImage.Create(width, height, PixelFormat.Rgb24);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                row[x * 3] = (byte)((x * 255 / width) + random.Next(4));
                row[(x * 3) + 1] = (byte)((y * 251 / height) + random.Next(4));
                row[(x * 3) + 2] = (byte)(128 + random.Next(4));
            }
        }

        using var stream = new System.IO.MemoryStream();
        image.Encode(stream, new PngEncoderOptions());
        return stream.ToArray();
    }

    private static Rect2D Box(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height));
    }
}
