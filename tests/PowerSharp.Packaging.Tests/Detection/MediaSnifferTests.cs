// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Packaging.Detection;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Detection;

/// <summary>
/// Tests of <see cref="MediaSniffer"/> (T06.06.05, FR-PKG-420, FR-PKG-421): one minimal sample per signature of spec 06 section 6.13,
/// every truncation of every sample, look-alike prefixes that must not match, and the 4 KiB bound.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-420")]
[Requirement("FR-PKG-421")]
public sealed class MediaSnifferTests
{
    private const string OctetStream = "application/octet-stream";

    /// <summary>Gets one minimal sample per format: name, bytes, expected media type and the lowest acceptable confidence.</summary>
    public static IEnumerable<object[]> Samples()
    {
        yield return Row("png", Join(Bytes(0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A), Zeros(24)), "image/png", DetectionConfidence.Certain);
        yield return Row("jpeg", Join(Bytes(0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10), Ascii("JFIF\0"), Zeros(16)), "image/jpeg", DetectionConfidence.High);
        yield return Row("gif87a", Join(Ascii("GIF87a"), Zeros(16)), "image/gif", DetectionConfidence.Certain);
        yield return Row("gif89a", Join(Ascii("GIF89a"), Zeros(16)), "image/gif", DetectionConfidence.Certain);
        yield return Row("bmp", Bmp(40), "image/bmp", DetectionConfidence.High);
        yield return Row("tiff-little-endian", Join(Bytes(0x49, 0x49, 0x2A, 0x00, 0x08, 0, 0, 0), Zeros(16)), "image/tiff", DetectionConfidence.High);
        yield return Row("tiff-big-endian", Join(Bytes(0x4D, 0x4D, 0x00, 0x2A, 0, 0, 0, 0x08), Zeros(16)), "image/tiff", DetectionConfidence.High);
        yield return Row("bigtiff-little-endian", Join(Bytes(0x49, 0x49, 0x2B, 0x00, 0x08, 0x00, 0x00, 0x00), Zeros(16)), "image/tiff", DetectionConfidence.High);
        yield return Row("bigtiff-big-endian", Join(Bytes(0x4D, 0x4D, 0x00, 0x2B, 0x00, 0x08, 0x00, 0x00), Zeros(16)), "image/tiff", DetectionConfidence.High);
        yield return Row("ico", Icon(), "image/x-icon", DetectionConfidence.High);
        yield return Row("webp", Join(Ascii("RIFF"), Bytes(0x1A, 0, 0, 0), Ascii("WEBPVP8 "), Zeros(16)), "image/webp", DetectionConfidence.Certain);
        yield return Row("avif", Ftyp("avif", "mif1", "miaf"), "image/avif", DetectionConfidence.Certain);
        yield return Row("heic", Ftyp("heic", "mif1", "heic"), "image/heic", DetectionConfidence.Certain);
        yield return Row("emf", Emf(), "image/x-emf", DetectionConfidence.Certain);
        yield return Row("wmf-placeable", Join(Bytes(0xD7, 0xCD, 0xC6, 0x9A), Zeros(20)), "image/x-wmf", DetectionConfidence.High);
        yield return Row("wmf-standard", Join(Bytes(0x01, 0x00, 0x09, 0x00, 0x00, 0x03), Zeros(20)), "image/x-wmf", DetectionConfidence.High);
        yield return Row("svg", Ascii("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1\" height=\"1\"/>"), "image/svg+xml", DetectionConfidence.High);
        yield return Row("svg-with-declaration", Ascii("<?xml version=\"1.0\"?>\n<svg xmlns=\"http://www.w3.org/2000/svg\"/>"), "image/svg+xml", DetectionConfidence.High);
        yield return Row("pdf", Ascii("%PDF-1.7\n%âã"), "application/pdf", DetectionConfidence.High);
        yield return Row("truetype", Font(Bytes(0x00, 0x01, 0x00, 0x00), 2), "font/ttf", DetectionConfidence.Certain);
        yield return Row("truetype-true-tag", Font(Ascii("true"), 5), "font/ttf", DetectionConfidence.Certain);
        yield return Row("opentype", Font(Ascii("OTTO"), 9), "font/otf", DetectionConfidence.Certain);
        yield return Row("font-collection", Join(Ascii("ttcf"), Bytes(0x00, 0x01, 0x00, 0x00, 0, 0, 0, 2), Zeros(16)), "font/collection", DetectionConfidence.Certain);
        yield return Row("woff", Join(Ascii("wOFF"), Bytes(0x00, 0x01, 0x00, 0x00), Zeros(40)), "font/woff", DetectionConfidence.High);
        yield return Row("woff2", Join(Ascii("wOF2"), Bytes(0x00, 0x01, 0x00, 0x00), Zeros(40)), "font/woff2", DetectionConfidence.High);
        yield return Row("eot", Eot(0x0002_0001), "application/vnd.ms-fontobject", DetectionConfidence.High);
        yield return Row("eot-version-1", Eot(0x0001_0000), "application/vnd.ms-fontobject", DetectionConfidence.High);
        yield return Row("mp3-id3", Join(Ascii("ID3"), Bytes(0x04, 0x00, 0x00), Zeros(16)), "audio/mpeg", DetectionConfidence.High);
        yield return Row("mp3-frames", Mp3Frames(2), "audio/mpeg", DetectionConfidence.High);
        yield return Row("mp4-isom", Ftyp("isom", "isom", "mp42"), "video/mp4", DetectionConfidence.Certain);
        yield return Row("mp4-mp41", Ftyp("mp41", "isom"), "video/mp4", DetectionConfidence.Certain);
        yield return Row("mp4-mp42", Ftyp("mp42", "isom"), "video/mp4", DetectionConfidence.Certain);
        yield return Row("m4a", Ftyp("M4A ", "isom"), "audio/mp4", DetectionConfidence.Certain);
        yield return Row("m4v", Ftyp("M4V ", "isom"), "video/x-m4v", DetectionConfidence.Certain);
        yield return Row("quicktime", Ftyp("qt  ", "qt  "), "video/quicktime", DetectionConfidence.Certain);
        yield return Row("wav", Join(Ascii("RIFF"), Bytes(0x24, 0, 0, 0), Ascii("WAVEfmt "), Zeros(16)), "audio/wav", DetectionConfidence.Certain);
        yield return Row("avi", Join(Ascii("RIFF"), Bytes(0x24, 0, 0, 0), Ascii("AVI LIST"), Zeros(16)), "video/x-msvideo", DetectionConfidence.Certain);
        yield return Row("asf", Join(Bytes(0x30, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11, 0xA6, 0xD9, 0x00, 0xAA, 0x00, 0x62, 0xCE, 0x6C), Zeros(16)), "video/x-ms-asf", DetectionConfidence.Certain);
        yield return Row("midi", Join(Ascii("MThd"), Bytes(0, 0, 0, 6, 0, 1, 0, 2, 0x01, 0xE0)), "audio/midi", DetectionConfidence.High);
        yield return Row("ogg", Join(Ascii("OggS"), Bytes(0x00, 0x02), Zeros(20)), "application/ogg", DetectionConfidence.High);
        yield return Row("flac", Join(Ascii("fLaC"), Bytes(0x00, 0x00, 0x00, 0x22), Zeros(16)), "audio/flac", DetectionConfidence.High);
        yield return Row("zip", Join(Bytes(0x50, 0x4B, 0x03, 0x04), Zeros(26)), "application/zip", DetectionConfidence.High);
        yield return Row("zip-empty-archive", Join(Bytes(0x50, 0x4B, 0x05, 0x06), Zeros(18)), "application/zip", DetectionConfidence.High);
        yield return Row("cfb", Join(Bytes(0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1), Zeros(504)), "application/x-ole-storage", DetectionConfidence.Certain);
        yield return Row("gltf-binary", Join(Ascii("glTF"), Bytes(2, 0, 0, 0, 0x20, 0, 0, 0)), "model/gltf-binary", DetectionConfidence.High);
        yield return Row("rtf", Ascii("{\\rtf1\\ansi\\deff0 {\\fonttbl}}"), "application/rtf", DetectionConfidence.High);
    }

