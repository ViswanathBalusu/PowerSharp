// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging.Codecs.Png;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Png;

/// <summary>Tests of the CRC-32 of PNG chunks (T14.02.04, FR-IMG-212): known values, and the slicing implementation against the bit-by-bit definition at every length around its step.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-212")]
public sealed class PngCrc32Tests
{
    [TestMethod]
    public void Compute_CheckValueOfTheCrc32Catalogue_Is0xCBF43926()
    {
        uint crc = PngCrc32.Finish(PngCrc32.Update(PngCrc32.Start, "123456789"u8));

        Assert.AreEqual(0xCBF43926u, crc);
    }

    [TestMethod]
    public void Compute_TheIendChunk_Is0xAE426082()
    {
        Assert.AreEqual(0xAE426082u, PngCrc32.Compute("IEND"u8, []));
    }

    [TestMethod]
    public void Compute_NoBytes_IsZero()
    {
        Assert.AreEqual(0u, PngCrc32.Finish(PngCrc32.Start));
    }

    [TestMethod]
    public void Compute_TypeAndDataSeparately_EqualsTheCrcOfTheirConcatenation()
    {
        byte[] data = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11];

        uint crc = PngCrc32.Compute("IDAT"u8, data);

        Assert.AreEqual(PngBytes.ReferenceCrc([.. "IDAT"u8.ToArray(), .. data]), crc);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(7)]
    [DataRow(8)]
    [DataRow(9)]
    [DataRow(15)]
    [DataRow(16)]
    [DataRow(17)]
    [DataRow(63)]
    [DataRow(1000)]
    [DataRow(65_537)]
    public void Update_AnyLength_EqualsTheBitByBitDefinition(int length)
    {
        byte[] data = new byte[length];
        new Random(length).NextBytes(data);

        Assert.AreEqual(PngBytes.ReferenceCrc(data), PngCrc32.Finish(PngCrc32.Update(PngCrc32.Start, data)));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(5)]
    [DataRow(8)]
    [DataRow(13)]
    public void Update_InPieces_EqualsOneCall(int piece)
    {
        byte[] data = new byte[200];
        new Random(piece).NextBytes(data);
        uint register = PngCrc32.Start;
        for (int index = 0; index < data.Length; index += piece)
        {
            register = PngCrc32.Update(register, data.AsSpan(index, Math.Min(piece, data.Length - index)));
        }

        Assert.AreEqual(PngBytes.ReferenceCrc(data), PngCrc32.Finish(register));
    }
}
