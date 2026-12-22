// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Import.Pdf.Filters;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Filters;

/// <summary>Tests of <see cref="Predictors"/> (T31.04.04) with rows computed by hand and with an encoder written from ISO/IEC 15948 and TIFF 6.0.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-063")]
public sealed class PredictorTests
{
    private static string Decode(string parameters, byte[] predicted, bool damaged = false)
    {
        return FilterTestContext.Hex($"<< /Filter /FlateDecode /DecodeParms << {parameters} >> >>", FilterTestContext.Zlib(predicted), damaged);
    }

    [TestMethod]
    public void Png_EveryType_ByHand()
    {
        // Two components of 8 bits, two columns; the rows decode to 10 20 30 40, 11 22 33 44, 12 24 36 48, 13 26 39 4C, 14 28 3C 50.
        byte[] predicted =
        [
            0, 0x10, 0x20, 0x30, 0x40,
            1, 0x11, 0x22, 0x22, 0x22,
            2, 0x01, 0x02, 0x03, 0x04,
            3, 0x0A, 0x14, 0x15, 0x15,
            4, 0x01, 0x02, 0x03, 0x04,
        ];

        // Average, row 4: 13 - 12/2 = 0A, 26 - 24/2 = 14, 39 - (13 + 36)/2 = 15, 4C - (26 + 48)/2 = 15.
        // Paeth, row 5: left 0 and corner 0 choose the value above; then estimate 14 + 39 - 13 = 3A is nearest to 39, and 28 + 4C - 26 = 4E to 4C.
        Assert.AreEqual("1020304011223344122436481326394C14283C50", Decode("/Predictor 15 /Colors 2 /Columns 2", predicted));
    }

    [TestMethod]
    [DataRow(1, 1, 13)]
    [DataRow(1, 8, 7)]
    [DataRow(3, 8, 5)]
    [DataRow(3, 4, 5)]
    [DataRow(4, 16, 3)]
    [DataRow(1, 2, 9)]
    public void Png_EveryTypeAndDepth_RoundTrips(int colors, int bits, int columns)
    {
        int rowBytes = ((colors * bits * columns) + 7) / 8;
        int pixel = ((colors * bits) + 7) / 8;
        byte[] data = FilterTestContext.Sample(rowBytes * 10);
        List<byte> predicted = [];
        for (int row = 0; row < 10; row++)
        {
            int type = row % 5;
            predicted.Add((byte)type);
            for (int i = 0; i < rowBytes; i++)
            {
                int left = i >= pixel ? data[(row * rowBytes) + i - pixel] : 0;
                int up = row > 0 ? data[((row - 1) * rowBytes) + i] : 0;
                int corner = i >= pixel && row > 0 ? data[((row - 1) * rowBytes) + i - pixel] : 0;
                int estimate = left + up - corner;
                int paeth = Math.Abs(estimate - left) <= Math.Abs(estimate - up) && Math.Abs(estimate - left) <= Math.Abs(estimate - corner)
                    ? left
                    : Math.Abs(estimate - up) <= Math.Abs(estimate - corner) ? up : corner;
                int prediction = type switch { 0 => 0, 1 => left, 2 => up, 3 => (left + up) / 2, _ => paeth };
                predicted.Add((byte)(data[(row * rowBytes) + i] - prediction));
            }
        }

        // The value from 10 to 15 only says that the rows have type bytes.
        Assert.AreEqual(Convert.ToHexString(data), Decode($"/Predictor 10 /Colors {colors} /BitsPerComponent {bits} /Columns {columns}", [.. predicted]));
    }

    [TestMethod]
    public void Png_CutLastRow_IsUndoneAsFarAsItGoes()
    {
        Assert.AreEqual("0102030203", Decode("/Predictor 12 /Columns 3", [2, 1, 2, 3, 2, 1, 1]));
        Assert.AreEqual("010203", Decode("/Predictor 12 /Columns 3", [2, 1, 2, 3, 2]));
    }

