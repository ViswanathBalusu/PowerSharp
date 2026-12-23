// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests;

/// <summary>The orientation of a file at decoding (FR-IMG-194, spec 14 section 6.4.9): applied only when the options ask for it.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-194")]
public sealed class DecodeOrientationTests
{
    [TestMethod]
    [DataRow(false, 16, 8)]
    [DataRow(true, 8, 16)]
    public void ApplyOrientation_TurnsTheQuarterTurnedPhoto(bool apply, int width, int height)
    {
        using var source = RasterImage.Create(16, 8, PixelFormat.Rgba32);
        using var output = new MemoryStream();
        source.Encode(output, new JpegEncoderOptions());
        byte[] jpeg = output.ToArray();

        // An Exif block with orientation 6 after the start of the image.
        byte[] exif = [0xFF, 0xE1, 0x00, 0x22, .. "Exif\0\0"u8, .. "MM\0*"u8, 0, 0, 0, 8, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, 6, 0, 0, 0, 0, 0, 0];
        BinaryPrimitives.WriteUInt16BigEndian(exif.AsSpan(2), (ushort)(exif.Length - 2));
        byte[] turned = [.. jpeg.AsSpan(0, 2), .. exif, .. jpeg.AsSpan(2)];

        using var image = RasterImage.Decode(turned, new DecodeOptions { ApplyOrientation = apply });

        Assert.AreEqual((width, height), (image.Width, image.Height));
        Assert.AreEqual(apply ? ExifOrientation.Normal : ExifOrientation.Rotate90, image.Metadata.Orientation);
    }
}
