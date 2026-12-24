// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Imaging.Processing;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Processing;

/// <summary>Tests of the saliency estimate (T14.29.02, spec 14 section 6.4.4) and of the difference hash (T14.29.01, section 6.11.4).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-596")]
public sealed class SaliencyTests
{
    // A striped disc on a plain background: the subject.
    private static RasterImage Subject(int width, int height, double centerX, double centerY, double radius)
    {
        var image = RasterImage.Create(width, height, PixelFormat.Rgb24);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                double dx = x + 0.5 - (centerX * width);
                double dy = y + 0.5 - (centerY * height);
                bool inside = (dx * dx) + (dy * dy) < radius * radius;
                bool stripe = (int)(x * 16.0 / width) % 2 == 0;
                row[x * 3] = inside ? (byte)(stripe ? 230 : 20) : (byte)200;
                row[(x * 3) + 1] = inside ? (byte)(stripe ? 40 : 90) : (byte)205;
                row[(x * 3) + 2] = inside ? (byte)30 : (byte)210;
            }
        }

        return image;
    }

    [TestMethod]
    [Requirement("FR-IMG-120")]
    [DataRow(640, 400, 0.25, 0.3)]
    [DataRow(640, 400, 0.75, 0.7)]
    [DataRow(300, 900, 0.5, 0.2)]
    [DataRow(1200, 300, 0.8, 0.5)]
    [DataRow(90, 60, 0.3, 0.6)]
    public void EstimateSaliency_OffCentreSubject_IsNearTheSubject(int width, int height, double x, double y)
    {
        using RasterImage image = Subject(width, height, x, y, Math.Min(width, height) * 0.15);

        (double actualX, double actualY) = ImageProcessor.EstimateSaliency(image);

        // The bias pulls the point a little towards the centre.
        double side = Math.Max(width, height);
        Assert.AreEqual(x * width / side, actualX * width / side, 0.05, "x");
        Assert.AreEqual(y * height / side, actualY * height / side, 0.05, "y");
        Assert.AreEqual((actualX, actualY), ImageProcessor.EstimateSaliency(image));
    }

    [TestMethod]
    [Requirement("FR-IMG-120")]
    public void EstimateSaliency_MirroredImage_GivesTheMirroredPoint()
    {
        using RasterImage image = Subject(512, 256, 0.3, 0.4, 30);
        using RasterImage mirrored = ImageGeometry.FlipHorizontal(image);

        (double x, double y) = ImageProcessor.EstimateSaliency(image);
        (double mirroredX, double mirroredY) = ImageProcessor.EstimateSaliency(mirrored);

        Assert.AreEqual(x, 1 - mirroredX, 1e-9);
        Assert.AreEqual(y, mirroredY, 1e-9);
    }

    [TestMethod]
    [DataRow(1, 1)]
    [DataRow(500, 1)]
    [DataRow(64, 64)]
    public void EstimateSaliency_PlainImage_IsTheCentre(int width, int height)
    {
        using var image = RasterImage.Create(width, height, PixelFormat.Rgba32);

        Assert.AreEqual((0.5, 0.5), ImageProcessor.EstimateSaliency(image));
    }

    [TestMethod]
    [Requirement("FR-IMG-053")]
    public void ComputeDifferenceHash_BitsSayWhereTheNextPixelIsLighter()
    {
        // 9 by 8 fields of 4 by 4 pixels; the image gets lighter to the right in the rows where the field is set.
        using var image = RasterImage.Create(36, 32, PixelFormat.Gray8);
        ulong expected = 0;
        for (int y = 0; y < 32; y++)
        {
            int value = 128;
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < 9; x++)
            {
                row.Slice(x * 4, 4).Fill((byte)value);
                bool lighter = ((x * 5) + ((y / 4) * 3)) % 7 < 3;
                value += lighter ? 9 : -5;
                if (lighter && x < 8)
                {
                    expected |= 1UL << (((y / 4) * 8) + x);
                }
            }
        }

        Assert.AreEqual(expected, ImageProcessor.ComputeDifferenceHash(image));
    }

    [TestMethod]
    [Requirement("FR-IMG-053")]
    public void ComputeDifferenceHash_CopiesAreNearAndOtherImagesAreNot()
    {
        using RasterImage image = Subject(640, 480, 0.4, 0.4, 150);
        using RasterImage smaller = Resampler.Resample(image, 213, 160);
        using RasterImage other = Subject(640, 480, 0.7, 0.6, 90);
        using var output = new MemoryStream();
        smaller.Encode(output, new JpegEncoderOptions(40));
        using var compressed = RasterImage.Decode(output.ToArray());
        ulong hash = ImageProcessor.ComputeDifferenceHash(image);

        Assert.IsLessThanOrEqualTo(6, BitOperations.PopCount(hash ^ ImageProcessor.ComputeDifferenceHash(smaller)));
        Assert.IsLessThanOrEqualTo(6, BitOperations.PopCount(hash ^ ImageProcessor.ComputeDifferenceHash(compressed)));
        Assert.IsGreaterThan(6, BitOperations.PopCount(hash ^ ImageProcessor.ComputeDifferenceHash(other)));
    }
}
