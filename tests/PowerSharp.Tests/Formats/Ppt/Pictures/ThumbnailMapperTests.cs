// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt.Pictures;

/// <summary>The thumbnail of the summary information (T22.11.05): <c>VT_CF</c>, the size, the kind and the format ([MS-OLEPS] 2.11).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ThumbnailMapperTests
{
    [TestMethod]
    [Requirement("FR-PPT-180")]
    public void MetafilePicture_LosesTheEightBytesInFront()
    {
        PptThumbnail thumbnail = ThumbnailMapper.Read(Value(3, [8, 0, 1, 1, 2, 2, 0, 0, 1, 0, 9, 0]))!;

        Assert.AreEqual("image/x-wmf", thumbnail.ContentType);
        CollectionAssert.AreEqual(new byte[] { 1, 0, 9, 0 }, thumbnail.Content.ToArray());
    }

    [TestMethod]
    [Requirement("FR-PPT-180")]
    public void EnhancedMetafile_IsTheData()
    {
        PptThumbnail thumbnail = ThumbnailMapper.Read(Value(14, [1, 0, 0, 0, 5]))!;

        Assert.AreEqual("image/x-emf", thumbnail.ContentType);
        CollectionAssert.AreEqual(new byte[] { 1, 0, 0, 0, 5 }, thumbnail.Content.ToArray());
        Assert.AreEqual("image/jpeg", ThumbnailMapper.Read(Value(0x333, [1, 2]))!.ContentType);
    }

    [TestMethod]
    [Requirement("FR-PPT-180")]
    public void DeviceIndependentBitmap_GetsAFileHeader()
    {
        byte[] dib = BlipRecords.PatternDib(1);
        PptThumbnail thumbnail = ThumbnailMapper.Read(Value(8, dib))!;

        Assert.AreEqual("image/bmp", thumbnail.ContentType);
        byte[] file = thumbnail.Content.ToArray();
        Assert.AreEqual(14 + 48, BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(10)));
        CollectionAssert.AreEqual(dib, file[14..]);
    }

    [TestMethod]
    [Requirement("FR-PPT-180")]
    public void OtherAndDamagedValues_AreNoThumbnail()
    {
        Assert.IsNull(ThumbnailMapper.Read(Value(1, [1, 2, 3, 4])));
        Assert.IsNull(ThumbnailMapper.Read(Value(8, [1, 2, 3, 4])));
        Assert.IsNull(ThumbnailMapper.Read(Value(3, [1, 2, 3, 4, 5, 6, 7, 8])));
        byte[] value = Value(14, [1, 2, 3, 4]);
        Assert.IsNull(ThumbnailMapper.Read(value.AsMemory(0, value.Length - 1)));
        value[4] = 7;
        Assert.IsNull(ThumbnailMapper.Read(value));
        Assert.IsNull(ThumbnailMapper.Read(new byte[5]));
    }

    private static byte[] Value(int format, byte[] data)
    {
        byte[] value = new byte[16 + data.Length];
        value[0] = 0x47;
        BinaryPrimitives.WriteInt32LittleEndian(value.AsSpan(4), data.Length + 8);
        BinaryPrimitives.WriteInt32LittleEndian(value.AsSpan(8), -1);
        BinaryPrimitives.WriteInt32LittleEndian(value.AsSpan(12), format);
        data.CopyTo(value, 16);
        return value;
    }
}
