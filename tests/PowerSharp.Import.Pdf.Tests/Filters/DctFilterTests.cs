// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Import.Pdf.Filters;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Filters;

/// <summary>
/// Tests of <see cref="DctFilter"/> (T31.04.06) with JPEG files of one 8 × 8 block for each component, put together from ITU-T T.81: the block is flat, so
/// the stored value of every component is known exactly.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-067")]
public sealed class DctFilterTests
{
    private const string NoTransform = "<< /Filter /DCTDecode /DecodeParms << /ColorTransform 0 >> >>";
    private const string Transform = "<< /Filter /DCTDecode /DecodeParms << /ColorTransform 1 >> >>";
    private const string Plain = "<< /Filter /DCTDecode >>";

    // Y 100, Cb 90, Cr 180. T.871: R = Y + 1.402 (Cr - 128) = 172.9, G = Y - 0.344136 (Cb - 128) - 0.714136 (Cr - 128) = 75.9, B = Y + 1.772 (Cb - 128) = 32.7.
    private static readonly byte[] s_stored = [100, 90, 180];
    private static readonly byte[] s_rgb = [173, 76, 33];

    private static byte[] FirstSample(string dictionary, byte[] jpeg, int components)
    {
        var context = new FilterTestContext();
        PdfDecodedData result = context.Decode(dictionary, jpeg);
        Assert.AreEqual(PdfDecodeStatus.Complete, result.Status);
        Assert.AreEqual(64 * components, result.Data.Length);
        byte[] first = result.Data[..components].ToArray();
        CollectionAssert.AreEqual(first, result.Data[^components..].ToArray());
        return first;
    }

    [TestMethod]
    public void Decode_OneComponent_IsGray()
    {
        CollectionAssert.AreEqual(new byte[] { 77 }, FirstSample(Plain, Jpeg([77]), 1));
        CollectionAssert.AreEqual(new byte[] { 77 }, FirstSample(Transform, Jpeg([77]), 1));
    }

    [TestMethod]
    public void Decode_ThreeComponents_FollowColorTransform()
    {
        byte[] jpeg = Jpeg(s_stored);

        CollectionAssert.AreEqual(s_rgb, FirstSample(Plain, jpeg, 3));
        CollectionAssert.AreEqual(s_rgb, FirstSample(Transform, jpeg, 3));
        CollectionAssert.AreEqual(s_stored, FirstSample(NoTransform, jpeg, 3));
    }

    [TestMethod]
    public void Decode_AdobeMarker_WinsOverColorTransform()
    {
        CollectionAssert.AreEqual(s_rgb, FirstSample(NoTransform, Jpeg(s_stored, adobeTransform: 1), 3));
        CollectionAssert.AreEqual(s_stored, FirstSample(Transform, Jpeg(s_stored, adobeTransform: 0), 3));
    }

    [TestMethod]
    public void Decode_FourComponents_KeepTheStoredValues()
    {
        byte[] cmyk = [100, 90, 180, 40];

        // YCCK: C, M and Y are 255 minus the red, green and blue of the transform, and K is stored as it is.
        byte[] transformed = [82, 179, 222, 40];
        CollectionAssert.AreEqual(cmyk, FirstSample(Plain, Jpeg(cmyk), 4));
        CollectionAssert.AreEqual(cmyk, FirstSample(NoTransform, Jpeg(cmyk), 4));
        CollectionAssert.AreEqual(transformed, FirstSample(Transform, Jpeg(cmyk), 4));
        CollectionAssert.AreEqual(cmyk, FirstSample(Transform, Jpeg(cmyk, adobeTransform: 0), 4));
        CollectionAssert.AreEqual(transformed, FirstSample(NoTransform, Jpeg(cmyk, adobeTransform: 2), 4));
    }

