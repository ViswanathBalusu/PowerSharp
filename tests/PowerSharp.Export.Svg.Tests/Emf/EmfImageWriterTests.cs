// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Numerics;
using PowerSharp.Export.Svg.Emf;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Export.Svg.Tests.Emf;

/// <summary>Pictures in both record sets (T29.14.03, FR-SVG-126). What they look like is in <see cref="EmfSceneTests"/>.</summary>
[TestClass]
public sealed class EmfImageWriterTests
{
    private static readonly Matrix3x2 s_place = new(80f, 0f, 0f, 60f, 10f, 20f);

    [TestMethod]
    public void OpaqueImage_IsAPngAndABitmap()
    {
        using var scene = new EmfScene(white: false);
        scene.Builder.DrawImage(scene.Builder.AddImage(scene.Photo()), s_place, EmfScene.Whole);
        EmfFile file = scene.Write();
        EmfFileRecord image = Object(file, 5);

        // A bitmap whose size is in the PNG file.
        EmfFile.AreEqual([0xDBC01002u, 1u, 0u, 0u, 0u, 0u, 1u], Enumerable.Range(0, 7).Select(i => image.U32(4 * i)).ToArray());
        Assert.AreEqual("89504E470D0A1A0A", Convert.ToHexString(image.Data.AsSpan(28, 8)));

        // The whole picture to three corners: upper left, upper right, lower left.
        EmfFileRecord draw = file.OfType(0x401B).Single();
        EmfFile.AreEqual([0f, 0f, 80f, 60f], Enumerable.Range(2, 4).Select(i => draw.F32(4 * i)).ToArray());
        Assert.AreEqual(3u, draw.U32(24));
        EmfFile.AreEqual([10f, 20f, 90f, 20f, 10f, 80f], Enumerable.Range(7, 6).Select(i => draw.F32(4 * i)).ToArray());

        // 24 bits per pixel; a row of 80 pixels has 240 bytes.
        EmfFileRecord bits = file.OfType(81).Single();
        Assert.AreEqual(240u * 60u, bits.U32(52));
        Assert.AreEqual(24, BinaryPrimitives.ReadUInt16LittleEndian(bits.Data.AsSpan(72 + 14)));
        Assert.AreEqual(0, file.Count(114));
    }

    [TestMethod]
    public void Opacity_IsInThePixels()
    {
        using var scene = new EmfScene(white: false);
        ImageResource image = scene.Image(4, 4, (_, _) => 0xFF8000FF);
        scene.Builder.DrawImage(scene.Builder.AddImage(image), s_place, EmfScene.Whole, opacity: 0.5f);
        EmfFile file = scene.Write();

        // The GDI pixels are premultiplied: blue, green, red, alpha.
        EmfFileRecord blend = file.OfType(114).Single();
        Assert.AreEqual(0x01FF0000u, blend.U32(32));
        ReadOnlySpan<byte> pixel = blend.Data.AsSpan(100 + 40, 4);
        Assert.AreEqual((byte)0, pixel[0]);
        Assert.AreEqual(64, pixel[1], 1);
        Assert.AreEqual(128, pixel[2], 1);
        Assert.AreEqual(128, pixel[3], 1);

        // Those of the PNG file are not.
        using var read = RasterImage.Decode(Object(file, 5).Data.AsSpan(28));
        using RasterImage rgba = Imaging.Processing.PixelConverter.Convert(read, PixelFormat.Rgba32);
        Assert.AreEqual(0x80, rgba.GetRowSpan(0)[1], 1);
        Assert.AreEqual(0x80, rgba.GetRowSpan(0)[3], 1);
        Assert.AreEqual(0xFF, rgba.GetRowSpan(0)[0]);
    }

    [TestMethod]
    public void JpegFile_IsKept()
    {
        using var pixels = RasterImage.Create(32, 32, PixelFormat.Rgb24);
        using var jpeg = new MemoryStream();
        pixels.Encode(jpeg, new JpegEncoderOptions());
        using var scene = new EmfScene(white: false);
        BlobId id = scene.Blobs.Add(jpeg.ToArray());
        var image = ImageResource.CreateRaster(id, Graphics.Images.ImageFormat.Jpeg, new Graphics.Geometry.Size2I(32, 32), 96f, 96f, ImageColorSpace.Srgb, null, EmfScene.Whole);
        scene.Builder.DrawImage(scene.Builder.AddImage(image), new Matrix3x2(10f, 0f, 0f, 10f, 0f, 0f), EmfScene.Whole);
        CollectionAssert.AreEqual(jpeg.ToArray(), Object(scene.Write(), 5).Data.AsSpan(28, (int)jpeg.Length).ToArray());
    }

    [TestMethod]
    public void JpegCompression_IsForOpaquePictures()
    {
        using var scene = new EmfScene(white: false) { Options = EmfExportOptions.Default with { Images = EmfImageCompression.Jpeg } };
        scene.Builder.DrawImage(scene.Builder.AddImage(scene.Photo()), s_place, EmfScene.Whole);
        Assert.AreEqual("FFD8", Convert.ToHexString(Object(scene.Write(), 5).Data.AsSpan(28, 2)));
        using var transparent = new EmfScene(white: false) { Options = scene.Options };
        transparent.Builder.DrawImage(transparent.Builder.AddImage(transparent.Photo(transparent: true)), s_place, EmfScene.Whole);
        Assert.AreEqual("8950", Convert.ToHexString(Object(transparent.Write(), 5).Data.AsSpan(28, 2)));
    }

    [TestMethod]
    public void Interpolation_IsThatOfTheImage()
    {
        using var scene = new EmfScene(white: false);
        ImageId id = scene.Builder.AddImage(scene.Photo());
        foreach (ImageInterpolation mode in new[] { ImageInterpolation.Nearest, ImageInterpolation.Bilinear, ImageInterpolation.Bilinear, ImageInterpolation.HighQuality })
        {
            scene.Builder.DrawImage(id, s_place, EmfScene.Whole, mode);
        }

        // Written when it changes: nearest neighbor, bilinear, bicubic of high quality. The picture is one object.
        EmfFile file = scene.Write();
        EmfFile.AreEqual([5, 3, 7], file.OfType(0x4021).Select(r => r.Flags & 0xFF).ToArray());
        Assert.AreEqual(1, file.OfType(0x4008).Count(r => ((r.Flags >> 8) & 0x7F) == 5));

        // Pictures need the pixel offset that shapes must not have.
        EmfFile.AreEqual([3, 4], file.OfType(0x4022).Select(r => r.Flags & 0xFF).ToArray());
    }

    private static EmfFileRecord Object(EmfFile file, int type)
    {
        return file.OfType(0x4008).Single(r => r.Flags >> 8 == type);
    }
}
