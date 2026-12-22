// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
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
}
