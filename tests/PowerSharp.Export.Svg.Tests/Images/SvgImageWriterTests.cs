// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Export.Svg.Images;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests.Images;

[TestClass]
public sealed class SvgImageWriterTests
{
    private const string Start = "<image x=\"0\" y=\"0\" width=\"1\" height=\"1\" preserveAspectRatio=\"none\" transform=\"matrix(20 0 0 10 5 6)\" ";

    [TestMethod]
    [Requirement("FR-SVG-050")]
    [Requirement("FR-SVG-051")]
    public void AnImage_IsAnElementOverTheUnitSquare_WithADataUri()
    {
        var scene = new SvgPictureScene();
        scene.Draw(scene.Png(4, 2), 5f, 6f, 20f, 10f);
        Assert.AreEqual(Start + "xlink:href=\"data:image/png;base64,IMG1\" />", scene.Emit());
        Assert.AreEqual(1, scene.Images!.EmbeddedCount);

        var svg2 = new SvgPictureScene { Profile = SvgProfile.Svg2 };
        svg2.Draw(svg2.Png(4, 2), 5f, 6f, 20f, 10f, opacity: 0.5f);
        Assert.AreEqual(Start + "href=\"data:image/png;base64,IMG1\" opacity=\"0.5\" />", svg2.Emit());
    }

    [TestMethod]
    [Requirement("FR-SVG-053")]
    public void APngThatNeedsNoChange_IsCopied_AndTheBase64HasNoLineBreaks()
    {
        // The scene matches base64 without line breaks, so a break would leave the file incomplete.
        var scene = new SvgPictureScene { Resolution = 220f };
        ImageResource image = scene.Png(24, 20);
        scene.Draw(image, 5f, 6f, 20f, 10f);

        _ = scene.Emit();

        CollectionAssert.AreEqual(scene.File(image), scene.Written.Single());
    }

    [TestMethod]
    [Requirement("FR-SVG-053")]
    public void AJpeg_IsCopied_UnlessItIsTurned()
    {
        byte[] jpeg = Jpeg();
        var scene = new SvgPictureScene();
        scene.Draw(scene.Add(jpeg, Graphics.Images.ImageFormat.Jpeg, 16, 8), 0f, 0f, 20f, 10f);
        Assert.Contains("data:image/jpeg;base64,IMG1", scene.Emit());
        CollectionAssert.AreEqual(jpeg, scene.Written.Single());

        // An EXIF segment with orientation 6: the browser would turn the picture, the slide does not.
        byte[] exif = [0xFF, 0xE1, 0, 34, .. "Exif\0\0II*\0"u8, 8, 0, 0, 0, 1, 0, 0x12, 0x01, 3, 0, 1, 0, 0, 0, 6, 0, 0, 0, 0, 0, 0, 0];
        byte[] turned = [.. jpeg[..2], .. exif, .. jpeg[2..]];
        Assert.IsTrue(SvgSourceImages.IsPlainJpeg(jpeg));
        Assert.IsFalse(SvgSourceImages.IsPlainJpeg(turned));
        turned[2 + 4 + 6 + 8 + 2 + 8] = 1;
        Assert.IsTrue(SvgSourceImages.IsPlainJpeg(turned));
    }

    [TestMethod]
    [Requirement("FR-SVG-053")]
    public void DamagedFiles_AreNotCopied()
    {
        byte[] jpeg = Jpeg();
        var scene = new SvgPictureScene();
        byte[] png = scene.File(scene.Png(4, 4));
        for (int length = 0; length < jpeg.Length - 1; length++)
        {
            Assert.IsFalse(SvgSourceImages.IsPlainJpeg(jpeg.AsSpan(0, length)));
        }

        for (int length = 0; length < png.Length; length++)
        {
            Assert.IsFalse(SvgSourceImages.IsPlainPng(png.AsSpan(0, length)));
        }

        // A chunk that animates or corrects colors is not plain.
        byte[] other = [.. png];
        "acTL"u8.CopyTo(other.AsSpan(png.AsSpan().IndexOf("IDAT"u8)));
        Assert.IsTrue(SvgSourceImages.IsPlainPng(png));
        Assert.IsFalse(SvgSourceImages.IsPlainPng(other));
    }

    [TestMethod]
    [Requirement("FR-SVG-053")]
    public void AnImageWithTooManyPixels_IsScaledDownToTheSufficientResolution()
    {
        // 40 pixels over 20 points are 144 dpi, 20 pixels over 10 points as well; 72 dpi is enough.
        var scene = new SvgPictureScene { Resolution = 72f };
        scene.Draw(scene.Png(40, 20), 0f, 0f, 20f, 10f);
        _ = scene.Emit();
        _ = SvgPictureScene.Pixels(scene.Written.Single(), out int width, out int height);
        Assert.AreEqual((20, 10), (width, height));

        // Less than 10 % too many: the pixels stay.
        var near = new SvgPictureScene { Resolution = 135f };
        ImageResource image = near.Png(40, 20);
        near.Draw(image, 0f, 0f, 20f, 10f);
        _ = near.Emit();
        CollectionAssert.AreEqual(near.File(image), near.Written.Single());
    }

