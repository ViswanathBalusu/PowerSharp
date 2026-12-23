// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Images;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Images;

/// <summary>Tests of <see cref="ImagePlacement"/> (T31.09.04): rotations, mirrors and shear.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-164")]
public sealed class ImagePlacementTests
{
    // A slide of 200 by 100 points like the page: only the y axis turns.
    private static readonly PdfMatrix s_toSlide = new(1, 0, 0, -1, 0, 100);

    // Where DrawingML puts a corner of the picture: mirrored inside of the bounds, then turned clockwise around the center.
    private static PdfPoint Corner(ImagePlacement placement, double s, double t)
    {
        double x = ((placement.FlipHorizontal ? 1 - s : s) - 0.5) * placement.Width;
        double y = (t - 0.5) * placement.Height;
        (double sin, double cos) = Math.SinCos(placement.Rotation * Math.PI / 180);
        return new PdfPoint(placement.X + (placement.Width / 2) + (x * cos) - (y * sin), placement.Y + (placement.Height / 2) + (x * sin) + (y * cos));
    }

    [TestMethod]
    [DataRow(40, 0, 0, 20, 0.0, false)]
    [DataRow(0, 40, -20, 0, 270.0, false)]
    [DataRow(-40, 0, 0, -20, 180.0, false)]
    [DataRow(0, -40, 20, 0, 90.0, false)]
    [DataRow(-40, 0, 0, 20, 0.0, true)]
    [DataRow(40, 0, 0, -20, 180.0, true)]
    [DataRow(0, 40, 20, 0, 90.0, true)]
    [DataRow(0, -40, -20, 0, 270.0, true)]
    [DataRow(30, 30, -20, 20, 315.0, false)]
    public void RotationsAndMirrors_PutTheCornersInPlace(double a, double b, double c, double d, double rotation, bool flip)
    {
        var matrix = new PdfMatrix(a, b, c, d, 100, 50);
        var placement = ImagePlacement.Create(matrix * s_toSlide);

        Assert.AreEqual((rotation, flip, false), (placement.Rotation, placement.FlipHorizontal, placement.IsSheared));
        Assert.AreEqual(Math.Sqrt((a * a) + (b * b)), placement.Width, 1e-9);
        Assert.AreEqual(Math.Sqrt((c * c) + (d * d)), placement.Height, 1e-9);
        foreach ((double s, double t) in new[] { (0.0, 0.0), (1, 0), (0, 1), (1, 1) })
        {
            // The first row of the image is at the top of the unit square, whose y axis points up.
            PdfPoint page = matrix.Transform(s, 1 - t);
            PdfPoint corner = Corner(placement, s, t);
            Assert.AreEqual(page.X, corner.X, 1e-6);
            Assert.AreEqual(100 - page.Y, corner.Y, 1e-6);
        }
    }

    [TestMethod]
    public void AnUprightImage_HasPlainBounds()
    {
        var placement = ImagePlacement.Create(new PdfMatrix(40, 0, 0, 20, 10, 30) * s_toSlide);
        Assert.AreEqual((10.0, 50.0, 40.0, 20.0), (placement.X, placement.Y, placement.Width, placement.Height));
    }

    [TestMethod]
    [DataRow(0.0009, false)]
    [DataRow(0.0011, true)]
    public void SmallShear_IsIgnored(double shear, bool expected)
    {
        Assert.AreEqual(expected, ImagePlacement.Create(new PdfMatrix(10, 0, 10 * shear, 10, 0, 0) * s_toSlide).IsSheared);
    }

    [TestMethod]
    public void AShearedImage_IsResampledIntoItsBounds()
    {
        // A black square of 40 by 40 whose top is moved 40 to the right: a parallelogram in bounds of 80 by 40.
        using var run = new PdfImageRun("40 0 40 40 10 20 cm /I5 Do", null, ("<< /Subtype /Image /Width 40 /Height 40 /ColorSpace /DeviceGray /BitsPerComponent 8 >>", new byte[1600]));
        PlacedImage picture = run.Images.Place(run.Mark(), s_toSlide)!;
        ImagePlacement placement = picture.Placement;
        Assert.AreEqual((10.0, 40.0, 80.0, 40.0, 0.0, false), (placement.X, placement.Y, placement.Width, placement.Height, placement.Rotation, placement.FlipHorizontal));
        Assert.AreEqual((80, 40), (picture.Image.Width, picture.Image.Height), "The density stays.");
        run.Content.AssertReported(("PS3120", 1));

        string[][] rows = [.. run.Pixels(picture.Image).Split('/').Select(static row => row.Split(' '))];
        for (int y = 0; y < 40; y++)
        {
            for (int x = 0; x < 80; x++)
            {
                // The left edge runs from x = 40 at the top to 0 at the bottom.
                double inside = x + 0.5 - (40 - (y + 0.5));
                if (inside is > 1 and < 39 && y is > 0 and < 39)
                {
                    Assert.AreEqual("000000FF", rows[y][x], $"{x} {y}");
                }
                else if (inside is < -1 or > 41)
                {
                    Assert.AreEqual("00000000", rows[y][x], $"{x} {y}");
                }
            }
        }
    }

    [TestMethod]
    public void AnAlmostFlatImage_StaysSmall()
    {
        using var run = new PdfImageRun("100 0 100 0.0001 0 0 cm /I5 Do", null, ("<< /Subtype /Image /Width 10 /Height 10 /ColorSpace /DeviceGray /BitsPerComponent 8 >>", new byte[100]));
        StoredImage image = run.Images.Place(run.Mark(), s_toSlide)!.Image;
        Assert.IsLessThanOrEqualTo(400, image.Width * image.Height);
    }
}
