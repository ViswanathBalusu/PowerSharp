// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using PowerSharp.Import.Pdf.Images;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Images;

/// <summary>Tests of <see cref="SampleReader"/> and of the conversion to sRGB (T31.09.01): each depth, inverted decode arrays and each kind of color space.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-160")]
public sealed class SampleReaderTests
{
    [TestMethod]
    [DataRow(1, "B1", "1 0 1 1 0 0 0 1")]
    [DataRow(2, "1B", "0 1 2 3")]
    [DataRow(4, "0F5A", "0 15 5 10")]
    [DataRow(8, "00FF017F", "0 255 1 127")]
    public void Samples_OfEachDepth(int bits, string row, string expected)
    {
        byte[] samples = new byte[expected.Split(' ').Length];
        SampleReader.Unpack(Convert.FromHexString(row), bits, samples);
        Assert.AreEqual(expected, string.Join(' ', samples));
        Assert.AreEqual(row.Length / 2, SampleReader.RowLength(samples.Length, bits));
    }

    [TestMethod]
    public void LongRows_AreReadLikeShortOnes()
    {
        // Vectors read the long row, and a loop over the text of the bits says what is right.
        byte[] row = new byte[67];
        new Random(5).NextBytes(row);
        string digits = string.Concat(row.Select(static value => value.ToString("B8", CultureInfo.InvariantCulture)));
        foreach (int bits in new[] { 1, 2, 4, 8 })
        {
            for (int count = 1; count <= row.Length * 8 / bits; count += 13)
            {
                byte[] samples = new byte[count];
                SampleReader.Unpack(row, bits, samples);
                for (int i = 0; i < count; i++)
                {
                    Assert.AreEqual(Convert.ToByte(digits.Substring(i * bits, bits), 2), samples[i], $"{bits} {count} {i}");
                }

                byte highest = (byte)((1 << bits) - 1);
                byte[] inverted = [.. samples];
                SampleReader.Invert(inverted, highest);
                CollectionAssert.AreEqual(samples.Select(value => (byte)(highest - value)).ToArray(), inverted);
            }
        }

        ushort[] words = new ushort[34];
        SampleReader.Unpack16(row, words);
        Assert.AreEqual((row[0] << 8) | row[1], words[0]);
        Assert.AreEqual((row[64] << 8) | row[65], words[32]);
        Assert.AreEqual(0, words[33], "Half a sample is missing.");
    }

    [TestMethod]
    [DataRow(1, "40", "000000FF FFFFFFFF")]
    [DataRow(2, "10", "000000FF 555555FF")]
    [DataRow(4, "0A", "000000FF AAAAAAFF")]
    [DataRow(8, "0080", "000000FF 808080FF")]
    [DataRow(16, "00008080", "000000FF 808080FF")]
    public void Gray_OfEachDepth(int bits, string data, string expected)
    {
        string entries = $"/Width 2 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent {bits}";
        byte[] bytes = Convert.FromHexString(data);
        Assert.AreEqual(expected, PdfImageRun.PixelsOf(entries, bytes));
        Assert.AreEqual(expected, PdfImageRun.PixelsOf(entries + " /Decode [0 1]", bytes));
        string inverted = string.Join(' ', expected.Split(' ').Select(static pixel => (0xFFFFFF - Convert.ToInt32(pixel[..6], 16)).ToString("X6", CultureInfo.InvariantCulture) + "FF"));
        Assert.AreEqual(inverted, PdfImageRun.PixelsOf(entries + " /Decode [1 0]", bytes));
    }

