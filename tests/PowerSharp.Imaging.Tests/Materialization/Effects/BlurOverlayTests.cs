// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Resources;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Materialization.Effects;

/// <summary>T14.15.05: blur against a Gaussian summed in double precision, and fill overlay against hand-worked blends.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-633")]
public sealed class BlurOverlayTests
{
    [TestMethod]
    [DataRow(2f, false)]
    [DataRow(4f, false)]
    [DataRow(4f, true)]
    [DataRow(3f, true)]
    public void Blur_IsAGaussianOfHalfTheRadiusOnPremultipliedValues(float radius, bool grow)
    {
        const int Size = 17;
        using RasterImage source = MaterializerPipelineTests.Noise(Size, Size);
        byte[] original = Copy(source);
        EffectContext context = EffectContext.None with { BlurPixelsPerPoint = 1f };
        var copy = RasterImage.Create(Size, Size, PixelFormat.Rgba32);
        for (int y = 0; y < Size; y++)
        {
            source.GetRowSpan(y).CopyTo(copy.GetRowSpan(y));
        }

        using RasterImage result = ImageEffectKernels.Apply([new BlurImageEffect(radius, grow)], copy, context, CancellationToken.None);

        int margin = grow ? (int)Math.Ceiling(radius) : 0;
        Assert.AreEqual(Size + (2 * margin), result.Width);
        Assert.AreEqual(Size + (2 * margin), result.Height);
        double sigma = radius / 2.0;
        int reach = (int)Math.Ceiling(6 * sigma);
        double[] weights = new double[(2 * reach) + 1];
        double sum = 0;
        for (int i = -reach; i <= reach; i++)
        {
            weights[i + reach] = Math.Exp(-(i * i) / (2 * sigma * sigma));
            sum += weights[i + reach];
        }

        for (int y = 0; y < result.Height; y++)
        {
            for (int x = 0; x < result.Width; x++)
            {
                double[] total = new double[4];
                for (int dy = -reach; dy <= reach; dy++)
                {
                    for (int dx = -reach; dx <= reach; dx++)
                    {
                        int sx = x - margin + dx;
                        int sy = y - margin + dy;
                        if (!grow)
                        {
                            sx = Math.Clamp(sx, 0, Size - 1);
                            sy = Math.Clamp(sy, 0, Size - 1);
                        }
                        else if (sx < 0 || sy < 0 || sx >= Size || sy >= Size)
                        {
                            continue;
                        }

                        double weight = weights[dx + reach] * weights[dy + reach] / (sum * sum);
                        int at = ((sy * Size) + sx) * 4;
                        double alpha = original[at + 3] / 255.0;
                        for (int c = 0; c < 3; c++)
                        {
                            total[c] += weight * alpha * original[at + c] / 255.0;
                        }

                        total[3] += weight * alpha;
                    }
                }

                ReadOnlySpan<byte> pixel = result.GetRowSpan(y).Slice(x * 4, 4);

                // Premultiplied values are compared; the kernel is cut at 3 sigma and the result rounded through straight alpha.
                for (int c = 0; c < 3; c++)
                {
                    Assert.IsLessThanOrEqualTo(1.5, Math.Abs((pixel[c] * pixel[3] / 255.0) - (total[c] * 255)), $"{x},{y},{c}");
                }

                Assert.IsLessThanOrEqualTo(1.5, Math.Abs(pixel[3] - (total[3] * 255)), $"{x},{y} alpha");
            }
        }
    }

    [TestMethod]
    public void Blur_IsLeftOutWithoutAScale()
    {
        using RasterImage source = MaterializerPipelineTests.Noise(5, 5);
        byte[] original = Copy(source);
        using RasterImage result = ImageEffectKernels.Apply([new BlurImageEffect(3f)], source, EffectContext.None, CancellationToken.None);
        CollectionAssert.AreEqual(original, Copy(result));
    }

    [TestMethod]
    [DataRow(BlendMode.Normal, 255, 0, 0, 255, 255, 0, 0)]
    [DataRow(BlendMode.Multiply, 100, 200, 50, 255, 78, 78, 10)]
    [DataRow(BlendMode.Screen, 100, 200, 50, 255, 222, 222, 90)]
    [DataRow(BlendMode.Darken, 100, 200, 50, 255, 100, 100, 50)]
    [DataRow(BlendMode.Lighten, 100, 200, 50, 255, 200, 200, 50)]
    public void FillOverlay_BlendsThePaint_AndOnlyTheShadingStaysInsideTheAlpha(BlendMode mode, int r, int g, int b, int a, int red, int green, int blue)
    {
        // The image is (200, 100, 50) with alpha 128 and, in the second pixel, alpha 0. The mode Normal is the shading of a path and stays inside the
        // alpha; the modes of a:fillOverlay paint over the picture, as PowerPoint does, so there the alpha becomes that of the opaque paint.
        var image = RasterImage.Create(2, 1, PixelFormat.Rgba32);
        ((Span<byte>)[200, 100, 50, 128, 200, 100, 50, 0]).CopyTo(image.GetRowSpan(0));
        EffectContext context = EffectContext.None with { OverlayPaint = (_, size) => Solid(size, (byte)r, (byte)g, (byte)b, (byte)a) };

        using RasterImage result = ImageEffectKernels.Apply([new FillOverlayImageEffect(new PaintId(0), mode)], image, context, CancellationToken.None);

        // An opaque paint over colour B(cb, cs) mixed by the image alpha: ((1 - ab) cs + ab B), with ab = 128/255.
        double ab = 128 / 255.0;
        double[] blended = [red, green, blue];
        double[] paint = [r, g, b];
        for (int c = 0; c < 3; c++)
        {
            double expected = ((1 - ab) * paint[c]) + (ab * blended[c]);
            Assert.IsLessThanOrEqualTo(1.0, Math.Abs(result.GetRowSpan(0)[c] - expected), $"channel {c}");
        }

        bool inside = mode == BlendMode.Normal;
        Assert.AreEqual(inside ? 128 : 255, result.GetRowSpan(0)[3]);
        CollectionAssert.AreEqual(inside ? new byte[] { 200, 100, 50, 0 } : [(byte)r, (byte)g, (byte)b, 255], result.GetRowSpan(0).Slice(4, 4).ToArray());
    }

    private static RasterImage Solid(Size2I size, byte r, byte g, byte b, byte a)
    {
        var image = RasterImage.Create(size.Width, size.Height, PixelFormat.Rgba32);
        for (int y = 0; y < size.Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int i = 0; i < row.Length; i += 4)
            {
                (row[i], row[i + 1], row[i + 2], row[i + 3]) = (r, g, b, a);
            }
        }

        return image;
    }

    private static byte[] Copy(RasterImage image)
    {
        byte[] pixels = new byte[image.Width * 4 * image.Height];
        for (int y = 0; y < image.Height; y++)
        {
            image.GetRowSpan(y)[..(image.Width * 4)].CopyTo(pixels.AsSpan(y * image.Width * 4));
        }

        return pixels;
    }
}
