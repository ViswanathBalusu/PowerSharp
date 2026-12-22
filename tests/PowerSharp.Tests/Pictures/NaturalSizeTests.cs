// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Pictures;

/// <summary>T14.08.02: natural size, effective resolution and distortion (spec 14 section 6.1). An inch is 914,400 EMU and a point 12,700 EMU.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-005")]
[Requirement("FR-IMG-006")]
public sealed class NaturalSizeTests
{
    private const long Inch = 914_400;

    [TestMethod]
    [DataRow(ImageFormat.Png, 300, 150, 300.0, 300.0, Inch, Inch / 2)]
    [DataRow(ImageFormat.Jpeg, 144, 72, 72.0, 144.0, Inch * 2, Inch / 2)]
    [DataRow(ImageFormat.Gif, 96, 48, 0.0, 0.0, Inch, Inch / 2)]
    [DataRow(ImageFormat.Bmp, 200, 100, 200.0, 0.0, Inch, Inch / 2)]
    [DataRow(ImageFormat.Tiff, 200, 100, 0.0, 200.0, Inch, Inch / 2)]
    [DataRow(ImageFormat.WebP, 96, 96, 0.5, 100_001.0, Inch, Inch)]
    [DataRow(ImageFormat.Avif, 192, 96, 0.0, 0.0, Inch * 2, Inch)]
    [DataRow(ImageFormat.Heic, 96, 96, 100_000.5, 96.0, Inch, Inch)]
    [DataRow(ImageFormat.JpegXl, 96, 96, 0.0, 0.0, Inch, Inch)]
    [DataRow(ImageFormat.Icon, 48, 48, 0.0, 0.0, Inch / 2, Inch / 2)]
    public void FromInfo_RasterImage_DividesPixelsByDpi(ImageFormat format, int width, int height, double dpiX, double dpiY, long expectedWidth, long expectedHeight)
    {
        Size2D? size = ImageNaturalSize.FromInfo(Info(format, width, height, dpiX, dpiY, null));

        Assert.AreEqual(new Size2D(new Length(expectedWidth), new Length(expectedHeight)), size);
    }

    [TestMethod]
    [DataRow(ImageFormat.Emf)]
    [DataRow(ImageFormat.Wmf)]
    [DataRow(ImageFormat.Svg)]
    [DataRow(ImageFormat.Pict)]
    public void FromInfo_VectorImage_TakesThePointsOfTheSniffer(ImageFormat format)
    {
        Size2D? size = ImageNaturalSize.FromInfo(Info(format, 0, 0, 0, 0, new SizeF(72, 36)));

        Assert.AreEqual(new Size2D(new Length(Inch), new Length(Inch / 2)), size);
    }

    [TestMethod]
    public void FromInfo_WithoutSize_GivesNull()
    {
        Assert.IsNull(ImageNaturalSize.FromInfo(Info(ImageFormat.Png, 0, 10, 96, 96, null)));
        Assert.IsNull(ImageNaturalSize.FromInfo(Info(ImageFormat.Svg, 0, 0, 0, 0, new SizeF(0, 10))));
    }

    [TestMethod]
    public void Measure_Crop_CountsTheVisiblePixelsAndTheSmallerAxis()
    {
        // 600 x 400 pixels, 25 % cropped on the left and right: 300 visible pixels over 2 inches, 400 over 2 inches.
        var result = EffectiveResolution.Measure(
            Info(ImageFormat.Png, 600, 400, 0, 0, null),
            Square(Inch * 600, Inch * 400),
            new RelativeRect(new Ratio(25_000), Ratio.Zero, new Ratio(25_000), Ratio.Zero),
            new StretchMode(RelativeRect.None),
            Square(Inch * 2, Inch * 2));

        Assert.AreEqual(150, result.Ppi!.Value, 1e-9);
        Assert.AreEqual((1 / 0.75) - 1, result.Distortion!.Value, 1e-9);
    }

    [TestMethod]
    public void Measure_FillRectangle_IsTheDisplayedRegion()
    {
        // The insets leave half of each axis of a 4 x 4 inch frame: 2 x 2 inches.
        var inset = new RelativeRect(new Ratio(25_000), new Ratio(25_000), new Ratio(25_000), new Ratio(25_000));

        var result = EffectiveResolution.Measure(
            Info(ImageFormat.Png, 200, 200, 0, 0, null), Square(Inch, Inch), null, new StretchMode(inset), Square(Inch * 4, Inch * 4));

        Assert.AreEqual(100, result.Ppi!.Value, 1e-9);
        Assert.AreEqual(0, result.Distortion!.Value, 1e-9);
    }

    [TestMethod]
    public void Measure_Tile_DividesTheImageDpiByTheScale()
    {
        TileMode tile = TileMode.Default with { ScaleX = new Ratio(200_000), ScaleY = new Ratio(100_000) };

        var result = EffectiveResolution.Measure(Info(ImageFormat.Png, 10, 10, 300, 0, null), Square(1, 1), null, tile, null);

        Assert.AreEqual(150, result.Ppi!.Value, 1e-9);
        Assert.AreEqual(1, result.Distortion!.Value, 1e-9);
    }

    [TestMethod]
    public void Measure_VectorImageOrNoRegion_HasNoResolution()
    {
        ImageInfo vector = Info(ImageFormat.Svg, 0, 0, 0, 0, new SizeF(72, 72));
        var all = new RelativeRect(new Ratio(50_000), Ratio.Zero, new Ratio(50_000), Ratio.Zero);

        Assert.IsNull(EffectiveResolution.Measure(vector, Square(Inch, Inch), null, null, Square(Inch, Inch)).Ppi);
        Assert.AreEqual(default, EffectiveResolution.Measure(vector, Square(Inch, Inch), all, null, Square(Inch, Inch)));
        Assert.AreEqual(default, EffectiveResolution.Measure(vector, Square(Inch, Inch), null, null, null));
    }

    private static Size2D Square(long width, long height)
    {
        return new Size2D(new Length(width), new Length(height));
    }

    private static ImageInfo Info(ImageFormat format, int width, int height, double dpiX, double dpiY, SizeF? points)
    {
        return new ImageInfo(format, width, height, dpiX, dpiY, 8, 3, default, false, 1, false, false, default, false, false, points);
    }
}
