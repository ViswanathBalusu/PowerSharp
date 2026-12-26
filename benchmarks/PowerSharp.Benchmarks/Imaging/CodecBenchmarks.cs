// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Tests.Codecs.Jpeg;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Benchmarks.Imaging;

/// <summary>Decoding and encoding of PNG and JPEG at 1920 × 1080 and 12 megapixels (T14.28.01, NFR-IMG-001 to NFR-IMG-004), the memory of a decode (NFR-IMG-007, NFR-IMG-014) and the identification of a file (NFR-IMG-008).</summary>
/// <remarks>
/// The JPEG pictures are like a photo: soft light, edges and a little noise in every pixel. The PNG pictures are like a picture of a screen: plain areas, a gradient, a photo of a
/// quarter of the size. Every picture is computed, so all machines measure the same bytes.
/// </remarks>
public static class CodecBenchmarks
{
    /// <summary>The bytes that a decode may hold besides its result (NFR-IMG-007).</summary>
    public const int WorkingBytes = 2 * 1024 * 1024;

    /// <summary>The bytes of managed objects that a decode may allocate (NFR-IMG-014).</summary>
    public const int ObjectBytes = 32 * 1024;

    /// <summary>The calls of <see cref="Identify"/> that one measurement makes.</summary>
    public const int IdentifyCalls = 1000;

