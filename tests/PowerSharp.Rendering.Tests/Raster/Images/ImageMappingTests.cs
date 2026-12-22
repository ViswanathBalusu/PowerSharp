// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster.Images;
using PowerSharp.Rendering.Tests.Raster.Reference;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Images;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-170")]
[Requirement("FR-RAS-174")]
public sealed class ImageMappingTests
{
    private static readonly RectangleF s_whole = new(0f, 0f, 1f, 1f);

    // A 4 x 4 image whose texel (i, j) has red 40 i + 10 and green 40 j + 10, opaque.
    private static byte[] Grid()
    {
        byte[] texels = new byte[4 * 4 * 4];
        for (int j = 0; j < 4; j++)
        {
            for (int i = 0; i < 4; i++)
            {
                int o = ((j * 4) + i) * 4;
                texels[o] = (byte)((40 * i) + 10);
                texels[o + 1] = (byte)((40 * j) + 10);
                texels[o + 3] = 255;
            }
        }

        return texels;
    }

    private static byte[] Draw(Matrix3x2 matrix, RectangleF source, byte[] texels, int width, int height, int size, ImageInterpolation mode = ImageInterpolation.Nearest, float opacity = 1f)
    {
        var builder = new DisplayListBuilder(new SizeF(size, size));
        ImageId image = builder.AddImage(ImageResource.CreateRaster(BlobId.Compute("mapping"u8), ImageFormat.Png, new Size2I(width, height)));
        builder.DrawImage(image, matrix, source, mode, opacity);
        using var materializer = new TexelMaterializer(width, height, texels);
        return RasterScene.Render(builder.Build(), size, size, materializer: materializer);
    }

    [TestMethod]
    [DataRow("identity")]
    [DataRow("double")]
    [DataRow("rotate")]
    [DataRow("flip")]
    public void PixelCentresMapToTheExpectedTexels(string name)
    {
        // The matrix takes the unit square to the device.
        (Matrix3x2 matrix, int size, Func<int, int, (int I, int J)> texel) = name switch
        {
            "identity" => (new Matrix3x2(4f, 0f, 0f, 4f, 0f, 0f), 4, (Func<int, int, (int, int)>)((x, y) => (x, y))),
            "double" => (new Matrix3x2(8f, 0f, 0f, 8f, 0f, 0f), 8, (x, y) => (x / 2, y / 2)),

            // u runs down, v runs to the left.
            "rotate" => (new Matrix3x2(0f, 4f, -4f, 0f, 4f, 0f), 4, (x, y) => (y, 3 - x)),
            _ => (new Matrix3x2(-4f, 0f, 0f, 4f, 4f, 0f), 4, (x, y) => (3 - x, y)),
        };

        byte[] pixels = Draw(matrix, s_whole, Grid(), 4, 4, size);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                (int i, int j) = texel(x, y);
                int o = ((y * size) + x) * 4;
                Assert.AreEqual((40 * i) + 10, pixels[o], $"red at {x},{y}");
                Assert.AreEqual((40 * j) + 10, pixels[o + 1], $"green at {x},{y}");
                Assert.AreEqual(255, pixels[o + 3]);
            }
        }
    }

    [TestMethod]
    public void Mapping_InDouble_GivesTheTexelCoordinates()
    {
        Assert.IsTrue(ImageMapping.TryCreate(new Matrix3x2(10f, 0f, 0f, 20f, 5f, 2f), new RectangleF(0.5f, 0f, 0.5f, 1f), new Size2I(8, 4), out ImageMapping mapping));

        mapping.Map(10, 12, out double u, out double v);

        Assert.AreEqual(4 + (5.5 / 10 * 4), u, 1e-12);
        Assert.AreEqual(10.5 / 20 * 4, v, 1e-12);
        Assert.AreEqual(4, mapping.FirstColumn);
        Assert.AreEqual(7, mapping.LastColumn);
    }

    [TestMethod]
    [DataRow(ImageInterpolation.Nearest)]
    [DataRow(ImageInterpolation.Bilinear)]
    [DataRow(ImageInterpolation.Bicubic)]
    [DataRow(ImageInterpolation.HighQuality)]
    public void TheLeftHalfOfARedAndGreenImage_ShowsNoGreen(ImageInterpolation mode)
    {
        byte[] texels = new byte[4 * 2 * 4];
        for (int i = 0; i < 8; i++)
        {
            texels[(i * 4) + (i % 4 < 2 ? 0 : 1)] = 255;
            texels[(i * 4) + 3] = 255;
        }

        byte[] pixels = Draw(new Matrix3x2(32f, 0f, 0f, 16f, 0f, 0f), new RectangleF(0f, 0f, 0.5f, 1f), texels, 4, 2, 32, mode);

        for (int i = 0; i < 32 * 16; i++)
        {
            Assert.AreEqual(255, pixels[i * 4], $"pixel {i}");
            Assert.AreEqual(0, pixels[(i * 4) + 1], $"pixel {i}");
        }
    }

    [TestMethod]
    public void ASingularMatrixOrAnEmptySource_DrawsNothing()
    {
        foreach ((Matrix3x2 matrix, RectangleF source) in new[]
        {
            (new Matrix3x2(8f, 8f, 4f, 4f, 0f, 0f), s_whole),
            (new Matrix3x2(8f, 0f, 0f, 8f, 0f, 0f), new RectangleF(0f, 0f, 0f, 1f)),
        })
        {
            byte[] pixels = Draw(matrix, source, Grid(), 4, 4, 8);
            CollectionAssert.AreEqual(new byte[8 * 8 * 4], pixels);
        }
    }

    [TestMethod]
    public void EdgesAreCoveredByArea_AndOpacityMultipliesTheColour()
    {
        byte[] texels = [200, 100, 50, 255];
        byte[] pixels = Draw(new Matrix3x2(3.5f, 0f, 0f, 4f, 0f, 0f), s_whole, texels, 1, 1, 4, opacity: 0.5f);

        // Opacity 0.5 is 128: div255 of (200, 100, 50, 255) gives (100, 50, 25, 128); half coverage of that in column 3.
        CollectionAssert.AreEqual(new byte[] { 100, 50, 25, 128 }, pixels[..4]);
        CollectionAssert.AreEqual(new byte[] { 50, 25, 13, 64 }, pixels[12..16]);
    }

    [TestMethod]
    public void TheImageIsAskedForAtItsDestinationSize_CappedByTheSourceSize()
    {
        var builder = new DisplayListBuilder(new SizeF(64f, 64f));
        ImageId image = builder.AddImage(ImageResource.CreateRaster(BlobId.Compute("size"u8), ImageFormat.Png, new Size2I(100, 6)));
        builder.DrawImage(image, new Matrix3x2(20f, 0f, 0f, 30f, 0f, 0f), new RectangleF(0f, 0f, 0.5f, 1f), ImageInterpolation.Nearest);
        using var materializer = new TexelMaterializer(1, 1, [0, 0, 0, 255]);

        _ = RasterScene.Render(builder.Build(), 64, 64, materializer: materializer);

        CollectionAssert.AreEqual(new[] { new Size2I(40, 6) }, materializer.Requests);
    }
}
