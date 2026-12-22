// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Metafiles;
using PowerSharp.Imaging.Processing;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Rendering.Images;

/// <summary>One of the dominant colours of an image.</summary>
/// <param name="Color">The sRGB colour; its alpha is that of the pixels of the colour.</param>
/// <param name="Fraction">The share of the visible pixels that the colour stands for, above 0 and at most 1.</param>
public sealed record DominantColor(Rgba32 Color, double Fraction);

/// <summary>The dominant colours of images (spec 14 FR-IMG-054).</summary>
public static class DominantColors
{
    private const int Side = 64;

    /// <summary>
    /// Gets the dominant colours of an image: the image is reduced to 64 by 64 pixels, whose colours are quantized with the method of Wu. Pixels that are more transparent
    /// than opaque do not count.
    /// </summary>
    /// <param name="image">The image.</param>
    /// <param name="count">The most colours, 1 to 256.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The colours, the one that covers most first; none for an image that is wholly transparent.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is outside 1 to 256.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.PowerSharpException">The image cannot be decoded.</exception>
    public static IReadOnlyList<DominantColor> GetDominantColors(this PresentationImage image, int count = 5, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, 256);
        using RasterImage pixels = Reduce(image, cancellationToken);
        var quantize = new QuantizeOptions { MaxColors = Math.Max(2, count), AlphaThreshold = 128 };
        using IndexedImage indexed = ImageProcessor.Quantize(pixels, quantize, cancellationToken);
        long[] covered = new long[indexed.PaletteCount];
        for (int y = 0; y < indexed.Indices.Height; y++)
        {
            foreach (byte index in indexed.Indices.GetRowSpan(y)[..indexed.Indices.Width])
            {
                covered[index]++;
            }
        }

        long visible = 0;
        var colors = new List<(int Index, long Pixels)>(covered.Length);
        for (int i = 0; i < covered.Length; i++)
        {
            if (covered[i] > 0 && indexed.GetColor(i).A > 0)
            {
                colors.Add((i, covered[i]));
                visible += covered[i];
            }
        }

        // The palette order breaks ties, so that the result does not depend on the sort.
        colors.Sort(static (a, b) => a.Pixels != b.Pixels ? b.Pixels.CompareTo(a.Pixels) : a.Index.CompareTo(b.Index));
        var result = new List<DominantColor>(Math.Min(count, colors.Count));
        for (int i = 0; i < colors.Count && i < count; i++)
        {
            result.Add(new DominantColor(indexed.GetColor(colors[i].Index), (double)colors[i].Pixels / visible));
        }

        return result;
    }

    private static RasterImage Reduce(PresentationImage image, CancellationToken cancellationToken)
    {
        ReadOnlyMemory<byte> data = image.ReadAllBytes();
        RasterImage source;
        switch (ImageSniffer.DetectFormat(data.Span))
        {
            case ImageFormat.Svg:
                source = SvgFallbackRenderer.Draw(data, Side, Side, fonts: null, cancellationToken);
                break;
            case ImageFormat.Emf or ImageFormat.Wmf:
                VectorImage vector = MetafileInterpreter.Interpret(data.Span, new MetafileOptions(), cancellationToken);
                source = new ManagedRasterBackend().Rasterize(vector.Content, new PixelSize(Side, Side), cancellationToken);
                break;
            default:
                source = RasterImage.Decode(data.Span, new DecodeOptions(), cancellationToken);
                break;
        }

        using (source)
        {
            return Resampler.Resample(source, Side, Side, ResampleFilter.Box);
        }
    }
}