    [TestMethod]
    public void DecodeImageData_GivesTheJpegFileUnchanged()
    {
        var context = new FilterTestContext();
        byte[] jpeg = Jpeg(s_stored);
        PdfDecodedData data = context.Pipeline.DecodeImageData(
            context.Dictionary("<< /Filter [/AHx /DCT] /DecodeParms [null << /ColorTransform 0 >>] >>"), Encoding.ASCII.GetBytes(Convert.ToHexString(jpeg) + ">"));

        Assert.AreEqual(PdfFilterKind.Dct, data.ImageFilter);
        CollectionAssert.AreEqual(jpeg, data.Data.ToArray());

        PdfImageSamples? samples = context.Pipeline.DecodeSamples(data, PdfDictionary.Empty);
        Assert.IsNotNull(samples);
        Assert.AreEqual((8, 8, 3, 8), (samples.Width, samples.Height, samples.Components, samples.BitsPerComponent));
        CollectionAssert.AreEqual(s_stored, samples.Data[..3].ToArray());
    }

    [TestMethod]
    public void Decode_ImageAboveThePixelLimit_IsReduced()
    {
        var context = new FilterTestContext(new PdfImportLimits { MaxImagePixels = 16 });
        PdfDecodedData data = context.Pipeline.DecodeImageData(context.Dictionary(Plain), Jpeg([77]));
        PdfImageSamples? samples = context.Pipeline.DecodeSamples(data, PdfDictionary.Empty);

        Assert.IsNotNull(samples);
        Assert.AreEqual((4, 4), (samples.Width, samples.Height));
        Assert.AreEqual(77, samples.Data.Span[0]);
        Assert.AreEqual(1, context.Count("PS3119"));
        Assert.AreEqual(0, context.Count("PS3106"));
    }

    [TestMethod]
    public void Decode_DamagedFile_IsReported()
    {
        byte[] jpeg = Jpeg(s_stored);
        foreach (byte[] damaged in (byte[][])[[], [1, 2, 3], jpeg[..30], "GIF89a"u8.ToArray()])
        {
            var context = new FilterTestContext();
            PdfDecodedData result = context.Decode(Plain, damaged);

            Assert.AreEqual(PdfDecodeStatus.Partial, result.Status);
            Assert.AreEqual(1, context.Count("PS3106"));
        }
    }

    // A baseline JPEG file. Every quantizer is 8 and a flat block of value v has the DC coefficient 8 (v - 128), so the coded value is v - 128.
    private static byte[] Jpeg(byte[] values, int adobeTransform = -1)
    {
        List<byte> file = [0xFF, 0xD8];
        if (adobeTransform >= 0)
        {
            Segment(0xEE, [.. "Adobe"u8, 0, 100, 0, 0, 0, 0, (byte)adobeTransform]);
        }

        byte[] quantizers = new byte[65];
        Array.Fill(quantizers, (byte)8, 1, 64);
        Segment(0xDB, quantizers);

        List<byte> frame = [8, 0, 8, 0, 8, (byte)values.Length];
        List<byte> scan = [(byte)values.Length];
        for (int i = 0; i < values.Length; i++)
        {
            frame.AddRange([(byte)(i + 1), 0x11, 0]);
            scan.AddRange([(byte)(i + 1), 0]);
        }

        Segment(0xC0, [.. frame]);

        // DC table: the categories 0 to 8 as codes of four bits in order. AC table: the end of the block as the code 0.
        Segment(0xC4, [0x00, 0, 0, 0, 9, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8]);
        Segment(0xC4, [0x10, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
        Segment(0xDA, [.. scan, 0, 63, 0]);

        var bits = new StringBuilder();
        foreach (byte value in values)
        {
            int difference = value - 128;
            int category = 0;
            while (Math.Abs(difference) >> category != 0)
            {
                category++;
            }

            _ = bits.Append(category.ToString("b4", CultureInfo.InvariantCulture));
            if (category > 0)
            {
                int coded = difference > 0 ? difference : difference + (1 << category) - 1;
                _ = bits.Append(coded.ToString("b" + category.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture));
            }

            _ = bits.Append('0');
        }

        while (bits.Length % 8 != 0)
        {
            _ = bits.Append('1');
        }

        foreach (byte value in FilterTestContext.Bits(bits.ToString()))
        {
            file.Add(value);
            if (value == 0xFF)
            {
                file.Add(0);
            }
        }

        file.AddRange([0xFF, 0xD9]);
        return [.. file];

        void Segment(byte marker, byte[] body)
        {
            file.AddRange([0xFF, marker, (byte)((body.Length + 2) >> 8), (byte)(body.Length + 2)]);
            file.AddRange(body);
        }
    }
}