    [TestMethod]
    public void Png_UnknownType_IsTakenAsNone()
    {
        Assert.AreEqual("01020507", Decode("/Predictor 12 /Columns 2", [2, 1, 2, 9, 5, 7], damaged: true));
    }

    [TestMethod]
    public void Tiff_EightBits_AddsTheSampleToTheLeft()
    {
        // Two rows of two RGB samples; the second sample of row 1 wraps around.
        Assert.AreEqual("0A141E0B1532010203020406", Decode("/Predictor 2 /Colors 3 /Columns 2", [10, 20, 30, 1, 1, 20, 1, 2, 3, 1, 2, 3]));
        Assert.AreEqual("FF04", Decode("/Predictor 2 /Columns 2", [0xFF, 0x05]));
    }

    [TestMethod]
    public void Tiff_SixteenBits_CarriesIntoTheHighByte()
    {
        // 00FF + 0001 = 0100, + FFFF = 00FF; the next row starts again.
        Assert.AreEqual("00FF010000FF123412341234", Decode("/Predictor 2 /BitsPerComponent 16 /Columns 3", [0x00, 0xFF, 0x00, 0x01, 0xFF, 0xFF, 0x12, 0x34, 0, 0, 0, 0]));
    }

    [TestMethod]
    public void Tiff_OneBit_IsARunningExclusiveOr()
    {
        // 1000 1000 01|000000 gives 1111 0000 01, whose padding bits stay; the second row starts again.
        Assert.AreEqual("F040FFC0", Decode("/Predictor 2 /BitsPerComponent 1 /Columns 10", [0b1000_1000, 0b0100_0000, 0b1000_0000, 0b0000_0000]));
    }

    [TestMethod]
    public void Tiff_TwoAndFourBits_AddModuloTheDepth()
    {
        // 3 1 1 1 gives 3 0 1 2; 15 2 1 gives 15 1 2.
        Assert.AreEqual("C6", Decode("/Predictor 2 /BitsPerComponent 2 /Columns 4", [0b11_01_01_01]));
        Assert.AreEqual("F120", Decode("/Predictor 2 /BitsPerComponent 4 /Columns 3", [0xF2, 0x10]));

        // Two components: 1 2, 3 4 as differences gives 1 2, 4 6.
        Assert.AreEqual("1246", Decode("/Predictor 2 /BitsPerComponent 4 /Colors 2 /Columns 2", [0x12, 0x34]));
    }

    [TestMethod]
    [DataRow("/Predictor 2 /BitsPerComponent 3")]
    [DataRow("/Predictor 12 /Columns 0")]
    [DataRow("/Predictor 12 /Colors -1")]
    [DataRow("/Predictor 7")]
    [DataRow("/Predictor 12 /Columns 9999999999")]
    [DataRow("/Predictor 2 /Columns 2147483647 /Colors 2147483647 /BitsPerComponent 16")]
    public void Undo_InvalidParameters_LeaveTheData(string parameters)
    {
        Assert.AreEqual("020102", Decode(parameters, [2, 1, 2], damaged: true));
    }

    [TestMethod]
    public void Undo_RowLongerThanTheData_NeedsNoMemory()
    {
        Assert.AreEqual("0102", Decode("/Predictor 12 /Columns 2000000000", [2, 1, 2]));
        Assert.AreEqual("0103", Decode("/Predictor 2 /Columns 2000000000", [1, 2]));
        Assert.AreEqual("0102", Decode("/Predictor 2 /Columns 2 /Colors 1000000000", [1, 2]));
    }

    [TestMethod]
    public void Undo_AfterLzw_IsApplied()
    {
        // The codes 256 1 1 1 257 of 9 bits.
        byte[] encoded = FilterTestContext.Bits("100000000 000000001 000000001 000000001 100000001");

        Assert.AreEqual("010203", FilterTestContext.Hex("<< /Filter /LZWDecode /DecodeParms << /Predictor 2 /Columns 3 >> >>", encoded));
    }
}
