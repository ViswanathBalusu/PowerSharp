// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging.Codecs;
using PowerSharp.Imaging.Codecs.Jpeg;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Jpeg;

/// <summary>
/// Tests of the application and comment segments of the JPEG marker parser (T14.03.01): JFIF density, Adobe transform, Exif in both byte
/// orders, the resolution rule (JFIF first, then Exif), split ICC profiles, XMP and comments (FR-IMG-260, FR-IMG-261, FR-IMG-262).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-260")]
[Requirement("FR-IMG-261")]
[Requirement("FR-IMG-262")]
public sealed class JpegMetadataTests
{
    private sealed record Read(JpegMetadata Metadata, string[] Codes, double? DpiX, double? DpiY);

    // A grayscale baseline file whose segments before the frame header are the ones given.
    private static byte[] FileWith(params byte[][] segments)
    {
        return JpegBytes.Concat(
            JpegBytes.Soi,
            JpegBytes.Concat(segments),
            JpegBytes.Dqt(0),
            JpegBytes.Sof(JpegBytes.Sof0, 8, 8, 8, JpegBytes.Component(1, 1, 1, 0)),
            JpegBytes.DcTable(),
            JpegBytes.AcTable(),
            JpegBytes.SequentialSos(1),
            JpegBytes.Entropy,
            JpegBytes.Eoi);
    }

    private static Read ReadFile(byte[] file, ImageLimits? limits = null)
    {
        var sink = new CollectingDiagnosticsSink();
        using var request = DecodeRequest.Create(new DecodeOptions { Diagnostics = sink, Limits = limits ?? ImageLimits.Default }, CancellationToken.None);
        var reader = new JpegMarkerReader(file, request);
        while (reader.TryReadScan(out _))
        {
        }

        Assert.AreEqual(JpegReadEnd.Complete, reader.End);
        reader.Metadata.GetDpi(out double? x, out double? y);
        return new Read(reader.Metadata, [.. sink.Diagnostics.Select(static d => d.Code.Value)], x, y);
    }

    private static Read ReadSegments(params byte[][] segments)
    {
        return ReadFile(FileWith(segments));
    }

    private static void AssertCodes(Read read, string expected)
    {
        Assert.HasCount(1, read.Codes);
        Assert.AreEqual(expected, read.Codes[0]);
    }

    private static byte[] Bytes(int length, byte seed)
    {
        return [.. Enumerable.Range(0, length).Select(i => (byte)(seed + i))];
    }

    // ---- JFIF ----

    [TestMethod]
    public void Jfif_DotsPerInch_GiveTheResolution()
    {
        Read read = ReadSegments(JpegBytes.Jfif(1, 300, 72));

        Assert.IsTrue(read.Metadata.HasJfif);
        Assert.AreEqual(1, read.Metadata.JfifMajorVersion);
        Assert.AreEqual(2, read.Metadata.JfifMinorVersion);
        Assert.AreEqual(1, read.Metadata.JfifDensityUnit);
        Assert.AreEqual(300, read.Metadata.JfifDensityX);
        Assert.AreEqual(72, read.Metadata.JfifDensityY);
        Assert.AreEqual(300.0, read.DpiX);
        Assert.AreEqual(72.0, read.DpiY);
        Assert.IsEmpty(read.Codes);
    }

    [TestMethod]
    public void Jfif_DotsPerCentimetre_AreConvertedAt2Point54()
    {
        Read read = ReadSegments(JpegBytes.Jfif(2, 118, 59));

        Assert.AreEqual(118 * 2.54, read.DpiX!.Value, 1e-9);
        Assert.AreEqual(59 * 2.54, read.DpiY!.Value, 1e-9);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(3)]
    [DataRow(255)]
    public void Jfif_AspectRatioOrUnknownUnit_LeavesTheResolutionUnspecified(int unit)
    {
        Read read = ReadSegments(JpegBytes.Jfif(unit, 1, 1));

        Assert.IsTrue(read.Metadata.HasJfif);
        Assert.AreEqual(0, read.Metadata.JfifDensityUnit);
        Assert.IsNull(read.DpiX);
        Assert.IsNull(read.DpiY);
        Assert.IsEmpty(read.Codes);
    }

