// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Materialization;

/// <summary>The pixels of the images of a display list (spec 14 section 6.13): crop, size and effects. Expected values are worked out by hand from the formulas.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ImageMaterializerTests
{
    // Straight colors of a picture of 2 by 1 pixels.
    private static readonly Rgba32 s_first = new(200, 100, 50, 255);
    private static readonly Rgba32 s_second = new(20, 40, 60, 128);

    public static IEnumerable<object[]> Effects()
    {
        // As PowerPoint draws them (PowerPointEffects). The second pixel is read after 8-bit premultiplication: round(20 x 128 / 255) = 10 and
        // 10 x 255 / 128 = 19, so it is (19, 39, 59). Gray is (2125 R + 7154 G + 721 B) / 10000, truncated: 117 and 36.
        yield return ["biLevel", new BiLevelEffect(0.4f), new Rgba32(255, 255, 255, 255), new Rgba32(0, 0, 0, 128)];
        yield return ["grayscale", new GrayscaleEffect(), new Rgba32(117, 117, 117, 255), new Rgba32(36, 36, 36, 128)];
        yield return ["alphaBiLevel", new AlphaBiLevelEffect(0.6f), s_first, s_second with { A = 0 }];
        yield return ["alphaCeiling", new AlphaCeilingEffect(), s_first, new Rgba32(19, 39, 59, 255)];
        yield return ["alphaFloor", new AlphaFloorEffect(), s_first, s_second with { A = 0 }];
        yield return ["alphaInverse", new AlphaInverseEffect(), new Rgba32(0, 0, 0, 0), new Rgba32(0, 0, 0, 127)];
        yield return ["alphaModulateFixed", new AlphaModulateFixedEffect(0.5f), s_first with { A = 128 }, new Rgba32(19, 39, 59, 64)];
        yield return ["alphaReplace", new AlphaReplaceEffect(0.2f), s_first with { A = 51 }, new Rgba32(19, 39, 59, 51)];
        yield return ["alphaModulate", new AlphaModulateEffect(ImageEffectChain.Create(new AlphaReplaceEffect(0.2f))), s_first with { A = 51 }, s_second with { A = 26 }];
        yield return ["colorChange", new ColorChangeEffect(Color(200, 100, 50), new ColorF(0, 1, 0, 0)), new Rgba32(0, 255, 0, 0), new Rgba32(19, 39, 59, 128)];
        yield return ["colorReplace", new ColorReplaceEffect(new ColorF(1, 0, 0, 0.2f)), new Rgba32(255, 0, 0, 255), new Rgba32(255, 0, 0, 128)];

        // From red to blue by the gray: (255 x (255 - 117) + 127) / 255 = 138.
        yield return ["duotone", new DuotoneEffect(new ColorF(1, 0, 0, 1), new ColorF(0, 0, 1, 1)), new Rgba32(138, 0, 117, 255), new Rgba32(219, 0, 36, 128)];

        // Half of the brightness (12.75) before the contrast, which doubles the distance from 127.5, and half after it, truncated.
        yield return ["luminance", new LuminanceEffect(0.1f, 0.5f), new Rgba32(255, 110, 10, 255), new Rgba32(0, 0, 28, 128)];

        // On the scale of 240 the first pixel is hue 13, lightness 118, saturation 144; a turn of 80 gives hue 93. The second is 140, 37, 123.
        yield return ["hue", new HslEffect(Angle.FromDegrees(120), 1f, 1f), new Rgba32(50, 201, 99, 255), new Rgba32(60, 19, 39, 128)];

        // Without "lum" there is no saturation: the lightness 118 and 37 as 8-bit grays.
        yield return ["saturation", new HslEffect(default, 1f), new Rgba32(125, 125, 125, 255), new Rgba32(39, 39, 39, 128)];

        // Full tint with red keeps lightness and saturation.
        yield return ["tint", new TintEffect(default, 1f), new Rgba32(201, 50, 50, 255), new Rgba32(60, 19, 19, 128)];
    }

    [TestMethod]
    [Requirement("FR-IMG-633")]
    [Requirement("FR-IMG-634")]
    [DynamicData(nameof(Effects))]
    public void AnEffect_ChangesThePixels(string name, ImageEffect effect, Rgba32 first, Rgba32 second)
    {
        using var store = new BlobStore();
        ImageResource image = Add(store, 2, 1, static (x, _) => x == 0 ? s_first : s_second, effects: ImageEffectChain.Create(effect));
        using MaterializedImage result = new ImageMaterializer(new ImageMaterializerOptions { Blobs = store }).Materialize(image, new Size2I(2, 1));
        Assert.AreEqual(Premultiply(first), At(result, 0, 0), name);
        Assert.AreEqual(Premultiply(second), At(result, 1, 0), name);
    }

    [TestMethod]
    [Requirement("FR-IMG-632")]
    [DataRow(100, 60, 40, 24, 50, 30)]
    [DataRow(100, 60, 50, 31, 100, 60)]
    [DataRow(100, 60, 400, 400, 100, 60)]
    [DataRow(101, 61, 25, 15, 26, 16)]
    [DataRow(100, 60, 1, 1, 4, 2)]
    public void TheSize_IsTheImageHalvedWhileItCoversTheTarget(int width, int height, int targetWidth, int targetHeight, int expectedWidth, int expectedHeight)
    {
        using var store = new BlobStore();
        ImageResource image = Add(store, width, height, static (_, _) => s_first);
        using MaterializedImage result = new ImageMaterializer(new ImageMaterializerOptions { Blobs = store }).Materialize(image, new Size2I(targetWidth, targetHeight));
        Assert.AreEqual(new Size2I(expectedWidth, expectedHeight), result.Size);
        Assert.AreEqual(s_first, At(result, result.Size.Width - 1, result.Size.Height - 1));
    }

    [TestMethod]
    [Requirement("FR-IMG-630")]
    public void ACrop_IsRoundedOutwardAndPadded()
    {
        using var store = new BlobStore();

        // From 2.5 to 12.5 of 10 columns: columns 2 to 9, then three transparent ones.
        ImageResource image = Add(store, 10, 4, static (x, y) => new Rgba32((byte)(x * 10), (byte)(y * 10), 0, 255), new RectangleF(0.25f, 0.5f, 1f, 0.5f));
        using MaterializedImage result = new ImageMaterializer(new ImageMaterializerOptions { Blobs = store }).Materialize(image, new Size2I(11, 2));
        Assert.AreEqual(new Size2I(11, 2), result.Size);
        Assert.AreEqual(new Rgba32(20, 20, 0, 255), At(result, 0, 0));
        Assert.AreEqual(new Rgba32(90, 30, 0, 255), At(result, 7, 1));
        Assert.AreEqual(default, At(result, 8, 1));
        Assert.AreEqual(default, At(result, 10, 0));
    }

    [TestMethod]
    [Requirement("FR-IMG-630")]
    public void DataThatIsNoImage_Throws()
    {
        using var store = new BlobStore();
        BlobId id = store.Add("no image"u8);
        var materializer = new ImageMaterializer(new ImageMaterializerOptions { Blobs = store, PlaceholderForUndecodable = false });
        _ = Assert.ThrowsExactly<ImageDecodeException>(() => materializer.Materialize(ImageResource.CreateRaster(id, Graphics.Images.ImageFormat.Png, new Size2I(2, 2)), new Size2I(2, 2)));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => materializer.Materialize(ImageResource.CreateRaster(id, Graphics.Images.ImageFormat.Png, new Size2I(2, 2)), default));
    }

    private static ImageResource Add(BlobStore store, int width, int height, Func<int, int, Rgba32> color, RectangleF? crop = null, ImageEffectChain? effects = null)
    {
        using var image = RasterImage.Create(width, height, PixelFormat.Rgba32);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                Rgba32 value = color(x, y);
                (row[x * 4], row[(x * 4) + 1], row[(x * 4) + 2], row[(x * 4) + 3]) = (value.R, value.G, value.B, value.A);
            }
        }

        using var stream = new MemoryStream();
        image.Encode(stream, new PngEncoderOptions());
        return ImageResource.CreateRaster(store.Add(stream.ToArray()), Graphics.Images.ImageFormat.Png, new Size2I(width, height), crop: crop, effects: effects);
    }

    private static ColorF Color(int red, int green, int blue)
    {
        return new ColorF(red / 255f, green / 255f, blue / 255f, 1);
    }

    private static Rgba32 Premultiply(Rgba32 color)
    {
        return new Rgba32(Multiply(color.R, color.A), Multiply(color.G, color.A), Multiply(color.B, color.A), color.A);

        static byte Multiply(int channel, int alpha)
        {
            return (byte)Math.Round(channel * alpha / 255.0, MidpointRounding.AwayFromZero);
        }
    }

    private static Rgba32 At(MaterializedImage image, int x, int y)
    {
        ReadOnlySpan<byte> pixel = image.Pixels.Slice((y * image.Stride) + (x * 4), 4);
        return new Rgba32(pixel[0], pixel[1], pixel[2], pixel[3]);
    }
}
