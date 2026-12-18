// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Fuzz.Mutators;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// <see cref="ZipModel.TryParse"/> on archives whose offsets are 64-bit values that wrap when a header size is added to them: the parser of
/// hostile input must return <see langword="null"/> or a model, never throw (found by the detector-zip campaign, T06.13.04).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ZipModelOverflowTests
{
    // The input the campaign found: 1,105 bytes whose end record has the central directory offset 0xFFFFFFFF behind a Zip64 locator whose
    // record holds a huge offset, so that position + 46 wrapped past the bounds check.
    private const string CampaignInput =
        "UEsDBAoAAAAAAAAAIQB/PJEEJQEAACUBAAATAAAAW0NvbnRlbnRfVHlwZXNdLnhtbDw/eG1sIHZlcnNpb249IjEuMCIgZW5j" +
        "b2Rpbmc9IlVURi04IiBzdGFuZGFsb25lPSJ5ZXMiPz48VHlwZXMgeG1sbnM9Imh0dHA6Ly9zY2hlbWFzLm9wZW54bWxmb3Jt" +
        "YXRzLm9yZy9wYWNrYWdlLzIwMDYvY29udGVudC10eXBlcyI+PERlZmF1bHQgRXh0ZW5zaW9uPSJyZWxzIiBDb250ZW50VHlw" +
        "ZT0iYXBwbGljYXRpb24vdm5kLm9wZW54bWxmb3JtYXRzLXBhY2thZ2UucmVsYXRpb25zaGlwcyt4bWwiLz48RGVmYXVsdCBF" +
        "eHRlbnNpb249InhtbCIgQ29udGVudFR5cGU9ImFwcGxpY2F0aW9uL3htbCIvPjwvVHlwZXM+UEsDBAoAAAAAAAAAIQAbyrju" +
        "LAEAACwBAAALAAAAX3JlbHMvLnJlbHM8P3htbCB2ZXJzaW9uPSIxLjAiIGVuY29kaW5nPSJVVEYtOCIgc3RhbmRhbG9uZT0i" +
        "eWVzIj8+PFJlbGF0aW9uc2hpcHMgeG1sbnM9Imh0dHA6Ly9zY2hlbWFzLm9wZW54bWxmb3JtYXRzLm9yZy9wYWNrYWdlLzIw" +
        "MDYvcmVsYXRpb25zaGlwcyI+PFJlbGF0aW9uc2hpcCBJZD0icklkMSIgVHlwZT0iaHR0cDovL3NjaGVtYXMub3BlbnhtbGZv" +
        "cm1hdHMub3JnL29mZmljZURvY3VtZW50LzIwMDYvcmVsYXRpb25zaGlwcy9vZmZpY2VEb2N1bWVudCIgVGFyZ2V0PSJwcHQv" +
        "cHJlc2VudGF0aW9uLnhtbCIvPjwvUmVsYXRpb25zaGlwcz5QSwMECgAAAAAAAAAhAMWovidWAAAAVgAAABQAAABwcHQvcHJl" +
        "c2VudGF0aW9uLnhtbDxwOnByZXNlbnRhdGlvbiB4bWxuczpwPSJodHRwOi8vc2NoZW1hcy5vcGVueG1sZm9ybWF0cy5vcmcv" +
        "cHJlc2VudGF0aW9ubWwvMjAwNi9tYWluIi8+UEsBAhQACgAAAAAAAAAhAH88kQQlAQAAJQEAABMAAAAAAAAAAAAAAAAAAAAA" +
        "AFtDb250ZW50X1R5cGVzXS54bWxQSwECFAAKAAAAAAAAACEAG8q47iwBAAAsAQAACwAAAAAAAAAAAAAAAABWAQAAX3JlbHMv" +
        "LnJlbHNQSwECFAAKAAAAAAAAACEAxai+J1YAAABWAAAAFAAAAAAAAAAAAAAAAACrAgAAcHB0L3ByZXNlbnRhdGlvbi54bWxQ" +
        "SwYGLAAAAAAAAAAtAC0AAAAAAAAAAAADAAAAAAAAAAMAAAAAAAAAvAAAAAAAAAD//////////1BLBgcAAAAA7wMAAAAAAAAB" +
        "AAAAUEsFBgAAAAD///////////////8AAA==";

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void TryParse_TheInputThatMadeTheCampaignThrow_DoesNotThrow()
    {
        byte[] data = Convert.FromBase64String(CampaignInput);

        Assert.HasCount(1105, data);
        var model = ZipModel.TryParse(data);

        // The central directory the offset points to does not exist, so there is no entry to model.
        Assert.IsNull(model);
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    [DataRow(ulong.MaxValue)]
    [DataRow(ulong.MaxValue - 20)]
    [DataRow(ulong.MaxValue - 45)]
    [DataRow(0x8000_0000_0000_0000UL)]
    [DataRow(0xFFFF_FFFF_FFFF_FF00UL)]
    public void TryParse_ACentralDirectoryOffsetThatWrapsWhenTheHeaderSizeIsAdded_ReturnsNull(ulong zip64Offset)
    {
        // 0..55 the Zip64 end record, 56..75 its locator, 76..97 the end record with the sentinel offset 0xFFFFFFFF.
        byte[] data = new byte[98];
        BinaryPrimitives.WriteUInt32LittleEndian(data, ZipModel.Zip64EndSignature);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(48), zip64Offset);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(56), ZipModel.Zip64LocatorSignature);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(64), 0);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(76), ZipModel.EndSignature);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(86), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(92), uint.MaxValue);

        Assert.IsNull(ZipModel.TryParse(data));
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    [DataRow(ulong.MaxValue - 10, 0xFFFFFFF5u)]
    [DataRow(ulong.MaxValue - 29, 0xFFFFFFE2u)]
    [DataRow(ulong.MaxValue, 0xFFFFFFFFu)]
    [DataRow(0x8000_0000_0000_0000UL, 0u)]
    [DataRow(81UL, 81u)]
    public void TryParse_ALocalHeaderOffsetThatWrapsWhenTheHeaderSizeIsAdded_KeepsTheEntryWithoutALocalRecord(ulong zip64Offset, uint expectedOverride)
    {
        // 0..58 one central directory record ("a", a Zip64 extra field that holds the offset), 59..80 the end record.
        byte[] data = new byte[81];
        BinaryPrimitives.WriteUInt32LittleEndian(data, ZipModel.CentralSignature);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(28), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(30), 12);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(42), uint.MaxValue);
        data[46] = (byte)'a';
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(47), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(49), 8);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(51), zip64Offset);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(59), ZipModel.EndSignature);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(67), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(69), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(71), 59);

        var model = ZipModel.TryParse(data);

        Assert.IsNotNull(model);
        Assert.HasCount(1, model.Entries);
        Assert.IsFalse(model.Entries[0].HasLocal);
        Assert.AreEqual(expectedOverride, model.Entries[0].OffsetOverride);
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void TryParse_ACentralDirectoryOffsetAtTheEndOfTheData_ReturnsNull()
    {
        // The end record alone, pointing at the offset where it starts: no central directory record fits there.
        byte[] data = new byte[22];
        BinaryPrimitives.WriteUInt32LittleEndian(data, ZipModel.EndSignature);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(10), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(16), 22);

        Assert.IsNull(ZipModel.TryParse(data));
    }
}