    [TestMethod]
    public void Jfif_ShortOrForeignSegment_IsIgnoredAndTheFirstOneCounts()
    {
        Read read = ReadSegments(
            JpegBytes.App(0, [.. "JFIF\0"u8, 1, 2, 1]),
            JpegBytes.App(0, [.. "JFXX\0"u8, 0x10, 0, 0, 0, 0, 0, 0, 0, 0]),
            JpegBytes.Jfif(1, 96, 96),
            JpegBytes.Jfif(1, 200, 200));

        Assert.AreEqual(96.0, read.DpiX);
    }

    // ---- Resolution ----

    [TestMethod]
    public void Resolution_JfifWinsOverExif()
    {
        byte[] exif = JpegBytes.ExifSegment(JpegBytes.Tiff(false, 1, (144, 1), (144, 1), 2));

        Read read = ReadSegments(exif, JpegBytes.Jfif(1, 300, 300));

        Assert.AreEqual(300.0, read.DpiX);
        Assert.AreEqual(300.0, read.DpiY);
    }

    [TestMethod]
    public void Resolution_JfifOfUnitZero_FallsBackToExif()
    {
        byte[] exif = JpegBytes.ExifSegment(JpegBytes.Tiff(true, 1, (144, 1), (150, 1), 2));

        Read read = ReadSegments(JpegBytes.Jfif(0, 1, 1), exif);

        Assert.AreEqual(144.0, read.DpiX);
        Assert.AreEqual(150.0, read.DpiY);
        Assert.IsEmpty(read.Codes);
    }

    [TestMethod]
    public void Resolution_JfifValueOfZero_FallsBackToExifForThatAxisAndReportsPs1415()
    {
        byte[] exif = JpegBytes.ExifSegment(JpegBytes.Tiff(false, 1, (144, 1), (150, 1), 2));

        Read read = ReadSegments(JpegBytes.Jfif(1, 0, 72), exif);

        Assert.AreEqual(144.0, read.DpiX);
        Assert.AreEqual(72.0, read.DpiY);
        AssertCodes(read, "PS1415");
    }

    [TestMethod]
    [DataRow(0u, 1u)]
    [DataRow(1u, 2u)]
    [DataRow(200_000u, 1u)]
    public void Resolution_ExifValueOutsideOneTo100000_IsUnspecifiedWithPs1415(uint numerator, uint denominator)
    {
        byte[] exif = JpegBytes.ExifSegment(JpegBytes.Tiff(false, 1, (numerator, denominator), (72, 1), 2));

        Read read = ReadSegments(exif);

        Assert.IsNull(read.DpiX);
        Assert.AreEqual(72.0, read.DpiY);
        AssertCodes(read, "PS1415");
    }

    [TestMethod]
    public void Resolution_NoMetadata_IsUnspecified()
    {
        Read read = ReadSegments();

        Assert.IsNull(read.DpiX);
        Assert.IsNull(read.DpiY);
        Assert.IsFalse(read.Metadata.HasJfif);
        Assert.IsFalse(read.Metadata.HasExif);
        Assert.IsFalse(read.Metadata.HasAdobe);
        Assert.AreEqual(ExifOrientation.Unspecified, read.Metadata.Orientation);
        Assert.IsTrue(read.Metadata.IccProfile.IsEmpty);
        Assert.IsTrue(read.Metadata.Xmp.IsEmpty);
        Assert.IsEmpty(read.Metadata.Comments);
    }

    // ---- Adobe ----

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    public void Adobe_Transform_IsExposed(int transform)
    {
        Read read = ReadSegments(JpegBytes.Adobe(transform));

        Assert.IsTrue(read.Metadata.HasAdobe);
        Assert.AreEqual(transform, read.Metadata.AdobeTransform);
        Assert.AreEqual(100, read.Metadata.AdobeVersion);
    }

    [TestMethod]
    public void Adobe_ShortOrForeignSegment_IsIgnoredAndTheFirstOneCounts()
    {
        Read read = ReadSegments(
            JpegBytes.App(14, [.. "Adobe"u8, 0, 100, 0, 0, 0, 0]),
            JpegBytes.App(14, [.. "Photoshop"u8, 0, 100, 0, 0, 0, 0, 1]),
            JpegBytes.Adobe(2),
            JpegBytes.Adobe(1));

        Assert.AreEqual(2, read.Metadata.AdobeTransform);
    }

