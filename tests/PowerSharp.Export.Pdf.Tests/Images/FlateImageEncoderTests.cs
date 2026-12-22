// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Testing;
using PowerSharp.Export.Pdf.Images;

namespace PowerSharp.Export.Pdf.Tests.Images;

[TestClass]
public sealed class FlateImageEncoderTests
{
    [TestMethod]
    [Requirement("FR-PDF-144")]
    public void Encode_IsZlibOfPngFilteredRows_ThatDecodeToTheSamples()
    {
        byte[] rows = new byte[30 * 17];
        new Random(7).NextBytes(rows);
        var samples = new ImageSamples(3, 8, rows);

        byte[] data = FlateImageEncoder.Encode(samples, 10, 17, CompressionLevel.Optimal);

        CollectionAssert.AreEqual(rows, Unfilter(data, 30, 3, 17));
    }

    [TestMethod]
    [Requirement("FR-PDF-146")]
    public void Pack_ReducesGrayAndFewColors()
    {
        ImageSamples blackAndWhite = FlateImageEncoder.Pack([0, 0, 0, 255, 255, 255, 0, 0, 0], 3, 1, keepDirect: false);
        ImageSamples fewColors = FlateImageEncoder.Pack([255, 0, 0, 0, 0, 255, 255, 0, 0], 3, 1, keepDirect: false);
        ImageSamples direct = FlateImageEncoder.Pack([255, 0, 0, 0, 0, 255, 255, 0, 0], 3, 1, keepDirect: true);

        Assert.AreEqual((1, 1), (blackAndWhite.Colors, blackAndWhite.Bits));
        CollectionAssert.AreEqual(new byte[] { 0b0100_0000 }, blackAndWhite.Rows);
        Assert.IsNotNull(fewColors.Palette);
        Assert.HasCount(6, fewColors.Palette!);
        Assert.AreEqual((3, 8), (direct.Colors, direct.Bits));
        Assert.IsNull(direct.Palette);
    }

    [TestMethod]
    [Requirement("FR-PDF-145")]
    public void SoftMask_IsAbsentWhenOpaque_OneBitWhenBinary_ElseEightBits()
    {
        Assert.IsNull(SoftMaskImageEncoder.GetMask([255, 255], 2, 1));
        Assert.AreEqual(1, SoftMaskImageEncoder.GetMask([0, 255], 2, 1)!.Value.Bits);
        Assert.AreEqual(8, SoftMaskImageEncoder.GetMask([0, 128], 2, 1)!.Value.Bits);
    }

    // The PNG filters of ISO/IEC 15948 clause 9, undone.
    private static byte[] Unfilter(byte[] data, int rowBytes, int pixelBytes, int height)
    {
        using var zlib = new ZLibStream(new MemoryStream(data), CompressionMode.Decompress);
        byte[] rows = new byte[rowBytes * height];
        for (int y = 0; y < height; y++)
        {
            int type = zlib.ReadByte();
            byte[] row = new byte[rowBytes];
            zlib.ReadExactly(row);
            for (int x = 0; x < rowBytes; x++)
            {
                int left = x >= pixelBytes ? rows[(y * rowBytes) + x - pixelBytes] : 0;
                int up = y > 0 ? rows[((y - 1) * rowBytes) + x] : 0;
                int upLeft = y > 0 && x >= pixelBytes ? rows[((y - 1) * rowBytes) + x - pixelBytes] : 0;
                int p = left + up - upLeft;
                int paeth = Math.Abs(p - left) <= Math.Abs(p - up) && Math.Abs(p - left) <= Math.Abs(p - upLeft) ? left : Math.Abs(p - up) <= Math.Abs(p - upLeft) ? up : upLeft;
                int predicted = type switch { 0 => 0, 1 => left, 2 => up, 3 => (left + up) / 2, 4 => paeth, _ => throw new InvalidDataException() };
                rows[(y * rowBytes) + x] = (byte)(row[x] + predicted);
            }
        }

        Assert.AreEqual(-1, zlib.ReadByte());
        return rows;
    }
}