    /// <summary>Gets inputs that start like a format but are not one: name and bytes.</summary>
    public static IEnumerable<object[]> LookAlikes()
    {
        yield return Look("zip-central-directory-header", Join(Bytes(0x50, 0x4B, 0x01, 0x02), Zeros(40)));
        yield return Look("zip-spanned-marker", Join(Bytes(0x50, 0x4B, 0x07, 0x08), Zeros(40)));
        yield return Look("bmp-with-implausible-header-size", Bmp(7));
        yield return Look("jpeg-without-third-marker-byte", Join(Bytes(0xFF, 0xD8, 0x00, 0xE0), Zeros(20)));
        yield return Look("gif-with-wrong-version", Join(Ascii("GIF90a"), Zeros(20)));
        yield return Look("pdf-with-wrong-magic", Ascii("%PDX-1.7 and some more bytes"));
        yield return Look("rtf-with-wrong-magic", Ascii("{\\rtx1\\ansi and some more bytes"));
        yield return Look("riff-with-unknown-form", Join(Ascii("RIFF"), Bytes(0x24, 0, 0, 0), Ascii("ACONLIST"), Zeros(8)));
        yield return Look("riff-without-form-type", Join(Ascii("RIFF"), Bytes(0x24, 0, 0, 0)));
        yield return Look("id3-with-impossible-version", Join(Ascii("ID3"), Bytes(0x09, 0x00, 0x00), Zeros(16)));
        yield return Look("mpeg-sync-with-reserved-sample-rate", Join(Bytes(0xFF, 0xFB, 0x9C, 0x00), Zeros(40)));
        yield return Look("mpeg-sync-with-reserved-layer", Join(Bytes(0xFF, 0xF9, 0x90, 0x00), Zeros(40)));
        yield return Look("mpeg-sync-whose-second-frame-is-missing", Join(Bytes(0xFF, 0xFB, 0x90, 0x00), Zeros(500)));
        yield return Look("truetype-version-with-implausible-table-count", Join(Bytes(0x00, 0x01, 0x00, 0x00, 0xFF, 0xFF, 0x00, 0x10, 0x00, 0x00, 0x00, 0x00), Zeros(16)));
        yield return Look("truetype-version-with-wrong-search-range", Join(Bytes(0x00, 0x01, 0x00, 0x00, 0x00, 0x02, 0x00, 0x21, 0x00, 0x01, 0x00, 0x00), Zeros(16)));
        yield return Look("opentype-tag-with-zero-tables", Join(Ascii("OTTO"), Bytes(0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00), Zeros(16)));
        yield return Look("font-collection-with-bad-version", Join(Ascii("ttcf"), Bytes(0x00, 0x09, 0x00, 0x00, 0, 0, 0, 1), Zeros(16)));
        yield return Look("ogg-with-wrong-tag", Join(Ascii("OggX"), Zeros(20)));
        yield return Look("ftyp-box-too-small", Join(Bytes(0, 0, 0, 8), Ascii("ftypisom"), Zeros(8)));
        yield return Look("eot-with-wrong-magic", EotWithMagic(0x0002_0001, 0x1234));
        yield return Look("eot-with-unknown-version", Eot(0x0007_0000));
        yield return Look("text", Ascii("Hello, world. This is plain text without any signature."));
        yield return Look("zeros", Zeros(64));
        yield return Look("utf16-text-with-bom-and-space", Join(Bytes(0xFF, 0xFE), Encoding.Unicode.GetBytes(" <html><body>text that goes on long enough to be longer than a frame</body></html>")));
    }