    // ---- Exif ----

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Exif_BothByteOrders_GiveOrientationAndResolution(bool bigEndian)
    {
        byte[] exif = JpegBytes.ExifSegment(JpegBytes.Tiff(bigEndian, 6, (300, 1), (600, 2), 2));

        Read read = ReadSegments(exif);

        Assert.IsTrue(read.Metadata.HasExif);
        Assert.AreEqual(ExifOrientation.Rotate90, read.Metadata.Orientation);
        Assert.AreEqual(300.0, read.DpiX);
        Assert.AreEqual(300.0, read.DpiY);
        Assert.IsEmpty(read.Codes);
    }

    [TestMethod]
    [DataRow(false, 1, ExifOrientation.Normal)]
    [DataRow(true, 2, ExifOrientation.FlipHorizontal)]
    [DataRow(false, 3, ExifOrientation.Rotate180)]
    [DataRow(true, 4, ExifOrientation.FlipVertical)]
    [DataRow(false, 5, ExifOrientation.Transpose)]
    [DataRow(true, 6, ExifOrientation.Rotate90)]
    [DataRow(false, 7, ExifOrientation.Transverse)]
    [DataRow(true, 8, ExifOrientation.Rotate270)]
    [DataRow(false, 0, ExifOrientation.Unspecified)]
    [DataRow(true, 9, ExifOrientation.Unspecified)]
    public void Exif_EveryOrientationValue_IsMapped(bool bigEndian, int value, ExifOrientation expected)
    {
        Read read = ReadSegments(JpegBytes.ExifSegment(JpegBytes.Tiff(bigEndian, value, null, null, null)));

        Assert.AreEqual(expected, read.Metadata.Orientation);
        Assert.IsNull(read.DpiX);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Exif_ResolutionUnitCentimetre_IsConverted(bool bigEndian)
    {
        Read read = ReadSegments(JpegBytes.ExifSegment(JpegBytes.Tiff(bigEndian, null, (118, 1), (59, 1), 3)));

        Assert.AreEqual(118 * 2.54, read.DpiX!.Value, 1e-9);
        Assert.AreEqual(59 * 2.54, read.DpiY!.Value, 1e-9);
        Assert.AreEqual(ExifOrientation.Unspecified, read.Metadata.Orientation);
    }

    [TestMethod]
    public void Exif_ResolutionUnitNone_LeavesTheResolutionUnspecified()
    {
        Read read = ReadSegments(JpegBytes.ExifSegment(JpegBytes.Tiff(false, 1, (72, 1), (72, 1), 1)));

        Assert.IsNull(read.DpiX);
        Assert.IsNull(read.DpiY);
    }

    [TestMethod]
    public void Exif_WithoutAResolutionUnit_DefaultsToInches()
    {
        Read read = ReadSegments(JpegBytes.ExifSegment(JpegBytes.Tiff(true, null, (96, 1), (96, 1), null)));

        Assert.AreEqual(96.0, read.DpiX);
    }

    [TestMethod]
    public void Exif_ZeroDenominator_LeavesThatResolutionUnspecified()
    {
        Read read = ReadSegments(JpegBytes.ExifSegment(JpegBytes.Tiff(false, 3, (72, 0), (72, 1), 2)));

        Assert.IsNull(read.DpiX);
        Assert.AreEqual(72.0, read.DpiY);
        Assert.AreEqual(ExifOrientation.Rotate180, read.Metadata.Orientation);
    }

    [TestMethod]
    public void Exif_OnlyTheFirstSegmentCounts()
    {
        Read read = ReadSegments(
            JpegBytes.ExifSegment(JpegBytes.Tiff(false, 8, null, null, null)),
            JpegBytes.ExifSegment(JpegBytes.Tiff(false, 3, null, null, null)));

        Assert.AreEqual(ExifOrientation.Rotate270, read.Metadata.Orientation);
    }

    [TestMethod]
    public void Exif_MalformedTiffStream_IsIgnoredWithPs1404()
    {
        byte[] bad = JpegBytes.App(1, [.. "Exif\0\0"u8, 0x4D, 0x4D, 0x00, 0x2B, 0, 0, 0, 8]);

        Read read = ReadSegments(bad, bad);

        Assert.IsFalse(read.Metadata.HasExif);
        Assert.AreEqual(ExifOrientation.Unspecified, read.Metadata.Orientation);
        AssertCodes(read, "PS1404");
    }

    [TestMethod]
    public void Exif_DirectoryOffsetAndCountBeyondTheData_AreChecked()
    {
        byte[] tiff = JpegBytes.Tiff(false, 6, (72, 1), (72, 1), 2);
        byte[] farOffset = [.. tiff];
        farOffset[4] = 0xFF;
        farOffset[5] = 0xFF;
        byte[] hugeCount = [.. tiff];
        hugeCount[8] = 0xFF;
        hugeCount[9] = 0xFF;

        Read far = ReadSegments(JpegBytes.ExifSegment(farOffset));
        Read huge = ReadSegments(JpegBytes.ExifSegment(hugeCount));

        Assert.IsFalse(far.Metadata.HasExif);
        Assert.AreEqual(ExifOrientation.Rotate90, huge.Metadata.Orientation, "The count is limited to the entries that are present.");
    }

    [TestMethod]
    public void Exif_Apps1ThatAreNeitherExifNorXmp_AreIgnoredWithoutAReport()
    {
        Read read = ReadSegments(JpegBytes.App(1, [.. "Something else"u8]), JpegBytes.App(1));

        Assert.IsEmpty(read.Codes);
        Assert.IsFalse(read.Metadata.HasExif);
        Assert.IsTrue(read.Metadata.Xmp.IsEmpty);
    }

    // ---- ICC ----

    [TestMethod]
    public void Icc_SingleSegment_IsTheProfile()
    {
        byte[] profile = Bytes(300, 7);

        Read read = ReadSegments(JpegBytes.IccSegment(1, 1, profile));

        CollectionAssert.AreEqual(profile, read.Metadata.IccProfile.ToArray());
        Assert.IsEmpty(read.Codes);
    }

    [TestMethod]
    public void Icc_SplitIntoThreeSegments_IsReassembledBySequenceNumber()
    {
        byte[] profile = Bytes(1000, 3);

        Read read = ReadSegments(
            JpegBytes.IccSegment(1, 3, profile[..400]),
            JpegBytes.IccSegment(2, 3, profile[400..900]),
            JpegBytes.IccSegment(3, 3, profile[900..]));

        CollectionAssert.AreEqual(profile, read.Metadata.IccProfile.ToArray());
        Assert.IsEmpty(read.Codes);
    }

    [TestMethod]
    public void Icc_SegmentsOutOfOrderAndInterruptedByOthers_AreReassembledBySequenceNumber()
    {
        byte[] profile = Bytes(900, 11);

        Read read = ReadSegments(
            JpegBytes.IccSegment(3, 3, profile[600..]),
            JpegBytes.Com("between"),
            JpegBytes.IccSegment(1, 3, profile[..300]),
            JpegBytes.Jfif(1, 72, 72),
            JpegBytes.IccSegment(2, 3, profile[300..600]));

        CollectionAssert.AreEqual(profile, read.Metadata.IccProfile.ToArray());
        Assert.IsEmpty(read.Codes);
    }

    [TestMethod]
    public void Icc_SegmentsBetweenScans_AreReadToo()
    {
        byte[] profile = Bytes(100, 1);
        byte[] file = JpegBytes.Concat(
            JpegBytes.Soi,
            JpegBytes.Dqt(0),
            JpegBytes.Sof(JpegBytes.Sof0, 8, 8, 8, JpegBytes.Component(1, 1, 1, 0)),
            JpegBytes.DcTable(),
            JpegBytes.AcTable(),
            JpegBytes.SequentialSos(1),
            JpegBytes.Entropy,
            JpegBytes.IccSegment(1, 1, profile),
            JpegBytes.Eoi);

        Read read = ReadFile(file);

        CollectionAssert.AreEqual(profile, read.Metadata.IccProfile.ToArray());
    }

    [TestMethod]
    public void Icc_CountsThatDiffer_DropTheProfileWithPs1407()
    {
        Read read = ReadSegments(
            JpegBytes.IccSegment(1, 2, Bytes(100, 0)),
            JpegBytes.IccSegment(2, 3, Bytes(100, 0)),
            JpegBytes.IccSegment(3, 3, Bytes(100, 0)));

        Assert.IsTrue(read.Metadata.IccProfile.IsEmpty);
        AssertCodes(read, "PS1407");
    }

    [TestMethod]
    public void Icc_SequenceNumberTwice_DropsTheProfileWithPs1407()
    {
        Read read = ReadSegments(
            JpegBytes.IccSegment(1, 2, Bytes(100, 0)),
            JpegBytes.IccSegment(1, 2, Bytes(100, 0)),
            JpegBytes.IccSegment(2, 2, Bytes(100, 0)));

        Assert.IsTrue(read.Metadata.IccProfile.IsEmpty);
        AssertCodes(read, "PS1407");
    }

    [TestMethod]
    [DataRow(0, 1)]
    [DataRow(3, 2)]
    [DataRow(1, 0)]
    public void Icc_SequenceNumberOutsideOneToCount_DropsTheProfileWithPs1407(int sequence, int count)
    {
        Read read = ReadSegments(JpegBytes.IccSegment(sequence, count, Bytes(100, 0)));

        Assert.IsTrue(read.Metadata.IccProfile.IsEmpty);
        AssertCodes(read, "PS1407");
    }

    [TestMethod]
    public void Icc_SegmentsMissingAtTheEnd_DropTheProfileWithPs1407()
    {
        Read read = ReadSegments(
            JpegBytes.IccSegment(1, 3, Bytes(100, 0)),
            JpegBytes.IccSegment(3, 3, Bytes(100, 0)));

        Assert.IsTrue(read.Metadata.IccProfile.IsEmpty);
        AssertCodes(read, "PS1407");
    }

    [TestMethod]
    public void Icc_SegmentTooShortForItsHeader_DropsTheProfileWithPs1407()
    {
        Read read = ReadSegments(JpegBytes.App(2, [.. "ICC_PROFILE\0"u8, 1]));

        Assert.IsTrue(read.Metadata.IccProfile.IsEmpty);
        AssertCodes(read, "PS1407");
    }

    [TestMethod]
    public void Icc_AfterTheProfileIsComplete_FurtherSegmentsAreIgnored()
    {
        byte[] profile = Bytes(50, 9);

        Read read = ReadSegments(JpegBytes.IccSegment(1, 1, profile), JpegBytes.IccSegment(1, 2, Bytes(10, 0)), JpegBytes.IccSegment(7, 3, Bytes(10, 0)));

        CollectionAssert.AreEqual(profile, read.Metadata.IccProfile.ToArray());
        Assert.IsEmpty(read.Codes);
    }

    [TestMethod]
    public void Icc_ForeignApp2Segment_IsIgnored()
    {
        Read read = ReadSegments(JpegBytes.App(2, [.. "MPF\0"u8, 1, 2, 3]));

        Assert.IsTrue(read.Metadata.IccProfile.IsEmpty);
        Assert.IsEmpty(read.Codes);
    }

    [TestMethod]
    public void Icc_ProfileAboveTheLimit_IsDroppedWithPs1416BeforeItIsAssembled()
    {
        var limits = new ImageLimits { MaxIccBytes = 250 };

        Read read = ReadFile(
            FileWith(JpegBytes.IccSegment(1, 3, Bytes(100, 0)), JpegBytes.IccSegment(2, 3, Bytes(100, 0)), JpegBytes.IccSegment(3, 3, Bytes(100, 0))),
            limits);

        Assert.IsTrue(read.Metadata.IccProfile.IsEmpty);
        AssertCodes(read, "PS1416");
    }

    [TestMethod]
    public void Icc_ProfileExactlyAtTheLimit_IsKept()
    {
        var limits = new ImageLimits { MaxIccBytes = 200 };

        Read read = ReadFile(FileWith(JpegBytes.IccSegment(1, 2, Bytes(100, 0)), JpegBytes.IccSegment(2, 2, Bytes(100, 0))), limits);

        Assert.AreEqual(200, read.Metadata.IccProfile.Length);
        Assert.IsEmpty(read.Codes);
    }

    [TestMethod]
    public void Icc_ManyMaximalSegmentsOfAHostileStream_NeverHoldMoreThanTheLimit()
    {
        // 255 segments of 64 KiB would be 16 MiB; the default limit is 4 MiB and the drop happens when it is crossed.
        byte[] part = new byte[65_000];
        byte[][] segments = [.. Enumerable.Range(1, 255).Select(i => JpegBytes.IccSegment(i, 255, part))];

        Read read = ReadSegments(segments);

        Assert.IsTrue(read.Metadata.IccProfile.IsEmpty);
        AssertCodes(read, "PS1416");
    }

    // ---- XMP ----

    [TestMethod]
    public void Xmp_FirstPacket_IsExposedAsItsBytes()
    {
        const string Packet = "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF/></x:xmpmeta>";

        Read read = ReadSegments(JpegBytes.XmpSegment(Packet), JpegBytes.XmpSegment("<second/>"));

        Assert.AreEqual(Packet, System.Text.Encoding.UTF8.GetString(read.Metadata.Xmp.Span));
    }

    [TestMethod]
    public void Xmp_ExtendedXmpSegment_IsNotTakenAsThePacket()
    {
        byte[] extended = JpegBytes.App(1, [.. "http://ns.adobe.com/xmp/extension/\0"u8, .. Bytes(40, 1)]);

        Read read = ReadSegments(extended, JpegBytes.XmpSegment("<x/>"));

        Assert.AreEqual("<x/>", System.Text.Encoding.UTF8.GetString(read.Metadata.Xmp.Span));
    }

    [TestMethod]
    public void Xmp_PacketAboveTheTextLimit_IsDroppedWithPs1416()
    {
        var limits = new ImageLimits { MaxDecodedTextBytes = 100 };

        Read read = ReadFile(FileWith(JpegBytes.XmpSegment(new string('a', 200))), limits);

        Assert.IsTrue(read.Metadata.Xmp.IsEmpty);
        AssertCodes(read, "PS1416");
    }

    // ---- COM ----

    [TestMethod]
    public void Comments_AreKeptInOrderAndTrimmedOfTrailingNuls()
    {
        Read read = ReadSegments(JpegBytes.Com("first"), JpegBytes.Segment(0xFE, [.. "second"u8, 0, 0]), JpegBytes.Segment(0xFE), JpegBytes.Segment(0xFE, 0, 0), JpegBytes.Com("third"));

        Assert.IsTrue(read.Metadata.Comments.SequenceEqual(["first", "second", "third"]));
    }

    [TestMethod]
    public void Comments_ValidUtf8_IsReadAsUtf8AndOtherBytesAsLatin1()
    {
        // "é" as UTF-8 is C3 A9; a lone E9 is not UTF-8 and is "é" in Latin-1.
        Read read = ReadSegments(JpegBytes.Segment(0xFE, 0x63, 0x61, 0x66, 0xC3, 0xA9), JpegBytes.Segment(0xFE, 0x63, 0x61, 0x66, 0xE9));

        Assert.IsTrue(read.Metadata.Comments.SequenceEqual(["caf\u00E9", "caf\u00E9"]));
    }

    [TestMethod]
    public void Comments_AboveTheTextLimit_AreDroppedWithOnePs1416()
    {
        var limits = new ImageLimits { MaxDecodedTextBytes = 200 };
        byte[][] comments = [.. Enumerable.Range(0, 20).Select(static i => JpegBytes.Com("comment number " + i))];

        Read read = ReadFile(FileWith(comments), limits);

        Assert.IsNotEmpty(read.Metadata.Comments);
        Assert.IsLessThan(20, read.Metadata.Comments.Count);
        AssertCodes(read, "PS1416");
    }

    [TestMethod]
    public void Comments_ManyEmptyOnes_AreNotKept()
    {
        byte[][] comments = [.. Enumerable.Repeat(JpegBytes.Segment(0xFE), 5000)];

        Read read = ReadSegments(comments);

        Assert.IsEmpty(read.Metadata.Comments);
        Assert.IsEmpty(read.Codes);
    }
}