    [TestMethod]
    [DataRow("/DeviceRGB", 8, "", "0A141E FFFEFD", "0A141EFF FFFEFDFF")]
    [DataRow("/DeviceRGB", 8, "/Decode [1 0 0 1 0 0.5]", "0A141E FFFEFD", "F5140FFF 00FE7FFF")]
    [DataRow("/DeviceRGB", 4, "", "0F5 A00", "00FF55FF AA0000FF")]
    [DataRow("/DeviceRGB", 16, "", "000080008000 FFFF00000000", "008080FF FF0000FF")]
    [DataRow("/DeviceCMYK", 8, "", "00000000 33669980", "FFFFFFFF 4C1900FF")]
    [DataRow("/DeviceCMYK", 8, "/Decode [1 0 1 0 1 0 1 0]", "FFFFFFFF CC99667F", "FFFFFFFF 4C1900FF")]
    [DataRow("/DeviceCMYK", 16, "", "0000000000000000 000000000000FFFF", "FFFFFFFF 000000FF")]
    [DataRow("[/Indexed /DeviceRGB 2 <0102030405060708FF>]", 2, "", "6", "040506FF 0708FFFF")]
    [DataRow("[/Indexed /DeviceRGB 2 <0102030405060708FF>]", 2, "/Decode [3 0]", "6", "0708FFFF 040506FF")]
    [DataRow("[/Indexed /DeviceRGB 2 <0102030405060708FF>]", 8, "", "00FF", "010203FF 0708FFFF")]
    [DataRow("[/Lab << /WhitePoint [0.9642 1 0.8249] >>]", 8, "/Decode [0 100 0 0 0 0]", "000000 FF0000", "000000FF FFFFFFFF")]
    [DataRow("[/Separation /Spot /DeviceRGB 6 0 R]", 8, "", "00FF", "FFFFFFFF 00FF00FF")]
    [DataRow("[/DeviceN [/A /B] /DeviceRGB 7 0 R]", 8, "", "00FF FF00", "00FF00FF FF0000FF")]
    public void EachColorSpace_IsConverted(string space, int bits, string more, string data, string expected)
    {
        string digits = data.Replace(" ", string.Empty, StringComparison.Ordinal);
        string entries = $"/Width 2 /Height 1 /ColorSpace {space} /BitsPerComponent {bits} {more}";
        Assert.AreEqual(expected, PdfImageRun.PixelsOf(
            entries,
            Convert.FromHexString(digits.PadRight((digits.Length + 1) / 2 * 2, '0')),
            ("<< /FunctionType 2 /Domain [0 1] /C0 [1 1 1] /C1 [0 1 0] /N 1 >>", null),
            ("<< /FunctionType 4 /Domain [0 1 0 1] /Range [0 1 0 1 0 1] >>", "{ 0 }"u8.ToArray())));
    }

    [TestMethod]
    public void Rows_StartAtBytes()
    {
        // Three samples of one bit in each of two rows; the other bits are ignored.
        Assert.AreEqual(
            "FFFFFFFF 000000FF FFFFFFFF/000000FF FFFFFFFF 000000FF",
            PdfImageRun.PixelsOf("/Width 3 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 1", [0b10111111, 0b01000000]));
    }

    [TestMethod]
    public void InlineImages_UseTheResources()
    {
        using var run = new PdfContentRun("BI /W 2 /H 1 /BPC 8 /CS /Mine /F /AHx ID 00FF> EI", "/ColorSpace << /Mine [/Indexed /DeviceRGB 255 <112233>] >>");
        using var blobs = new Primitives.Blobs.BlobStore();
        StoredImage? image = new ImageStore(run.Document.Document, run.Interpreter.Spaces, blobs).Store((Import.Pdf.Content.ImageMark)run.Page.Marks.Single());
        Assert.AreEqual((2, 1, false), (image!.Width, image.Height, image.IsPlaceholder));
        run.AssertReported(("PS3104", 1));
    }

    [TestMethod]
    public void MissingRows_AreWhite()
    {
        using var run = new PdfImageRun("/I5 Do", null, ("<< /Subtype /Image /Width 1 /Height 3 /ColorSpace /DeviceGray /BitsPerComponent 8 >>", [0]));
        Assert.AreEqual("000000FF/FFFFFFFF/FFFFFFFF", run.Pixels(run.Store()));
        run.Content.AssertReported(("PS3106", 1));
    }
}
