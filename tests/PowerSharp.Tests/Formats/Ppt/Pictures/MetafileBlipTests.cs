// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Formats.Ppt.Pictures;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Drawing;

namespace PowerSharp.Tests.Formats.Ppt.Pictures;

/// <summary>Metafile and bitmap blips (T22.11.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MetafileBlipTests
{
    // Any bytes do: nothing decodes the metafile here.
    // The size, the frame, and the version of a QuickDraw picture that draws nothing.
    private static readonly byte[] s_pict = [0, 0, 0, 0, 0, 0, 0, 36, 0, 72, 0x00, 0x11, 0x02, 0xFF, 0x0C, 0x00, .. new byte[24], 0x00, 0xFF];

    private static readonly byte[] s_metafile = [.. Enumerable.Range(0, 400).Select(static i => (byte)(i * 7))];

    [TestMethod]
    [Requirement("FR-PPT-173")]
    [DataRow(true, 0x3D4)]
    [DataRow(false, 0x3D4)]
    [DataRow(true, 0x3D5)]
    [DataRow(false, 0x3D5)]
    public void Emf_CompressedAndStored(bool isCompressed, int instance)
    {
        DrawingFixture fixture = Load(BlipRecords.Metafile(0xF01A, (ushort)instance, s_metafile, isCompressed));
        ImageReference image = fixture.Group.Blips.GetImage(1)!.Value;

        Assert.AreEqual("image/x-emf", image.ContentType);
        CollectionAssert.AreEqual(s_metafile, BlipStoreReaderTests.Bytes(fixture, image));
        Assert.IsEmpty(fixture.Codes);
    }

    [TestMethod]
    [Requirement("FR-PPT-173")]
    [DataRow(true)]
    [DataRow(false)]
    public void Wmf_GetsAPlaceableHeader(bool isCompressed)
    {
        // The rectangle is 1000 by 500 for 914400 by 457200 EMU, so 1000 units are an inch. PowerPoint wrote the same 22 bytes.
        DrawingFixture fixture = Load(BlipRecords.Metafile(0xF01B, 0x216, s_metafile, isCompressed));
        byte[] bytes = BlipStoreReaderTests.Bytes(fixture, fixture.Group.Blips.GetImage(1)!.Value);

        Assert.AreEqual("D7CDC69A000000000000E803F401E80300000000E556", Convert.ToHexString(bytes.AsSpan(0, 22)));
        CollectionAssert.AreEqual(s_metafile, bytes[22..]);
    }

    [TestMethod]
    [Requirement("FR-PPT-173")]
    public void SizeMismatch_KeepsTheBytesWithPS2210()
    {
        DrawingFixture fixture = Load(BlipRecords.Metafile(0xF01A, 0x3D4, s_metafile, true, 500));
        ImageReference image = fixture.Group.Blips.GetImage(1)!.Value;
        Assert.IsEmpty(fixture.Codes, "Nothing is inflated before somebody reads the picture.");

        CollectionAssert.AreEqual(s_metafile, BlipStoreReaderTests.Bytes(fixture, image));
        CollectionAssert.Contains(fixture.Codes, "PS2210");
    }

    [TestMethod]
    [Requirement("FR-PPT-173")]
    public void DataThatEndsEarly_KeepsWhatWasRead()
    {
        byte[] blip = BlipRecords.Metafile(0xF01A, 0x3D4, s_metafile, true);
        // The header states fewer stored bytes than there are, so the compressed data ends early.
        BinaryPrimitives.WriteInt32LittleEndian(blip.AsSpan(8 + 16 + 28), blip.Length - (8 + 16 + 34) - 60);
        DrawingFixture fixture = Load(blip);

        byte[] bytes = BlipStoreReaderTests.Bytes(fixture, fixture.Group.Blips.GetImage(1)!.Value);
        Assert.IsLessThan(s_metafile.Length, bytes.Length);
        CollectionAssert.AreEqual(s_metafile[..bytes.Length], bytes);
        CollectionAssert.Contains(fixture.Codes, "PS2210");
    }

    [TestMethod]
    [Requirement("FR-PPT-432")]
    public void ZlibBomb_ExceedsTheLimit()
    {
        // 64 MiB of zeros in about 64 KiB: beyond the ratio limit.
        DrawingFixture fixture = Load(BlipRecords.Metafile(0xF01A, 0x3D4, new byte[64 << 20], true, 1000));
        ImageReference image = fixture.Group.Blips.GetImage(1)!.Value;

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => BlipStoreReaderTests.Bytes(fixture, image));
    }

    [TestMethod]
    [Requirement("FR-PPT-175")]
    public void Pict_StaysAsItIsWithPS2219()
    {
        byte[] blip = BlipRecords.Metafile(0xF01C, 0x542, s_metafile, true);
        DrawingFixture fixture = Load(blip);
        ImageReference image = fixture.Group.Blips.GetImage(1)!.Value;

        // The bytes behind the identifier: the header of 34 bytes and the compressed picture.
        CollectionAssert.AreEqual(blip[24..], BlipStoreReaderTests.Bytes(fixture, image));
        Assert.AreEqual("PS2219", string.Join(' ', fixture.Codes));
    }

    // The image knows its format and size, and is written to a PPT file as it was.
    [TestMethod]
    [Requirement("FR-PPT-175")]
    [Requirement("FR-IMG-384")]
    [DataRow(true)]
    [DataRow(false)]
    public void Pict_IsRecognizedAndWrittenBack(bool isCompressed)
    {
        byte[] blip = BlipRecords.Metafile(0xF01C, 0x542, s_pict, isCompressed);
        using var presentation = Presentation.Create();
        PresentationImage image = presentation.Images.Add(blip.AsMemory(24));
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddPicture(image.Reference);

        Assert.AreEqual(ImageFormat.Pict, image.Format);
        Assert.AreEqual(new SizeF(72, 36), image.Info.VectorSizePoints);
        using Presentation through = RoundTrip(presentation, DocumentFormat.Ppt);
        PresentationImage read = PictureOf(through);
        CollectionAssert.AreEqual(blip[24..], read.ReadAllBytes().ToArray());
        Assert.AreEqual("image/x-pict", read.ContentType);
    }

    // Only PPT files have the header in front, so a file of another format gets the picture itself. A PPT file that is made from that one has a header again, which says the same.
    [TestMethod]
    [Requirement("FR-PPT-175")]
    [DataRow(true, DocumentFormat.Pptx)]
    [DataRow(false, DocumentFormat.Pptx)]
    [DataRow(true, DocumentFormat.Odp)]
    [DataRow(false, DocumentFormat.Odp)]
    public void Pict_InAnotherFormat_HasNoHeaderOfAMetafile(bool isCompressed, DocumentFormat format)
    {
        using var presentation = Presentation.Create();
        PresentationImage image = presentation.Images.Add(BlipRecords.Metafile(0xF01C, 0x542, s_pict, isCompressed).AsMemory(24));
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddPicture(image.Reference);
        using Presentation binary = RoundTrip(presentation, DocumentFormat.Ppt);

        using Presentation other = RoundTrip(binary, format);

        PresentationImage written = PictureOf(other);
        CollectionAssert.AreEqual(s_pict, written.ReadAllBytes().ToArray());
        Assert.AreEqual(ImageFormat.Pict, written.Format);
        Assert.AreEqual(new SizeF(72, 36), written.Info.VectorSizePoints);
        using Presentation again = RoundTrip(other, DocumentFormat.Ppt);
        Assert.AreEqual("image/x-pict", PictureOf(again).ContentType);
        Assert.AreEqual(new SizeF(72, 36), PictureOf(again).Info.VectorSizePoints);
        using Presentation last = RoundTrip(again, format);
        CollectionAssert.AreEqual(s_pict, PictureOf(last).ReadAllBytes().ToArray());
    }

    // A header with a picture that does not inflate is all there is of the picture, so nothing is taken away.
    [TestMethod]
    [Requirement("FR-PPT-175")]
    public void Pict_ThatDoesNotInflate_StaysAsItIs()
    {
        byte[] kept = BlipRecords.Metafile(0xF01C, 0x542, s_pict, true)[24..];
        kept.AsSpan(MetafileHeader.Size + 4).Fill(0xFF);
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddPicture(presentation.Images.Add(kept).Reference);

        using Presentation through = RoundTrip(presentation, DocumentFormat.Pptx);

        CollectionAssert.AreEqual(kept, PictureOf(through).ReadAllBytes().ToArray());
    }

    // A PICT file has 512 bytes in front of the picture, which a PPT file has not.
    [TestMethod]
    [Requirement("FR-PPT-175")]
    public void PictFile_InAPptFile_LosesTheBytesOfTheApplication()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddPicture(presentation.Images.Add((byte[])[.. new byte[512], .. s_pict]).Reference);

        using Presentation through = RoundTrip(RoundTrip(presentation, DocumentFormat.Ppt), DocumentFormat.Pptx);

        CollectionAssert.AreEqual(s_pict, PictureOf(through).ReadAllBytes().ToArray());
    }

    private static PresentationImage PictureOf(Presentation presentation)
    {
        PictureFrame frame = presentation.Slides[0].Shapes.Shapes.OfType<PictureFrame>().Single();
        return presentation.Images.FindForUse(frame.Fill.Blip.Image!.Value)!;
    }

    private static Presentation RoundTrip(Presentation presentation, DocumentFormat format)
    {
        using var file = new MemoryStream();
        presentation.Save(file, format);
        return Presentation.Load(file.ToArray(), new LoadOptions { Format = format });
    }

    [TestMethod]
    [Requirement("FR-PPT-174")]
    [DataRow(40, 24, 0, 0, 54)]
    [DataRow(40, 1, 0, 0, 62)]
    [DataRow(40, 8, 0, 0, 1078)]
    [DataRow(40, 8, 0, 16, 118)]
    [DataRow(40, 16, 3, 0, 66)]
    [DataRow(40, 32, 6, 0, 70)]
    [DataRow(124, 32, 3, 0, 138)]
    public void Dib_GetsAFileHeader(int headerSize, int bits, int compression, int colors, int pixels)
    {
        byte[] dib = new byte[2000];
        BinaryPrimitives.WriteInt32LittleEndian(dib, headerSize);
        BinaryPrimitives.WriteInt16LittleEndian(dib.AsSpan(14), (short)bits);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(16), compression);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(32), colors);
        DrawingFixture fixture = Load(BlipRecords.Bitmap(0xF01F, 0x7A8, dib));
        ImageReference image = fixture.Group.Blips.GetImage(1)!.Value;
        byte[] file = BlipStoreReaderTests.Bytes(fixture, image);

        Assert.AreEqual("image/bmp", image.ContentType);
        Assert.AreEqual("BM", $"{(char)file[0]}{(char)file[1]}");
        Assert.AreEqual(2014, BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(2)));
        Assert.AreEqual(pixels, BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(10)));
        CollectionAssert.AreEqual(dib, file[14..]);
    }

    [TestMethod]
    [Requirement("FR-PPT-174")]
    public void DibOfTheOldKind_HasThreeBytesForAColor()
    {
        byte[] prefix = new byte[40];
        prefix[0] = 12;
        prefix[10] = 4;
        Span<byte> header = stackalloc byte[14];

        Assert.IsTrue(BitmapBlip.TryCreateFileHeader(prefix, 100, header));
        Assert.AreEqual(14 + 12 + 48, BinaryPrimitives.ReadInt32LittleEndian(header[10..]));
        Assert.IsFalse(BitmapBlip.TryCreateFileHeader(prefix, 50, header));
    }

    [TestMethod]
    [Requirement("SR-PPT-051")]
    public void PatternDib_HasTheSameMaskAsThePng()
    {
        const ulong Mask = 0x8040201008040201;
        DrawingFixture fixture = BlipStoreReaderTests.Load(
            [BlipRecords.Entry(7, BlipRecords.Bitmap(0xF01F, 0x7A8, BlipRecords.PatternDib(Mask))), BlipRecords.Entry(6, BlipRecords.Bitmap(0xF01E, 0x6E0, BlipRecords.PatternPng(Mask)))]);

        Assert.IsTrue(fixture.Group.Blips.TryGetPattern(1, out ulong dib));
        Assert.IsTrue(fixture.Group.Blips.TryGetPattern(2, out ulong png));
        Assert.AreEqual(Mask, dib);
        Assert.AreEqual(Mask, png);
    }

    private static DrawingFixture Load(byte[] blip)
    {
        return BlipStoreReaderTests.Load([BlipRecords.Entry(2, blip)]);
    }
}
