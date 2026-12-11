// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Packaging.Detection;

/// <summary>
/// The signatures, media types and tables behind <see cref="MediaSniffer"/> (spec 06 section 6.13, FR-PKG-420). Images are decided by
/// <see cref="ImageSniffer"/> of the primitives, whose formats and media types they share.
/// </summary>
internal static class MediaSignatures
{
    /// <summary>The media type of "nothing matched".</summary>
    internal const string OctetStream = "application/octet-stream";

    internal const string Zip = "application/zip";
    internal const string Cfb = "application/x-ole-storage";
    internal const string Pdf = "application/pdf";
    internal const string Rtf = "application/rtf";
    internal const string Ttf = "font/ttf";
    internal const string Otf = "font/otf";
    internal const string FontCollection = "font/collection";
    internal const string Woff = "font/woff";
    internal const string Woff2 = "font/woff2";
    internal const string Eot = "application/vnd.ms-fontobject";
    internal const string Mp3 = "audio/mpeg";
    internal const string Mp4 = "video/mp4";
    internal const string Mp4Audio = "audio/mp4";
    internal const string M4V = "video/x-m4v";
    internal const string QuickTime = "video/quicktime";
    internal const string Wav = "audio/wav";
    internal const string Avi = "video/x-msvideo";
    internal const string Asf = "video/x-ms-asf";
    internal const string Midi = "audio/midi";
    internal const string Ogg = "application/ogg";
    internal const string Flac = "audio/flac";
    internal const string GltfBinary = "model/gltf-binary";

    /// <summary>The most bytes of a header that any signature needs to be confirmed (the EOT magic at offset 34 is the furthest fixed one).</summary>
    internal const int EotMagicOffset = 34;

    /// <summary>ZIP local file header, <c>PK 03 04</c>.</summary>
    internal static ReadOnlySpan<byte> ZipLocalHeader => [0x50, 0x4B, 0x03, 0x04];

    /// <summary>ZIP end of central directory record of an empty archive, <c>PK 05 06</c>.</summary>
    internal static ReadOnlySpan<byte> ZipEmptyArchive => [0x50, 0x4B, 0x05, 0x06];

    /// <summary>The compound file header signature.</summary>
    internal static ReadOnlySpan<byte> CfbHeader => [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    /// <summary>The ASF header object GUID in its file byte order.</summary>
    internal static ReadOnlySpan<byte> AsfHeader => [0x30, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11, 0xA6, 0xD9, 0x00, 0xAA, 0x00, 0x62, 0xCE, 0x6C];

    internal static ReadOnlySpan<byte> PdfHeader => "%PDF-"u8;

    internal static ReadOnlySpan<byte> RtfHeader => "{\\rtf"u8;

    internal static ReadOnlySpan<byte> TrueTypeVersion1 => [0x00, 0x01, 0x00, 0x00];

    internal static ReadOnlySpan<byte> Id3Header => "ID3"u8;

    /// <summary>The MPEG-1 bitrates in kbit/s per layer I, II, III, then MPEG-2 and MPEG-2.5 layer I, then layers II and III (index 1 to 14).</summary>
    private static ReadOnlySpan<ushort> BitratesTable =>
    [
        32, 64, 96, 128, 160, 192, 224, 256, 288, 320, 352, 384, 416, 448,
        32, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 384,
        32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320,
        32, 48, 56, 64, 80, 96, 112, 128, 144, 160, 176, 192, 224, 256,
        8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160,
    ];

    /// <summary>Gets the media type of a brand of an <c>ftyp</c> box that is not an image brand.</summary>
    /// <param name="brand">The four bytes of the major brand.</param>
    /// <param name="confidence">How sure the brand makes the match.</param>
    /// <returns>The media type; <see cref="Mp4"/> with <see cref="DetectionConfidence.Low"/> for a brand that the table does not know.</returns>
    internal static string GetMp4FamilyType(ReadOnlySpan<byte> brand, out DetectionConfidence confidence)
    {
        confidence = DetectionConfidence.Certain;
        if (brand.SequenceEqual("M4A "u8))
        {
            return Mp4Audio;
        }

        if (brand.SequenceEqual("M4V "u8))
        {
            return M4V;
        }

        if (brand.SequenceEqual("qt  "u8))
        {
            return QuickTime;
        }

        if (brand.SequenceEqual("isom"u8) || brand.SequenceEqual("iso2"u8) || brand.SequenceEqual("mp41"u8) || brand.SequenceEqual("mp42"u8)
            || brand.SequenceEqual("avc1"u8) || brand.SequenceEqual("dash"u8))
        {
            return Mp4;
        }

        confidence = DetectionConfidence.Low;
        return Mp4;
    }

    /// <summary>Gets the bitrate in bit/s of an MPEG audio frame header.</summary>
    /// <param name="mpeg1">Whether the frame is MPEG-1.</param>
    /// <param name="layer">The layer, 1 to 3.</param>
    /// <param name="index">The bitrate index, 1 to 14.</param>
    /// <returns>The bitrate in bit/s, or 0 for an index that does not name one.</returns>
    internal static int GetMpegBitrate(bool mpeg1, int layer, int index)
    {
        if (index is < 1 or > 14 || layer is < 1 or > 3)
        {
            return 0;
        }

        int row = mpeg1 ? layer - 1 : (layer == 1 ? 3 : 4);
        return BitratesTable[(row * 14) + index - 1] * 1000;
    }

    /// <summary>Gets the sample rate of an MPEG audio frame header.</summary>
    /// <param name="versionBits">The version bits: 3 for MPEG-1, 2 for MPEG-2, 0 for MPEG-2.5.</param>
    /// <param name="index">The sample-rate index, 0 to 2.</param>
    /// <returns>The sample rate in Hz, or 0 for an index or version that does not name one.</returns>
    internal static int GetMpegSampleRate(int versionBits, int index)
    {
        if (index is < 0 or > 2)
        {
            return 0;
        }

        return versionBits switch
        {
            3 => index switch { 0 => 44_100, 1 => 48_000, _ => 32_000 },
            2 => index switch { 0 => 22_050, 1 => 24_000, _ => 16_000 },
            0 => index switch { 0 => 11_025, 1 => 12_000, _ => 8_000 },
            _ => 0,
        };
    }

    /// <summary>Gets the confidence that the match of an image format deserves.</summary>
    /// <param name="format">The format that <see cref="ImageSniffer.DetectFormat"/> returned.</param>
    /// <returns><see cref="DetectionConfidence.Certain"/> for the formats with a long or multi-field signature, <see cref="DetectionConfidence.Low"/> for PICT, <see cref="DetectionConfidence.High"/> otherwise.</returns>
    internal static DetectionConfidence GetImageConfidence(ImageFormat format)
    {
        return format switch
        {
            ImageFormat.Png or ImageFormat.Gif or ImageFormat.WebP or ImageFormat.Emf or ImageFormat.Avif or ImageFormat.Heic => DetectionConfidence.Certain,
            ImageFormat.Pict => DetectionConfidence.Low,
            _ => DetectionConfidence.High,
        };
    }
}