    /// <summary>Makes a photo without a photographer.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>The picture, <see cref="PixelFormat.Rgb24"/>; the caller disposes it.</returns>
    public static RasterImage CreatePhoto(int width, int height)
    {
        var image = RasterImage.Create(width, height, PixelFormat.Rgb24);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                int light = Light(x, y, width, height);
                row[x * 3] = Sample(light + 20 + ((y * 40) / height));
                row[(x * 3) + 1] = Sample(light + ((x * 24) / width));
                row[(x * 3) + 2] = Sample(light + 50 - ((y * 60) / height));
            }
        }

        return image;
    }

    /// <summary>Makes a picture of a screen: a title bar, a gradient, lines of "text" and a photo.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>The picture, <see cref="PixelFormat.Rgba32"/>; the caller disposes it.</returns>
    public static RasterImage CreateScreen(int width, int height)
    {
        var image = RasterImage.Create(width, height, PixelFormat.Rgba32);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                (int red, int green, int blue) = (250, 250, 252);
                if (y < height / 10)
                {
                    (red, green, blue) = (20 + ((x * 80) / width), 60 + ((x * 60) / width), 140);
                }
                else if (x > width / 2 && y > height / 2)
                {
                    int light = Light(x, y, width, height);
                    (red, green, blue) = (light + 20, light, light + 10);
                }
                else if (y % 24 is > 6 and < 18 && x % 400 < 300 && Hash(x / 3, y / 3) % 5 < 2)
                {
                    (red, green, blue) = (40, 40, 48);
                }

                row[x * 4] = Sample(red);
                row[(x * 4) + 1] = Sample(green);
                row[(x * 4) + 2] = Sample(blue);
                row[(x * 4) + 3] = 255;
            }
        }

        return image;
    }

    /// <summary>Encodes a picture.</summary>
    /// <param name="image">The picture.</param>
    /// <param name="options">The options of the encoder.</param>
    /// <returns>The file.</returns>
    public static byte[] Encode(RasterImage image, EncoderOptions options)
    {
        ArgumentNullException.ThrowIfNull(image);
        using var stream = new MemoryStream();
        image.Encode(stream, options);
        return stream.ToArray();
    }

    /// <summary>Encodes the same coefficients as a baseline and as a progressive JPEG file with 4:2:0 subsampling.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>Both files.</returns>
    public static (byte[] Baseline, byte[] Progressive) CreateJpegTwins(int width, int height)
    {
        TestComponent[] components =
        [
            new(1, 2, 2, 0, 0, 0, (x, y) => Sample(Light(x, y, width, height))),
            new(2, 1, 1, 0, 0, 0, (x, _) => 118 + ((x * 20) / width)),
            new(3, 1, 1, 0, 0, 0, (_, y) => 138 - ((y * 20) / height)),
        ];
        var source = new TestBaselineEncoder { Width = width, Height = height, Components = components };
        TestEncodedImage baseline = source.Encode();
        var encoder = new TestProgressiveEncoder { Source = source, Image = baseline, Script = TestProgressiveEncoder.StandardScript(3) };
        return (baseline.Bytes, encoder.Encode().Bytes);
    }

    /// <summary>Decodes a file and gives the pixels back.</summary>
    /// <param name="data">The file.</param>
    public static void Decode(byte[] data)
    {
        RasterImage.Decode(data).Dispose();
    }

    /// <summary>Encodes a picture into nothing.</summary>
    /// <param name="image">The picture.</param>
    /// <param name="options">The options of the encoder.</param>
    public static void EncodeToNull(RasterImage image, EncoderOptions options)
    {
        ArgumentNullException.ThrowIfNull(image);
        image.Encode(Stream.Null, options);
    }

    /// <summary>Reads the kind and the size of a file <see cref="IdentifyCalls"/> times.</summary>
    /// <param name="data">The file.</param>
    /// <exception cref="InvalidOperationException">The file was not recognized.</exception>
    public static void Identify(byte[] data)
    {
        for (int i = 0; i < IdentifyCalls; i++)
        {
            if (!ImageSniffer.TryIdentify(data, out _))
            {
                throw new InvalidOperationException("The file was not recognized.");
            }
        }
    }

    /// <summary>Times everything and compares it with the budgets of spec 14 section 8.</summary>
    /// <param name="runs">The timed runs of each benchmark, of which the fastest counts; one more goes before them.</param>
    /// <param name="scale">Divides both sides of every picture, for a quick check that all of it works.</param>
    /// <returns>The results.</returns>
    public static IReadOnlyList<BudgetResult> Measure(int runs = 20, int scale = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(runs, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(scale, 1);
        var results = new List<BudgetResult>();
        (int width, int height) = (1920 / scale, 1080 / scale);
        (int wide, int high) = (4000 / scale, 3000 / scale);
        var jpeg = new JpegEncoderOptions(Quality: 90, Subsampling: ChromaSubsampling.Yuv420);
        var png = new PngEncoderOptions(ColorMode: PngColorMode.Rgba);

        using (RasterImage screen = CreateScreen(width, height))
        {
            byte[] file = Encode(screen, png);
            results.Add(Time("NFR-IMG-001 PNG decode, 1920 x 1080 RGBA", runs, () => Decode(file), 12, ObjectBytes));
            results.Add(Time("NFR-IMG-004 PNG encode, 1920 x 1080 RGBA, Optimal", runs, () => EncodeToNull(screen, png), 80));
            PngEncoderOptions fastest = png with { Level = CompressionLevel.Fastest };
            results.Add(Time("NFR-IMG-004 PNG encode, 1920 x 1080 RGBA, Fastest", runs, () => EncodeToNull(screen, fastest), 25));
            (double milliseconds, long bytes) = BudgetResult.Best(runs, () => file, Identify);
            results.Add(new BudgetResult($"NFR-IMG-008 TryIdentify, {IdentifyCalls} calls", milliseconds, bytes, 0.02 * IdentifyCalls, 0));
        }

        using (RasterImage photo = CreatePhoto(width, height))
        {
            byte[] file = Encode(photo, jpeg);
            results.Add(Time("NFR-IMG-002 JPEG decode, 1920 x 1080 4:2:0 baseline", runs, () => Decode(file), 15, ObjectBytes));
            results.Add(Time("NFR-IMG-003 JPEG encode, 1920 x 1080 4:2:0, quality 90", runs, () => EncodeToNull(photo, jpeg), 20));
        }

        (byte[] baseline, byte[] progressive) = CreateJpegTwins(width, height);
        (double once, _) = BudgetResult.Best(runs, () => baseline, Decode);
        results.Add(Time(FormattableString.Invariant($"NFR-IMG-002 JPEG decode, 1920 x 1080 4:2:0 progressive (baseline {once:0.000} ms)"), runs, () => Decode(progressive), 2 * once, ObjectBytes));

        // Buffers above 16 MiB are not kept for the next image, so what the thread allocates for a picture of 12 megapixels has its pixels in it and is not less than the peak.
        long pixels = 3L * wide * high;
        long budget = scale == 1 ? WorkingBytes : 0;
        using (RasterImage photo = CreatePhoto(wide, high))
        {
            byte[] file = Encode(photo, jpeg);
            results.Add(Time("NFR-IMG-002 JPEG decode, 12 megapixels 4:2:0 baseline", runs, () => Decode(file), 90));
            foreach ((string name, EncoderOptions options, int bytesPerPixel) in Formats())
            {
                byte[] data = Encode(photo, options);
                results.Add(Time($"NFR-IMG-007 memory of a decode, 12 megapixels, {name}", 1, () => Decode(data), 0, budget == 0 ? 0 : budget + (pixels / 3 * bytesPerPixel)));
            }
        }

        return results;
    }

    private static IEnumerable<(string Name, EncoderOptions Options, int BytesPerPixel)> Formats()
    {
        yield return ("PNG", new PngEncoderOptions(ColorMode: PngColorMode.Rgb), 3);
        yield return ("BMP", new BmpEncoderOptions(), 3);
        yield return ("TIFF in strips", new TiffEncoderOptions(), 3);
        yield return ("GIF", new GifEncoderOptions(Dither: DitherKind.None), 4);
    }

    private static BudgetResult Time(string name, int runs, Action action, double milliseconds, long bytes = 0)
    {
        (double best, long allocated) = BudgetResult.Best(runs, static () => 0, _ => action());
        return new BudgetResult(name, best, allocated, milliseconds, bytes);
    }

    private static int Light(int x, int y, int width, int height)
    {
        int light = 60 + ((x * 90) / width) + ((y * 30) / height);
        int across = x - (width / 3);
        int down = y - (height / 2);
        if ((across * across) + (down * down) < height * height / 9)
        {
            light += 50;
        }

        return light + (int)(Hash(x, y) % 7) - 3;
    }

    private static uint Hash(int x, int y)
    {
        uint value = ((uint)x * 0x9E37_79B1) ^ ((uint)y * 0x85EB_CA77);
        value ^= value >> 15;
        value *= 0xC2B2_AE3D;
        return value ^ (value >> 13);
    }

    private static byte Sample(int value)
    {
        return (byte)Math.Clamp(value, 0, 255);
    }
}
