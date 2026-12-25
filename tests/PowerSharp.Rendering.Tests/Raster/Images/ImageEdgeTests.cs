// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Raster.Reference;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Images;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-175")]
[Requirement("FR-RAS-176")]
public sealed class ImageEdgeTests
{
    private static byte[] Draw(Matrix3x2 matrix, float opacity, out int materialized)
    {
        using var materializer = new TexelMaterializer(1, 1, [255, 255, 255, 255]);
        byte[] pixels = ImageTestSupport.Render(
            ImageTestSupport.Page(16, b =>
            {
                ImageId id = b.AddImage(ImageTestSupport.Raster(1, 1));
                b.DrawImage(id, matrix, ImageTestSupport.Whole, ImageInterpolation.Nearest, opacity);
            }),
            16,
            materializer);
        materialized = materializer.Requests.Count;
        return pixels;
    }

    [TestMethod]
    public void AHalfPixelEdge_HasHalfCoverage()
    {
        byte[] pixels = Draw(new Matrix3x2(4.5f, 0f, 0f, 4f, 0f, 0f), 1f, out _);
        Assert.AreEqual(255, ImageTestSupport.Pixel(pixels, 16, 3, 1).A);
        Assert.AreEqual(128, ImageTestSupport.Pixel(pixels, 16, 4, 1).A);
        Assert.AreEqual(0, ImageTestSupport.Pixel(pixels, 16, 5, 1).A);
    }

    [TestMethod]
    public void ARotatedImage_HasTheCoverageOfTheFilledParallelogram()
    {
        var matrix = new Matrix3x2(9f, 4f, -3f, 7f, 5f, 2f);
        byte[] image = Draw(matrix, 1f, out _);
        byte[] filled = ImageTestSupport.Render(
            ImageTestSupport.Page(16, b =>
            {
                PathId path = b.AddPath(new PathBuilder()
                    .MoveTo(Vector2.Transform(Vector2.Zero, matrix))
                    .LineTo(Vector2.Transform(Vector2.UnitX, matrix))
                    .LineTo(Vector2.Transform(Vector2.One, matrix))
                    .LineTo(Vector2.Transform(Vector2.UnitY, matrix))
                    .Close()
                    .ToPath());
                b.FillPath(path, b.AddPaint(new SolidPaint(new ColorF(1f, 1f, 1f, 1f))));
            }),
            16,
            null);
        CollectionAssert.AreEqual(filled, image);
    }

    [TestMethod]
    public void HalfOpacity_HalvesThePremultipliedValues()
    {
        byte[] pixels = Draw(Matrix3x2.CreateScale(4f), 0.5f, out _);
        Assert.AreEqual((128, 128, 128, 128), ImageTestSupport.Pixel(pixels, 16, 1, 1));
    }

    [TestMethod]
    public void ZeroOpacity_SamplesNothing()
    {
        byte[] pixels = Draw(Matrix3x2.CreateScale(4f), 0f, out int materialized);
        Assert.AreEqual(0, materialized);
        Assert.IsTrue(pixels.AsSpan().IndexOfAnyExcept((byte)0) < 0);
    }

    // A source rectangle that goes beyond the image crops outward: what lies outside the image is transparent, and the edge texels are not repeated there (FR-DLS-051). The image of
    // 2 x 2 white texels is drawn on 16 x 16 pixels.
    [TestMethod]
    [Requirement("FR-DLS-051")]
    [DataRow(-0.5f, -0.5f, 2f, 2f, 4, 4, 12, 12, DisplayName = "padding on all sides")]
    [DataRow(-1f, 0f, 2f, 1f, 8, 0, 16, 16, DisplayName = "padding on the left")]
    [DataRow(0.5f, 0.5f, 1f, 1f, 0, 0, 8, 8, DisplayName = "padding at the right and the bottom")]
    [DataRow(1f, 0f, 1f, 1f, 0, 0, 0, 0, DisplayName = "beside the image")]
    [DataRow(-3f, -3f, 1f, 1f, 0, 0, 0, 0, DisplayName = "far from the image")]
    [DataRow(0f, 0f, 1.0000001f, 1f, 0, 0, 16, 16, DisplayName = "the rounding of a fraction")]
    public void ASourceRectangleBeyondTheImage_IsTransparentThere(float x, float y, float width, float height, int left, int top, int right, int bottom)
    {
        foreach (ImageInterpolation mode in Enum.GetValues<ImageInterpolation>())
        {
            using var materializer = new TexelMaterializer(2, 2, [.. System.Linq.Enumerable.Repeat((byte)255, 16)]);
            byte[] pixels = ImageTestSupport.Render(
                ImageTestSupport.Page(16, b => b.DrawImage(b.AddImage(ImageTestSupport.Raster(2, 2)), Matrix3x2.CreateScale(16f), new RectangleF(x, y, width, height), mode)),
                16,
                materializer);
            for (int row = 0; row < 16; row++)
            {
                for (int column = 0; column < 16; column++)
                {
                    int expected = column >= left && column < right && row >= top && row < bottom ? 255 : 0;
                    Assert.AreEqual(expected, ImageTestSupport.Pixel(pixels, 16, column, row).A, $"{mode}, pixel ({column}, {row}).");
                }
            }
        }
    }
}
