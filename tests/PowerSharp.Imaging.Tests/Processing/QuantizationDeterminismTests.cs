// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.InteropServices;
using System.Security.Cryptography;
using PowerSharp.Imaging.Processing;
using PowerSharp.Imaging.Processing.Simd;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Processing;

/// <summary>
/// The determinism check of quantizing, dithering and thresholding (T14.13.05, FR-IMG-595, TR-IMG-021): the bytes of every method are hashed
/// at every forced <see cref="SimdLevel"/> and compared with one committed value. The tests run on every runtime identifier of the CI matrix,
/// so the same value is compared on each of them.
/// </summary>
/// <remarks>
/// The quantizers read their source as straight RGBA, which is the only step with vector kernels. So the source is premultiplied and is
/// converted at the forced level first; the quantizer then copies the rows. To renew a value after an intended change, take it from the
/// failure message.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-595")]
[Requirement("TR-IMG-021")]
public sealed class QuantizationDeterminismTests
{
    // Smooth gradients with a little noise and an alpha ramp, premultiplied.
    private static RasterImage CreateSource()
    {
        var image = RasterImage.Create(149, 83, PixelFormat.Rgba32Premultiplied);
        uint state = 595u;
        for (int y = 0; y < image.Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < image.Width; x++)
            {
                state = (state * 1103515245u) + 12345u;
                int alpha = Math.Min(255, 60 + (x * 2));
                int noise = (int)(state >> 28);
                row[x * 4] = (byte)(((x * 255 / 148) * alpha) / 255);
                row[(x * 4) + 1] = (byte)(((y * 255 / 82) * alpha) / 255);
                row[(x * 4) + 2] = (byte)((((x + y) & 127) + noise) * alpha / 255);
                row[(x * 4) + 3] = (byte)alpha;
            }
        }

        return image;
    }

    private static string Hash(RasterImage image, ReadOnlyMemory<byte> palette = default)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(palette.Span);
        for (int y = 0; y < image.Height; y++)
        {
            hash.AppendData(image.GetRowSpan(y));
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset())[..32];
    }

    [TestMethod]
    [DataRow(QuantizerKind.Wu, 256, DitherKind.None, -1, "6883f782be401142a3d095445e5a8ce0")]
    [DataRow(QuantizerKind.Wu, 256, DitherKind.FloydSteinberg, -1, "50e3450378d3bf52e923c4bd1c3b02cf")]
    [DataRow(QuantizerKind.Wu, 256, DitherKind.Bayer8x8, 128, "796a51a206e2c752dc0c99c0360b25d2")]
    [DataRow(QuantizerKind.Wu, 16, DitherKind.FloydSteinberg, 128, "8d6b8b42b99c93a0654bec40cf042550")]
    [DataRow(QuantizerKind.Fixed, 256, DitherKind.None, -1, "66e66b33aee70b0b66ff67296eb7841a")]
    [DataRow(QuantizerKind.Fixed, 256, DitherKind.FloydSteinberg, 128, "8597dcbec185a5d26afe7c80917ede29")]
    [DataRow(QuantizerKind.Fixed, 256, DitherKind.Bayer8x8, -1, "9efc10bd9f587a1ed67d646cc7086ab2")]
    public void Quantize_AtEveryLevel_HasTheCommittedHash(QuantizerKind quantizer, int colors, DitherKind dither, int threshold, string expected)
    {
        using RasterImage source = CreateSource();
        foreach (SimdLevel level in SimdLevels.All)
        {
            using RasterImage straight = PixelConverter.ConvertImage(source, PixelFormat.Rgba32, default, null, null, level);
            var options = new QuantizeOptions { Quantizer = quantizer, MaxColors = colors, Dither = dither, AlphaThreshold = threshold < 0 ? null : (byte)threshold };
            using IndexedImage result = ImageProcessor.Quantize(straight, options);
            Assert.AreEqual(expected, Hash(result.Indices, result.Palette), $"{level} on {RuntimeInformation.RuntimeIdentifier}");
        }
    }

    [TestMethod]
    [DataRow(BilevelMethod.FixedThreshold, "89c9ab04b54c790041dfc54f19889caa")]
    [DataRow(BilevelMethod.Otsu, "c48cdbcf281d31f959498fd577f83a00")]
    [DataRow(BilevelMethod.FloydSteinberg, "803674d8c2cfdde0d80719b4c147f8f5")]
    [DataRow(BilevelMethod.Bayer8x8, "c7c3b1606c2b5b649bd30c6527ac7cbd")]
    public void Threshold_AtEveryLevel_HasTheCommittedHash(BilevelMethod method, string expected)
    {
        using RasterImage source = CreateSource();
        foreach (SimdLevel level in SimdLevels.All)
        {
            using RasterImage result = ImageProcessor.ThresholdAt(source, new BilevelOptions { Method = method }, level, CancellationToken.None);
            Assert.AreEqual(expected, Hash(result), $"{level} on {RuntimeInformation.RuntimeIdentifier}");
        }
    }
}
