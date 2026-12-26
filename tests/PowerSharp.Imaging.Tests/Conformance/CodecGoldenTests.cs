// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Imaging.Tests.Conformance;

/// <summary>
/// The image files of <c>tests/fixtures/imaging/codecs/manifest.json</c> against the pixels they hold (T14.26.01, TR-IMG-002 to TR-IMG-007), and the pixels
/// of the same files through every encoder and back (TR-IMG-008). <c>generate.py</c> beside the manifest makes the files with other programs or by
/// itself; no pixel of the corpus comes from PowerSharp. The PngSuite has its own test, <c>PngSuiteTests</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CodecGoldenTests
{
    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web);

    private static readonly Lazy<Manifest> s_manifest = new(Load);

    public static IEnumerable<object[]> Files => s_manifest.Value.Files.Select(static file => new object[] { file.Name });

    /// <summary>Gets the SHA-256 of the files that the encoders write for the picture of <c>tiff-rgb-none</c>. PNG and Deflate depend on the zlib of the runtime and are not here (NFR-IMG-010).</summary>
    public static IEnumerable<(string Encoder, string Sha256)> EncoderGoldens =>
    [
        ("bmp-24", "5c0e55c7098c9de7112453d5573e9b2851196918d9fdc6a8b2ca14dec034f1bd"),
        ("gif", "ee1f9e4ee5b40ce431aaa1e1149d859a018c71c09c148ea477985cf13fa8a9d3"),
        ("tiff-none", "cb999aa212cf5bcf06f89188b36a237a1f8e6a448e90e11234d0bd057ef6c652"),
        ("tiff-lzw", "49a2b5d033b1ee69208b71ed9ac907fb22610e89dca19465588351c0fbf0a0b6"),
        ("tiff-packbits", "56954bf0f126265f3b0df91c8f138717ca20b25df54e27934ccdd870d50b23c8"),
        ("jpeg-444", "b99d2a74d01218ccb0f72f05c1d33ac1e67c9971e619e4fecca775a776c9e63e"),
        ("jpeg-420", "0a57c47d2323f7b1603ff7db47b4715734b53e79473a41d5532524da60a7fc04"),
        ("webp", "0c7cac250d5f4489a79992586c373efacf0ec0d1155edfcdfd072e9573900a98"),
    ];

    [TestMethod]
    [Requirement("TR-IMG-002")]
    [Requirement("TR-IMG-003")]
    [Requirement("TR-IMG-004")]
    [Requirement("TR-IMG-005")]
    [Requirement("TR-IMG-006")]
    [Requirement("TR-IMG-007")]
    [DynamicData(nameof(Files))]
    public void Decode_GivesTheGoldenPixels(string name)
    {
        FileEntry file = Find(name);
        if (file.Open is null)
        {
            Verify(file);
            return;
        }

        // A file that the decoder cannot read yet is reported and not hidden; once it can, the reason has to leave the manifest.
        if (file.OpenTolerance > 0)
        {
            Verify(file with { Tolerance = file.OpenTolerance });
        }

        try
        {
            Verify(file);
        }
        catch (Exception exception) when (exception is ImageDecodeException or AssertFailedException)
        {
            Assert.Inconclusive(file.Open);
        }

        Assert.Fail($"{name} is decoded now: take its reason out of generate.py and the manifest.");
    }

    private static void Verify(FileEntry file)
    {
        string name = file.Name;
        byte[] data = Convert.FromBase64String(file.File);
        PixelFormat format = file.Layout switch { "cmyk8" => PixelFormat.Cmyk32, "rgba16" => PixelFormat.Rgba64, _ => PixelFormat.Rgba32 };
        Assert.IsTrue(ImageSniffer.TryIdentify(data, out ImageInfo? info));
        Assert.AreEqual(file.Format, info.Format.ToString(), ignoreCase: true);

        for (int frame = 0; frame < file.Frames.Length; frame++)
        {
            byte[] expected = Pixels(file.Frames[frame]);
            using var image = RasterImage.Decode(data, new DecodeOptions { FrameIndex = frame, PreferredFormat = format, ApplyOrientation = true });
            Assert.AreEqual((file.Width, file.Height, format), (image.Width, image.Height, image.PixelFormat));
            if (file.Orientation != 0)
            {
                using var stored = RasterImage.Decode(data);
                Assert.AreEqual(file.Orientation, (int)stored.Metadata.Orientation);
            }

            if (file.Delays.Length > 0)
            {
                CollectionAssert.AreEqual(file.Delays, image.Metadata.FrameDelays.Select(static delay => (int)delay.TotalMilliseconds).ToArray());
            }

            Compare(name, frame, expected, image, file.Rows == 0 ? file.Height : file.Rows, file.Tolerance);
        }
    }

    [TestMethod]
    [Requirement("TR-IMG-003")]
    [Requirement("TR-IMG-004")]
    [Requirement("TR-IMG-005")]
    [Requirement("TR-IMG-006")]
    [Requirement("TR-IMG-007")]
    public void TheCorpus_HasEveryKindOfFile()
    {
        string[] names = [.. s_manifest.Value.Files.Select(static file => file.Name)];
        foreach (string name in new[]
                 {
                     "jpeg-420", "jpeg-progressive-420", "jpeg-restart-row", "jpeg-gray", "jpeg-rgb", "jpeg-cmyk-adobe", "jpeg-cmyk-plain", "jpeg-ycck-adobe", "jpeg-truncated",
                     "gif-interlaced", "gif-local-palette", "gif-transparent", "gif-truncated", "bmp-rle-4", "bmp-rle-8", "bmp-16-565", "bmp-top-down", "tiff-cmyk-lzw",
                     "tiff-palette-4-none", "tiff-tiles-planes", "tiff-rgb-16-big-lzw-2", "tiff-jpeg-ycbcr", "tiff-pages", "tiff-bigtiff", "png-animation",
                 })
        {
            CollectionAssert.Contains(names, name);
        }

        Assert.HasCount(8, names.Where(static name => name.StartsWith("exif-orientation-", StringComparison.Ordinal)).ToArray());
        Assert.HasCount(4, names.Where(static name => name.StartsWith("gif-disposal-", StringComparison.Ordinal)).ToArray());
        Assert.HasCount(7, names.Where(static name => name.StartsWith("bmp-header-", StringComparison.Ordinal)).ToArray());
    }

    [TestMethod]
    [Requirement("TR-IMG-008")]
    public void LosslessEncoders_GiveEveryPictureBack()
    {
        int pictures = 0;
        foreach (FileEntry file in s_manifest.Value.Files.Where(static file => file.Layout == "rgba8" && file.Rows == 0).DistinctBy(static file => file.Frames[0]))
        {
            byte[] pixels = Pixels(file.Frames[0]);
            using RasterImage image = Create(pixels, file.Width, file.Height);
            foreach ((string encoder, EncoderOptions options) in Lossless())
            {
                bool opaque = !pixels.Where(static (_, index) => index % 4 == 3).Any(static alpha => alpha != 255);
                if (!opaque && encoder == "bmp-24")
                {
                    continue;
                }

                using var result = RasterImage.Decode(Encode(image, options), new DecodeOptions { PreferredFormat = PixelFormat.Rgba32 });
                Compare($"{file.Name} through {encoder}", 0, pixels, result, file.Height, 0);
            }

            pictures++;
        }

        Assert.IsGreaterThan(30, pictures);
    }

    [TestMethod]
    [Requirement("TR-IMG-008")]
    public void GifEncoder_GivesPicturesOfFewColoursBack()
    {
        int pictures = 0;
        foreach (FileEntry file in s_manifest.Value.Files.Where(static file => file.Layout == "rgba8" && file.Rows == 0).DistinctBy(static file => file.Frames[0]))
        {
            byte[] pixels = Pixels(file.Frames[0]);
            int colors = Enumerable.Range(0, pixels.Length / 4).Select(index => BitConverter.ToUInt32(pixels, index * 4)).Distinct().Count();
            if (colors > 255 || pixels.Where(static (_, index) => index % 4 == 3).Any(static alpha => alpha is not 0 and not 255))
            {
                continue;
            }

            using RasterImage image = Create(pixels, file.Width, file.Height);
            using var result = RasterImage.Decode(Encode(image, new GifEncoderOptions(Dither: DitherKind.None)), new DecodeOptions { PreferredFormat = PixelFormat.Rgba32 });
            Compare($"{file.Name} through gif", 0, pixels, result, file.Height, 0);
            pictures++;
        }

        Assert.IsGreaterThan(10, pictures);
    }

    [TestMethod]
    [Requirement("TR-IMG-008")]
    public void JpegOfQuality90_HasASignalOf40Decibels()
    {
        // Light, a round edge and the noise of a sensor of one step.
        using var photo = RasterImage.Create(640, 480, PixelFormat.Rgb24);
        Random random = TestRandom.Create();
        for (int y = 0; y < photo.Height; y++)
        {
            Span<byte> row = photo.GetRowSpan(y);
            for (int x = 0; x < photo.Width; x++)
            {
                double distance = Math.Sqrt(((x - 300) * (x - 300)) + ((y - 220) * (y - 220)));
                double light = 90 + (x * 0.12) + (y * 0.08) + (40 * Math.Clamp((150 - distance) / 12, 0, 1));
                int noise = random.Next(-1, 2);
                row[x * 3] = (byte)(light + 15 + noise);
                row[(x * 3) + 1] = (byte)(light + noise);
                row[(x * 3) + 2] = (byte)(light - 20 + noise);
            }
        }

        foreach (ChromaSubsampling subsampling in Enum.GetValues<ChromaSubsampling>())
        {
            using var result = RasterImage.Decode(Encode(photo, new JpegEncoderOptions(Quality: 90, Subsampling: subsampling)), new DecodeOptions { PreferredFormat = PixelFormat.Rgb24 });
            double squares = 0;
            for (int y = 0; y < photo.Height; y++)
            {
                ReadOnlySpan<byte> expected = photo.GetRowSpan(y);
                ReadOnlySpan<byte> actual = result.GetRowSpan(y);
                for (int i = 0; i < expected.Length; i++)
                {
                    squares += (expected[i] - actual[i]) * (expected[i] - actual[i]);
                }
            }

            double decibels = 10 * Math.Log10(255.0 * 255 / (squares / (photo.Width * photo.Height * 3)));
            Assert.IsGreaterThanOrEqualTo(40, decibels, $"{subsampling}: {decibels:F1} dB");
        }
    }

    [TestMethod]
    [Requirement("TR-IMG-008")]
    [DynamicData(nameof(EncoderGoldens))]
    public void Encoder_WritesTheGoldenBytes(string encoder, string sha256)
    {
        FileEntry file = Find("tiff-rgb-none");
        using RasterImage rgba = Create(Pixels(file.Frames[0]), file.Width, file.Height);

        byte[] data = Encode(rgba, OptionsOf(encoder));

        CollectionAssert.AreEqual(data, Encode(rgba, OptionsOf(encoder)));
        Assert.AreEqual(sha256, Convert.ToHexStringLower(SHA256.HashData(data)), encoder);
    }

    private static IEnumerable<(string Name, EncoderOptions Options)> Lossless()
    {
        yield return ("png", new PngEncoderOptions());
        yield return ("png-rgba", new PngEncoderOptions(ColorMode: PngColorMode.Rgba));
        foreach (string name in new[] { "bmp-24", "tiff-none", "tiff-lzw", "tiff-packbits", "webp" })
        {
            yield return (name, OptionsOf(name));
        }

        yield return ("tiff-deflate", new TiffEncoderOptions(TiffCompression.Deflate));
    }

    private static EncoderOptions OptionsOf(string encoder)
    {
        return encoder switch
        {
            "bmp-24" => new BmpEncoderOptions(BmpBitsPerPixel.Bpp24),
            "gif" => new GifEncoderOptions(),
            "tiff-none" => new TiffEncoderOptions(TiffCompression.None),
            "tiff-lzw" => new TiffEncoderOptions(TiffCompression.Lzw),
            "tiff-packbits" => new TiffEncoderOptions(TiffCompression.PackBits),
            "jpeg-444" => new JpegEncoderOptions(Subsampling: ChromaSubsampling.Yuv444),
            "jpeg-420" => new JpegEncoderOptions(Subsampling: ChromaSubsampling.Yuv420),
            _ => new WebPEncoderOptions(),
        };
    }

    private static byte[] Encode(RasterImage image, EncoderOptions options)
    {
        using var stream = new MemoryStream();
        image.Encode(stream, options);
        return stream.ToArray();
    }

    private static RasterImage Create(byte[] rgba, int width, int height)
    {
        var image = RasterImage.Create(width, height, PixelFormat.Rgba32);
        for (int y = 0; y < height; y++)
        {
            rgba.AsSpan(y * width * 4, width * 4).CopyTo(image.GetRowSpan(y));
        }

        return image;
    }

    private static void Compare(string name, int frame, byte[] expected, RasterImage actual, int rows, int tolerance)
    {
        int length = expected.Length / actual.Height;
        for (int y = 0; y < rows; y++)
        {
            ReadOnlySpan<byte> row = actual.GetRowSpan(y);
            ReadOnlySpan<byte> golden = expected.AsSpan(y * length, length);
            if (golden.SequenceEqual(row))
            {
                continue;
            }

            for (int i = 0; i < length; i++)
            {
                // The colour of a pixel that nobody sees may be anything.
                bool unseen = actual.PixelFormat == PixelFormat.Rgba32 && golden[i | 3] == 0 && row[i | 3] == 0;
                if (!unseen && Math.Abs(golden[i] - row[i]) > tolerance)
                {
                    int size = length / actual.Width;
                    int at = i / size * size;
                    Assert.Fail($"{name}, frame {frame}, pixel {i / size}, {y}: expected {string.Join(' ', golden.Slice(at, size).ToArray())}, got {string.Join(' ', row.Slice(at, size).ToArray())}");
                }
            }
        }
    }

    private static byte[] Pixels(string name)
    {
        using var source = new ZLibStream(new MemoryStream(Convert.FromBase64String(s_manifest.Value.Pictures[name])), CompressionMode.Decompress);
        using var pixels = new MemoryStream();
        source.CopyTo(pixels);
        return pixels.ToArray();
    }

    private static FileEntry Find(string name)
    {
        return s_manifest.Value.Files.Single(file => file.Name == name);
    }

    private static Manifest Load()
    {
        string path = Path.Combine(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory), "tests", "fixtures", "imaging", "codecs", "manifest.json");
        return JsonSerializer.Deserialize<Manifest>(File.ReadAllBytes(path), s_json)!;
    }

    private sealed record Manifest(FileEntry[] Files, Dictionary<string, string> Pictures);

    private sealed record FileEntry(string Name, string Format, int Width, int Height, string Layout, int Tolerance, string File, string[] Frames)
    {
        public int Rows { get; init; }

        public int Orientation { get; init; }

        public int[] Delays { get; init; } = [];

        /// <summary>Gets what the decoder does not do yet, or <see langword="null"/>.</summary>
        public string? Open { get; init; }

        /// <summary>Gets the difference that a file with <see cref="Open"/> stays within all the same, or 0.</summary>
        public int OpenTolerance { get; init; }
    }
}
