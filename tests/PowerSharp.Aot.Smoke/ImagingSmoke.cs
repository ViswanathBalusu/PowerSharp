// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Smoke.Scenarios;

namespace PowerSharp.Aot.Smoke;

/// <summary>Images that the published app decodes, processes and encodes (T14.28.04, NFR-IMG-011).</summary>
internal static class ImagingSmoke
{
    // The mean difference of a channel that the lossy formats may have for the smooth picture of this class.
    private const double Tolerance = 6;

    public static bool Run(ISmokeHost host)
    {
        using RasterImage picture = Picture();
        (string Name, EncoderOptions Options)[] formats =
        [
            ("png", new PngEncoderOptions()),
            ("gif", new GifEncoderOptions()),
            ("bmp", new BmpEncoderOptions()),
            ("tiff", new TiffEncoderOptions()),
            ("webp", new WebPEncoderOptions()),
            ("lossy webp", new WebPEncoderOptions { Lossless = false }),
            ("jpeg", new JpegEncoderOptions(Quality: 90)),
            ("progressive jpeg", new JpegEncoderOptions(Quality: 90) { Progressive = true }),
        ];
        bool passed = true;
        foreach ((string name, EncoderOptions options) in formats)
        {
            using var file = new MemoryStream();
            picture.Encode(file, options);
            using var decoded = RasterImage.Decode(file.ToArray(), new DecodeOptions { PreferredFormat = PixelFormat.Rgb24 });
            using RasterImage half = Resampler.Resample(decoded, picture.Width / 2, picture.Height / 2, ResampleFilter.Lanczos3);
            double difference = Difference(picture, decoded);
            bool ok = decoded.Width == picture.Width && decoded.Height == picture.Height && half.Width == picture.Width / 2 && difference <= Tolerance;
            host.WriteLine(string.Create(CultureInfo.InvariantCulture, $"image {name}: {file.Length} bytes, {(ok ? "PASS" : "FAIL")}"));
            passed &= ok;
        }

        return passed;
    }

    private static RasterImage Picture()
    {
        var image = RasterImage.Create(160, 96, PixelFormat.Rgb24);
        for (int y = 0; y < image.Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < image.Width; x++)
            {
                row[x * 3] = (byte)(x * 255 / image.Width);
                row[(x * 3) + 1] = (byte)(y * 255 / image.Height);
                row[(x * 3) + 2] = 96;
            }
        }

        return image;
    }

    private static double Difference(RasterImage expected, RasterImage actual)
    {
        long sum = 0;
        for (int y = 0; y < expected.Height; y++)
        {
            ReadOnlySpan<byte> first = expected.GetRowSpan(y);
            ReadOnlySpan<byte> second = actual.GetRowSpan(y);
            for (int i = 0; i < expected.Width * 3; i++)
            {
                sum += Math.Abs(first[i] - second[i]);
            }
        }

        return (double)sum / (expected.Width * expected.Height * 3);
    }
}
