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
[Requirement("FR-RAS-172")]
[Requirement("RR-RAS-007")]
public sealed class SamplerTests
{
    // A 2 x 2 checker: 200 at (0,0) and (1,1), 0 at the others; alpha 255.
    private static readonly byte[] s_checker = [200, 200, 200, 255, 0, 0, 0, 255, 0, 0, 0, 255, 200, 200, 200, 255];

    private static byte Sample(ImageInterpolation mode, double x, double y, TexelAddressMode address = TexelAddressMode.Clamp)
    {
        var grid = new TexelGrid(s_checker, 8, new TexelAddressing(0, 1, address), new TexelAddressing(0, 1, address));
        Span<byte> pixel = stackalloc byte[4];
        Samplers.Sample(mode, in grid, x, y, pixel);
        Assert.AreEqual(255, pixel[3]);
        return pixel[0];
    }

    [TestMethod]
    [DataRow(0.25, 0.25, 200)]
    [DataRow(0.75, 0.25, 200)]
    [DataRow(1.0, 0.25, 0)]
    [DataRow(1.25, 1.25, 200)]
    [DataRow(0.25, 1.75, 0)]
    public void Nearest_TakesTheTexelThatContainsThePoint(double x, double y, int expected)
    {
        Assert.AreEqual(expected, Sample(ImageInterpolation.Nearest, x, y));
    }

    [TestMethod]

    // Fractions are the low 8 bits of floor((u - 0.5) x 256). At (0.75, 0.75), fx = fy = 64: each row is
    // 200 x 192 and 200 x 64, so the result is (38,400 x 192 + 12,800 x 64 + 32,768) >> 16 = 125.
    [DataRow(0.75, 0.75, 125)]
    [DataRow(1.25, 0.75, 75)]
    [DataRow(1.0, 1.0, 100)]
    [DataRow(0.25, 0.25, 200)]
    [DataRow(1.75, 0.25, 0)]
    public void Bilinear_InterpolatesWith8BitWeights(double x, double y, int expected)
    {
        Assert.AreEqual(expected, Sample(ImageInterpolation.Bilinear, x, y));
    }

    [TestMethod]
    public void BilinearWeights_SumTo65536()
    {
        for (int fx = 0; fx < 256; fx++)
        {
            for (int fy = 0; fy < 256; fy++)
            {
                Assert.AreEqual(65536, ((256 - fx) + fx) * ((256 - fy) + fy));
            }
        }
    }

    [TestMethod]
    [DataRow("Clamp", new[] { 0, 0, 0, 1, 2, 2, 2, 2, 2 })]
    [DataRow("Wrap", new[] { 1, 2, 0, 1, 2, 0, 1, 2, 0 })]
    [DataRow("Mirror", new[] { 1, 0, 0, 1, 2, 2, 1, 0, 0 })]
    public void Addressing_BringsIndicesIntoTheRange(string name, int[] expected)
    {
        // Indices -2 to 6 on the texels 0 to 2.
        TexelAddressMode mode = Enum.Parse<TexelAddressMode>(name);
        var axis = new TexelAddressing(0, 2, mode);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], axis.Resolve(i - 2), $"{mode} {i - 2}");
        }
    }

    [TestMethod]
    public void WrapAndMirror_ChangeTheEdgeSample()
    {
        // At u = 0 the two neighbours are texel -1 and texel 0, half each.
        Assert.AreEqual(200, Sample(ImageInterpolation.Bilinear, 0.0, 0.5));
        Assert.AreEqual(100, Sample(ImageInterpolation.Bilinear, 0.0, 0.5, TexelAddressMode.Wrap));
        Assert.AreEqual(200, Sample(ImageInterpolation.Bilinear, 0.0, 0.5, TexelAddressMode.Mirror));
    }

    private static byte[] Draw(ImageInterpolation? command, ImageInterpolation? interpolationOverride)
    {
        var builder = new DisplayListBuilder(new SizeF(8f, 8f));
        ImageId image = builder.AddImage(ImageResource.CreateRaster(BlobId.Compute("checker"u8), ImageFormat.Png, new Size2I(2, 2)));
        var matrix = new Matrix3x2(8f, 0f, 0f, 8f, 0f, 0f);
        var whole = new RectangleF(0f, 0f, 1f, 1f);
        if (command is { } mode)
        {
            builder.DrawImage(image, matrix, whole, mode);
        }
        else
        {
            builder.DrawImage(image, matrix, whole);
        }

        using var materializer = new TexelMaterializer(2, 2, s_checker);
        return RasterScene.Render(builder.Build(), 8, 8, materializer: materializer, interpolationOverride: interpolationOverride);
    }

    [TestMethod]
    public void TheCommandModeApplies_BilinearByDefault_UnlessOverridden()
    {
        byte[] nearest = Draw(ImageInterpolation.Nearest, null);
        byte[] bilinear = Draw(ImageInterpolation.Bilinear, null);

        CollectionAssert.AreNotEqual(nearest, bilinear);
        CollectionAssert.AreEqual(bilinear, Draw(null, null));
        CollectionAssert.AreEqual(nearest, Draw(ImageInterpolation.Bilinear, ImageInterpolation.Nearest));
        CollectionAssert.AreEqual(bilinear, Draw(ImageInterpolation.Nearest, ImageInterpolation.Bilinear));
    }
}