    [TestMethod]
    [Requirement("FR-SVG-055")]
    public void AnImageThatIsDrawnTwice_IsDefinedOnce()
    {
        var scene = new SvgPictureScene();
        ImageResource image = scene.Png(4, 2);
        scene.Draw(image, 5f, 6f, 20f, 10f);
        scene.Draw(image, 0f, 0f, 2f, 2f);

        Assert.AreEqual(
            "<defs><image id=\"im1\" x=\"0\" y=\"0\" width=\"1\" height=\"1\" preserveAspectRatio=\"none\" xlink:href=\"data:image/png;base64,IMG1\" /></defs>"
            + "<use transform=\"matrix(20 0 0 10 5 6)\" xlink:href=\"#im1\" /><use transform=\"matrix(2 0 0 2 0 0)\" xlink:href=\"#im1\" />",
            scene.Emit());
    }

    [TestMethod]
    [Requirement("SR-SVG-012")]
    public void AnImagePaint_IsTheImageInsideTheClipOfThePath()
    {
        var scene = new SvgPictureScene();
        ImageId id = scene.Builder.AddImage(scene.Png(4, 2));
        PaintId paint = scene.Builder.AddPaint(new ImagePaint(id, transform: Matrix3x2.CreateScale(0.5f)));
        scene.Builder.FillPath(scene.Builder.AddPath(SvgPictureScene.Rectangle(1f, 2f, 3f, 4f)), paint);

        string svg = scene.Emit();

        Assert.Contains("<g clip-path=\"url(#cp1)\"><image ", svg);
        Assert.Contains("IMG1", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-056")]
    public void AVectorImage_IsItsShapes_OrPixelsWhenAsked()
    {
        var scene = new SvgPictureScene();
        Vector(scene, Graphics.Images.ImageFormat.Emf);
        string svg = scene.Emit();
        Assert.Contains("<g clip-path=\"url(#cp1)\"><g transform=\"matrix(2 0 0 2 10 20)\"><rect x=\"0\" y=\"0\" width=\"5\" height=\"10\" fill=\"#ff0000\" /></g></g>", svg);
        Assert.IsEmpty(scene.Written);

        // 10 by 10 points at 144 dpi, drawn twice as large.
        var pixels = new SvgPictureScene { MetafileDpi = 144f };
        Vector(pixels, Graphics.Images.ImageFormat.Emf);
        _ = pixels.Emit();
        byte[] rgba = SvgPictureScene.Pixels(pixels.Written.Single(), out int width, out int height);
        Assert.AreEqual((40, 40), (width, height));
        Assert.AreEqual((255, 255), (rgba[4 * 41], rgba[(4 * 41) + 3]));
        Assert.AreEqual(0, rgba[(4 * 79) + 3]);

        static void Vector(SvgPictureScene scene, Graphics.Images.ImageFormat format)
        {
            DisplayListBuilder content = scene.Builder.BeginSubList();
            SvgPictureScene.Fill(content, 0f, 0f, 5f, 10f, new ColorF(1f, 0f, 0f, 1f));
            var image = ImageResource.CreateVector(PowerSharp.Primitives.Blobs.BlobId.Compute([1]), format, content.EndSubList(), new SizeF(10f, 10f));
            scene.Draw(image, 10f, 20f, 20f, 20f);
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-047")]
    public void AnImageThatCannotBeDecoded_IsThePlaceholderOfTheRasterBackend()
    {
        var scene = new SvgPictureScene();
        scene.Draw(scene.Add([1, 2, 3], Graphics.Images.ImageFormat.Tiff, 4, 4), 5f, 6f, 20f, 10f);

        string svg = scene.Emit();

        Assert.Contains("<use transform=\"matrix(20 0 0 10 5 6)\" xlink:href=\"#im1\" />", svg);
        Assert.AreEqual(1, scene.Islands!.Count);
    }

    private static byte[] Jpeg()
    {
        using var image = RasterImage.Create(16, 8, PixelFormat.Rgba32);
        for (int y = 0; y < 8; y++)
        {
            image.GetRowSpan(y).Fill(255);
        }

        using RasterImage rgb = PixelConverter.Convert(image, PixelFormat.Rgb24);
        using var file = new MemoryStream();
        rgb.Encode(file, new JpegEncoderOptions(90));
        return file.ToArray();
    }
}
