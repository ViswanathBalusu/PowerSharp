// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Raster.Images;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Reference;

/// <summary>
/// The sampled values of a 4 x 4 image against integer implementations of the formulas of spec 25 (T25.14.06, TR-RAS-006): every
/// interpolation at three scales and at offsets between texels, the coverage of a rotated image and the clamping to the source rectangle.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-RAS-006")]
public sealed class SamplingReferenceTests
{
    private const int Page = 24;

    private static readonly byte[] s_texels = Texels(static (x, y) => ((byte)((x * 60) + (y * 13)), (byte)(255 - (y * 71)), (byte)(((x + y) % 2) * 200)));

    [TestMethod]
    [DataRow(ImageInterpolation.Nearest, 1f, false)]
    [DataRow(ImageInterpolation.Nearest, 4f, false)]
    [DataRow(ImageInterpolation.Nearest, 1f, true)]
    [DataRow(ImageInterpolation.Nearest, 4f, true)]
    [DataRow(ImageInterpolation.Nearest, 0.25f, false)]
    [DataRow(ImageInterpolation.Bilinear, 1f, false)]
    [DataRow(ImageInterpolation.Bilinear, 4f, false)]
    [DataRow(ImageInterpolation.Bilinear, 1f, true)]
    [DataRow(ImageInterpolation.Bilinear, 4f, true)]
    [DataRow(ImageInterpolation.Bilinear, 0.25f, false)]
    [DataRow(ImageInterpolation.Bicubic, 1f, false)]
    [DataRow(ImageInterpolation.Bicubic, 4f, false)]
    [DataRow(ImageInterpolation.Bicubic, 1f, true)]
    [DataRow(ImageInterpolation.Bicubic, 4f, true)]
    [DataRow(ImageInterpolation.Bicubic, 0.25f, false)]
    [DataRow(ImageInterpolation.HighQuality, 1f, true)]
    [DataRow(ImageInterpolation.HighQuality, 0.25f, false)]
    public void EverySample_IsTheValueOfTheFormula(ImageInterpolation mode, float scale, bool between)
    {
        // Between texels: the source rectangle starts a quarter and three quarters of a texel in and is three texels wide.
        double left = between ? 0.25 : 0;
        double top = between ? 0.75 : 0;
        double extent = between ? 3 : 4;
        var source = new RectangleF((float)(left / 4), (float)(top / 4), (float)(extent / 4), (float)(extent / 4));
        int side = (int)(extent * scale);

        byte[] pixels = Draw(s_texels, Matrix3x2.CreateScale(side) * Matrix3x2.CreateTranslation(2f, 3f), source, mode);

        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                double u = left + ((x + 0.5) / scale);
                double v = top + ((y + 0.5) / scale);
                (int R, int G, int B) expected = mode switch
                {
                    ImageInterpolation.Nearest => Nearest(u, v),
                    ImageInterpolation.Bilinear => Bilinear(u, v),
                    ImageInterpolation.HighQuality when scale < 0.5f => Average(),
                    _ => Bicubic(u, v),
                };
                (int r, int g, int b, int a) = ImageTestSupport.Pixel(pixels, Page, x + 2, y + 3);
                Assert.AreEqual((expected.R, expected.G, expected.B, 255), (r, g, b, a), FormattableString.Invariant($"pixel ({x}, {y}), texel ({u}, {v})"));
            }
        }
    }

    [TestMethod]
    public void ARotatedImage_CoversItsPixelsAsTheSameQuadrilateralFilled()
    {
        byte[] white = Texels(static (_, _) => (255, 255, 255));
        var matrix = new Matrix3x2(9f, 4f, -4f, 9f, 8f, 3f);

        byte[] image = Draw(white, matrix, ImageTestSupport.Whole, ImageInterpolation.Bilinear);
        byte[] filled = RasterScene.Render(
            ImageTestSupport.Page(Page, builder =>
            {
                Vector2 Corner(float x, float y)
                {
                    return Vector2.Transform(new Vector2(x, y), matrix);
                }

                var quad = new PathBuilder().MoveTo(Corner(0, 0)).LineTo(Corner(1, 0)).LineTo(Corner(1, 1)).LineTo(Corner(0, 1)).Close().ToPath();
                builder.FillPath(builder.AddPath(quad), builder.AddPaint(new SolidPaint(new ColorF(1f, 1f, 1f, 1f))));
            }),
            Page,
            Page);

        CollectionAssert.AreEqual(filled, image);
    }

    [TestMethod]
    [DataRow(ImageInterpolation.Nearest)]
    [DataRow(ImageInterpolation.Bilinear)]
    [DataRow(ImageInterpolation.Bicubic)]
    public void ASourceRectangle_TakesNothingFromTheTexelsBesideIt(ImageInterpolation mode)
    {
        byte[] halves = Texels(static (x, _) => x < 2 ? ((byte)255, (byte)0, (byte)0) : ((byte)0, (byte)255, (byte)0));

        byte[] pixels = Draw(halves, Matrix3x2.CreateScale(8f, 16f), new RectangleF(0f, 0f, 0.5f, 1f), mode);

        for (int y = 0; y < 16; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                Assert.AreEqual((255, 0, 0, 255), ImageTestSupport.Pixel(pixels, Page, x, y), FormattableString.Invariant($"pixel ({x}, {y})"));
            }
        }
    }

    private static byte[] Draw(byte[] texels, Matrix3x2 matrix, RectangleF source, ImageInterpolation mode)
    {
        using var materializer = new TexelMaterializer(4, 4, texels);
        DisplayList page = ImageTestSupport.Page(Page, builder => builder.DrawImage(builder.AddImage(ImageTestSupport.Raster(4, 4)), matrix, source, mode));
        return ImageTestSupport.Render(page, Page, materializer);
    }

    private static byte[] Texels(Func<int, int, (byte R, byte G, byte B)> color)
    {
        byte[] texels = new byte[4 * 4 * 4];
        for (int y = 0; y < 4; y++)
        {
            for (int x = 0; x < 4; x++)
            {
                (byte r, byte g, byte b) = color(x, y);
                ((ReadOnlySpan<byte>)[r, g, b, 255]).CopyTo(texels.AsSpan(((y * 4) + x) * 4));
            }
        }

        return texels;
    }

    private static int Texel(int x, int y, int channel)
    {
        return s_texels[(((Math.Clamp(y, 0, 3) * 4) + Math.Clamp(x, 0, 3)) * 4) + channel];
    }

    private static (int R, int G, int B) Each(Func<int, int> channel)
    {
        return (channel(0), channel(1), channel(2));
    }

    private static (int R, int G, int B) Nearest(double u, double v)
    {
        return Each(c => Texel((int)Math.Floor(u), (int)Math.Floor(v), c));
    }

    private static (int R, int G, int B) Bilinear(double u, double v)
    {
        int qx = (int)Math.Floor((u - 0.5) * 256);
        int qy = (int)Math.Floor((v - 0.5) * 256);
        int x = qx >> 8;
        int y = qy >> 8;
        int fx = qx & 255;
        int fy = qy & 255;
        return Each(c => ((Texel(x, y, c) * (256 - fx) * (256 - fy)) + (Texel(x + 1, y, c) * fx * (256 - fy))
            + (Texel(x, y + 1, c) * (256 - fx) * fy) + (Texel(x + 1, y + 1, c) * fx * fy) + 32_768) >> 16);
    }

    private static (int R, int G, int B) Bicubic(double u, double v)
    {
        int qx = (int)Math.Floor((u - 0.5) * 256);
        int qy = (int)Math.Floor((v - 0.5) * 256);
        int[] across = CatmullRom(qx & 255);
        int[] down = CatmullRom(qy & 255);
        return Each(c =>
        {
            int sum = 0;
            for (int j = 0; j < 4; j++)
            {
                int row = 0;
                for (int i = 0; i < 4; i++)
                {
                    row += across[i] * Texel((qx >> 8) + i - 1, (qy >> 8) + j - 1, c);
                }

                // The row is brought to 7 fraction bits, rounded half up, so that the column sum fits an int.
                sum += down[j] * ((row + 64) >> 7);
            }

            return Math.Clamp((sum + (1 << 20)) >> 21, 0, 255);
        });
    }

    // The four weights of one of 256 phases in 14-bit fixed point; the rounding residue goes to the largest.
    private static int[] CatmullRom(int phase)
    {
        double t = phase / 256.0;
        double t2 = t * t;
        double t3 = t2 * t;
        double[] exact = [(-t3 + (2 * t2) - t) / 2, ((3 * t3) - (5 * t2) + 2) / 2, ((-3 * t3) + (4 * t2) + t) / 2, (t3 - t2) / 2];
        int[] weights = Array.ConvertAll(exact, static w => (int)Math.Floor((w * 16_384) + 0.5));
        int largest = 0;
        for (int i = 1; i < 4; i++)
        {
            largest = weights[i] > weights[largest] ? i : largest;
        }

        weights[largest] += 16_384 - weights[0] - weights[1] - weights[2] - weights[3];
        return weights;
    }

    // The one texel of mip level 2: two rounds of the 2 x 2 box average.
    private static (int R, int G, int B) Average()
    {
        return Each(c =>
        {
            int Box(int x, int y)
            {
                return (Texel(x, y, c) + Texel(x + 1, y, c) + Texel(x, y + 1, c) + Texel(x + 1, y + 1, c) + 2) >> 2;
            }

            return (Box(0, 0) + Box(2, 0) + Box(0, 2) + Box(2, 2) + 2) >> 2;
        });
    }
}
