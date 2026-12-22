// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Filters;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Filters;

/// <summary>Tests of <see cref="FlateFilter"/> (T31.04.02): damaged headers, checksums and data.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-061")]
public sealed class FlateFilterTests
{
    private const string Flate = "<< /Filter /FlateDecode >>";

    private static byte[] Decode(byte[] encoded, bool damaged)
    {
        return Convert.FromHexString(FilterTestContext.Hex(Flate, encoded, damaged));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(200_000)]
    public void Decode_IntactStream_GivesTheData(int length)
    {
        byte[] data = FilterTestContext.Sample(length);

        CollectionAssert.AreEqual(data, Decode(FilterTestContext.Zlib(data), damaged: false));
    }

    [TestMethod]
    public void Decode_StoredBlockWrittenByHand_GivesTheData()
    {
        // RFC 1951 section 3.2.4: BFINAL 1, BTYPE 00, LEN 3, NLEN its complement; RFC 1950 header 78 01.
        byte[] encoded = [0x78, 0x01, 0x01, 0x03, 0x00, 0xFC, 0xFF, 0x61, 0x62, 0x63, 0x02, 0x4D, 0x01, 0x27];

        CollectionAssert.AreEqual("abc"u8.ToArray(), Decode(encoded, damaged: false));
    }

    [TestMethod]
    public void Decode_WithoutHeader_ReadsRawDeflate()
    {
        byte[] data = FilterTestContext.Sample(50_000);

        CollectionAssert.AreEqual(data, Decode(FilterTestContext.Zlib(data)[2..], damaged: false));
    }

    [TestMethod]
    public void Decode_DamagedHeader_ReadsTheDataBehindIt()
    {
        byte[] data = FilterTestContext.Sample(50_000);
        byte[] encoded = FilterTestContext.Zlib(data);
        encoded[0] = 0xFF;
        encoded[1] = 0xFF;

        CollectionAssert.AreEqual(data, Decode(encoded, damaged: true));
    }

    [TestMethod]
    public void Decode_WrongOrMissingChecksum_IsIgnored()
    {
        byte[] data = FilterTestContext.Sample(50_000);
        byte[] encoded = FilterTestContext.Zlib(data);
        byte[] wrong = [.. encoded];
        wrong[^1] ^= 0xFF;

        CollectionAssert.AreEqual(data, Decode(wrong, damaged: false));
        CollectionAssert.AreEqual(data, Decode(encoded[..^4], damaged: false));
        CollectionAssert.AreEqual(data, Decode([.. encoded, 0x0D, 0x0A], damaged: false));
    }

    [TestMethod]
    public void Decode_TruncatedData_KeepsWhatWasDecoded()
    {
        byte[] data = FilterTestContext.Sample(200_000);
        byte[] encoded = FilterTestContext.Zlib(data);
        byte[] decoded = Decode(encoded[..(encoded.Length / 2)], damaged: true);

        Assert.IsGreaterThan(80_000, decoded.Length);
        CollectionAssert.AreEqual(data[..decoded.Length], decoded);
    }

    [TestMethod]
    public void Decode_CorruptBlock_KeepsTheBytesBeforeIt()
    {
        // A stored block of 100,000 bytes in two parts, then a block of the reserved type 3.
        byte[] data = FilterTestContext.Sample(100_000);
        byte[] encoded = [0x78, 0x01, .. Stored(data[..50_000]), .. Stored(data[50_000..]), 0x07, 0x00];
        byte[] decoded = Decode(encoded, damaged: true);

        // DeflateStream can lose the last byte before the corruption.
        Assert.IsGreaterThanOrEqualTo(data.Length - 1, decoded.Length);
        CollectionAssert.AreEqual(data[..decoded.Length], decoded);

        static byte[] Stored(byte[] part)
        {
            ushort length = (ushort)part.Length;
            ushort complement = (ushort)~length;
            return [0x00, (byte)length, (byte)(length >> 8), (byte)complement, (byte)(complement >> 8), .. part];
        }
    }

    [TestMethod]
    public void Decode_Garbage_ReportsAndDoesNotThrow()
    {
        var context = new FilterTestContext();
        PdfDecodedData result = context.Decode(Flate, [.. Enumerable.Repeat((byte)0xFF, 100)]);

        Assert.AreEqual(PdfDecodeStatus.Partial, result.Status);
        Assert.IsGreaterThanOrEqualTo(1, context.Count("PS3106"));
    }
}