    [TestMethod]
    [DynamicData(nameof(Samples))]
    public void Sniff_MinimalSample_ReturnsItsMediaTypeWithTheConfidenceItDeserves(string name, byte[] sample, string mediaType, DetectionConfidence minimum)
    {
        SniffResult result = MediaSniffer.Sniff(sample);

        Assert.AreEqual(mediaType, result.MediaType, name);
        Assert.IsTrue(result.IsMatch, name);
        Assert.IsTrue(result.Confidence >= minimum, name + ": " + result.Confidence);
    }

    [TestMethod]
    [DynamicData(nameof(Samples))]
    public void Sniff_EveryTruncationOfASample_NeverThrowsAndNeverChangesTheMediaType(string name, byte[] sample, string mediaType, DetectionConfidence minimum)
    {
        _ = minimum;
        for (int length = 0; length < sample.Length; length++)
        {
            SniffResult result = MediaSniffer.Sniff(sample.AsSpan(0, length));

            if (result.IsMatch)
            {
                Assert.AreEqual(mediaType, result.MediaType, name + " truncated to " + length);
            }
            else
            {
                Assert.AreEqual(DetectionConfidence.Low, result.Confidence, name + " truncated to " + length);
            }
        }
    }

    [TestMethod]
    [DynamicData(nameof(LookAlikes))]
    public void Sniff_LookAlikePrefix_ReturnsOctetStreamWithLowConfidence(string name, byte[] bytes)
    {
        SniffResult result = MediaSniffer.Sniff(bytes);

        Assert.AreEqual(OctetStream, result.MediaType, name);
        Assert.AreEqual(DetectionConfidence.Low, result.Confidence, name);
        Assert.IsFalse(result.IsMatch, name);
    }

