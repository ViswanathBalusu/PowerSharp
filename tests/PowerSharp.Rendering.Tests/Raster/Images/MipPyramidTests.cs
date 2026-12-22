// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Images;
using PowerSharp.Rendering.Tests.Raster.Reference;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Images;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-173")]
public sealed class MipPyramidTests
{
    [TestMethod]
    [DataRow(1.0, 0)]
    [DataRow(0.5, 0)]
    [DataRow(0.49, 1)]
    [DataRow(0.25, 2)]
    [DataRow(0.124, 3)]
    public void TheLevelIsTheFloorOfTheLogOfTheInverseScale(double scale, int expected)
    {
        Assert.AreEqual(expected, MipPyramid.LevelFor(scale));
    }

    [TestMethod]
    public void OddSizes_RepeatTheLastRowAndColumn_AndLevelsAreBuiltOnDemand()
    {
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        // 3 x 3 opaque greys 0, 10, ... 80 in row order.
        byte[] texels = new byte[36];
        for (int i = 0; i < 9; i++)
        {
            (texels[i * 4], texels[(i * 4) + 1], texels[(i * 4) + 2], texels[(i * 4) + 3]) = ((byte)(i * 10), (byte)(i * 10), (byte)(i * 10), 255);
        }

        using var materializer = new TexelMaterializer(3, 3, texels);
        using MaterializedImage image = materializer.Materialize(ImageTestSupport.Raster(3, 3), new Size2I(3, 3));
        using var pyramid = new MipPyramid(budget.Buffers, image, 0, 0, 3, 3);
        Assert.AreEqual(0, pyramid.BuiltLevels);

        int level = 1;
        (ReadOnlyMemory<byte> Pixels, int Stride, int Width, int Height) one = pyramid.Level(ref level);
        Assert.AreEqual(1, pyramid.BuiltLevels);
        Assert.AreEqual((2, 2), (one.Width, one.Height));

        // (0+10+30+40+2)/4 = 20, (20+20+50+50+2)/4 = 35, (60+70+60+70+2)/4 = 65, 80.
        byte[] pixels = one.Pixels.ToArray();
        CollectionAssert.AreEqual(new byte[] { 20, 35, 65, 80 }, new[] { pixels[0], pixels[4], pixels[8], pixels[12] });

        level = 9;
        (ReadOnlyMemory<byte> Pixels, int Stride, int Width, int Height) top = pyramid.Level(ref level);
        Assert.AreEqual(2, level);
        Assert.AreEqual((1, 1), (top.Width, top.Height));
        Assert.AreEqual((20 + 35 + 65 + 80 + 2) / 4, top.Pixels.Span[0]);
    }

    [TestMethod]
    public void AOneTexelCheckerShrunkEightTimes_IsUniformGrey()
    {
        byte[] texels = new byte[64 * 64 * 4];
        for (int i = 0; i < 64 * 64; i++)
        {
            byte grey = (byte)((((i % 64) + (i / 64)) % 2) * 255);
            (texels[i * 4], texels[(i * 4) + 1], texels[(i * 4) + 2], texels[(i * 4) + 3]) = (grey, grey, grey, 255);
        }

        using var materializer = new TexelMaterializer(64, 64, texels);
        byte[] pixels = ImageTestSupport.Render(
            ImageTestSupport.Page(8, b =>
            {
                ImageId id = b.AddImage(ImageTestSupport.Raster(64, 64));
                b.DrawImage(id, Matrix3x2.CreateScale(8f), ImageTestSupport.Whole, ImageInterpolation.HighQuality);
            }),
            8,
            materializer);
        for (int y = 0; y < 8; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                Assert.AreEqual(127.5, ImageTestSupport.Pixel(pixels, 8, x, y).R, 1.0, $"{x},{y}");
            }
        }
    }

    [TestMethod]
    public void TheLevelsOfACroppedImage_TakeNoTexelFromOutsideTheSource()
    {
        // The left half is red, the right half green; only the left half is drawn.
        byte[] texels = new byte[16 * 16 * 4];
        for (int i = 0; i < 16 * 16; i++)
        {
            texels[(i * 4) + ((i % 16) < 8 ? 0 : 1)] = 255;
            texels[(i * 4) + 3] = 255;
        }

        using var materializer = new TexelMaterializer(16, 16, texels);
        byte[] pixels = ImageTestSupport.Render(
            ImageTestSupport.Page(2, b =>
            {
                ImageId id = b.AddImage(ImageTestSupport.Raster(16, 16));
                b.DrawImage(id, Matrix3x2.CreateScale(2f), new PowerSharp.Primitives.Geometry.RectangleF(0f, 0f, 0.5f, 1f), ImageInterpolation.HighQuality);
            }),
            2,
            materializer);
        for (int x = 0; x < 2; x++)
        {
            Assert.AreEqual((255, 0, 0, 255), ImageTestSupport.Pixel(pixels, 2, x, 1));
        }
    }
}