    [TestMethod]
    public void Sniff_Empty_ReturnsOctetStreamWithLowConfidence()
    {
        SniffResult result = MediaSniffer.Sniff([]);

        Assert.AreEqual(new SniffResult(OctetStream, DetectionConfidence.Low), result);
    }

    [TestMethod]
    public void Sniff_RandomBytes_NeverThrows()
    {
        var random = new Random(20261211);
        byte[] buffer = new byte[6000];
        for (int round = 0; round < 500; round++)
        {
            random.NextBytes(buffer);
            int length = random.Next(0, buffer.Length + 1);

            SniffResult result = MediaSniffer.Sniff(buffer.AsSpan(0, length));

            Assert.IsFalse(string.IsNullOrEmpty(result.MediaType));
        }
    }

    [TestMethod]
    public void Sniff_SignatureBeyondFourKilobytes_IsNotLookedAt()
    {
        // A PNG signature after 4 KiB of text is not a PNG, and the sniffer would not have read it either way.
        byte[] data = Join(Ascii(new string('x', MediaSniffer.MaxBytes)), Bytes(0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A));

        Assert.AreEqual(OctetStream, MediaSniffer.Sniff(data).MediaType);
        Assert.AreEqual(4096, MediaSniffer.MaxBytes);
    }

    [TestMethod]
    public void Sniff_SvgWhoseRootStartsBeyondFourKilobytes_IsNotSvg()
    {
        byte[] data = Join(Ascii("<!-- " + new string('a', MediaSniffer.MaxBytes) + " -->"), Ascii("<svg xmlns=\"http://www.w3.org/2000/svg\"/>"));

        Assert.AreEqual(OctetStream, MediaSniffer.Sniff(data).MediaType);
    }

    [TestMethod]
    public void Sniff_Mp3WithTwoFrames_IsHighAndWithOneVisibleFrameIsLow()
    {
        Assert.AreEqual(DetectionConfidence.High, MediaSniffer.Sniff(Mp3Frames(2)).Confidence);
        Assert.AreEqual(DetectionConfidence.Low, MediaSniffer.Sniff(Mp3Frames(2).AsSpan(0, 300)).Confidence);
        Assert.AreEqual("audio/mpeg", MediaSniffer.Sniff(Mp3Frames(2).AsSpan(0, 300)).MediaType);
    }

    [TestMethod]
    public void Sniff_UnknownFtypBrand_IsMp4WithLowConfidence()
    {
        SniffResult result = MediaSniffer.Sniff(Ftyp("zzzz", "zzzz"));

        Assert.AreEqual("video/mp4", result.MediaType);
        Assert.AreEqual(DetectionConfidence.Low, result.Confidence);
    }

    [TestMethod]
    public void Sniff_ImageBrandsInAnFtypBox_AreImagesAndNotVideo()
    {
        foreach ((string brand, string type) in new[] { ("avif", "image/avif"), ("avis", "image/avif"), ("heic", "image/heic"), ("heix", "image/heic"), ("mif1", "image/heic") })
        {
            Assert.AreEqual(type, MediaSniffer.Sniff(Ftyp(brand, brand)).MediaType, brand);
        }
    }

    [TestMethod]
    public void SniffResult_IsMatch_FollowsTheMediaType()
    {
        Assert.IsTrue(new SniffResult("image/png", DetectionConfidence.Certain).IsMatch);
        Assert.IsFalse(new SniffResult(OctetStream, DetectionConfidence.Low).IsMatch);
    }

    private static object[] Row(string name, byte[] bytes, string mediaType, DetectionConfidence minimum)
    {
        return [name, bytes, mediaType, minimum];
    }

    private static object[] Look(string name, byte[] bytes)
    {
        return [name, bytes];
    }

    private static byte[] Bytes(params int[] values)
    {
        return [.. values.Select(static value => (byte)value)];
    }

    private static byte[] Ascii(string text)
    {
        return Encoding.Latin1.GetBytes(text);
    }

    private static byte[] Zeros(int count)
    {
        return new byte[count];
    }

    private static byte[] Join(params byte[][] parts)
    {
        return [.. parts.SelectMany(static part => part)];
    }

    private static byte[] Bmp(uint dibHeaderSize)
    {
        byte[] data = new byte[54];
        data[0] = (byte)'B';
        data[1] = (byte)'M';
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(2), 54);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(10), 54);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(14), dibHeaderSize);
        return data;
    }

    private static byte[] Icon()
    {
        byte[] data = new byte[22 + 8];
        data[2] = 1;
        data[4] = 1;
        data[6] = 16;
        data[7] = 16;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(10), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(12), 32);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(14), 8);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(18), 22);
        return data;
    }

    private static byte[] Emf()
    {
        byte[] data = new byte[88];
        BinaryPrimitives.WriteUInt32LittleEndian(data, 1);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), 88);
        Ascii(" EMF").CopyTo(data, 40);
        return data;
    }

    // An ISO base media file type box: size, 'ftyp', the major brand, the minor version and the compatible brands.
    private static byte[] Ftyp(string major, params string[] compatible)
    {
        int size = 16 + (4 * compatible.Length);
        byte[] data = new byte[size];
        BinaryPrimitives.WriteUInt32BigEndian(data, (uint)size);
        Ascii("ftyp").CopyTo(data, 4);
        Ascii(major).CopyTo(data, 8);
        for (int i = 0; i < compatible.Length; i++)
        {
            Ascii(compatible[i]).CopyTo(data, 16 + (4 * i));
        }

        return data;
    }

    // An sfnt header with a consistent table directory header: the search range and entry selector that follow from the table count.
    private static byte[] Font(byte[] tag, int tables)
    {
        byte[] data = new byte[12 + 64];
        tag.CopyTo(data, 0);
        int log2 = 31 - int.LeadingZeroCount(tables);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(4), (ushort)tables);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(6), (ushort)(16 << log2));
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(8), (ushort)log2);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(10), (ushort)((tables * 16) - (16 << log2)));
        return data;
    }

    private static byte[] Eot(uint version)
    {
        return EotWithMagic(version, 0x504C);
    }

    private static byte[] EotWithMagic(uint version, ushort magic)
    {
        byte[] data = new byte[120];
        BinaryPrimitives.WriteUInt32LittleEndian(data, (uint)data.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(8), version);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(34), magic);
        return data;
    }

    // MPEG-1 layer III at 128 kbit/s and 44.1 kHz: a frame is 417 bytes.
    private static byte[] Mp3Frames(int frames)
    {
        const int FrameLength = 417;
        byte[] data = new byte[(FrameLength * (frames - 1)) + 4 + 40];
        for (int i = 0; i < frames; i++)
        {
            data[FrameLength * i] = 0xFF;
            data[(FrameLength * i) + 1] = 0xFB;
            data[(FrameLength * i) + 2] = 0x90;
        }

        return data;
    }
}
