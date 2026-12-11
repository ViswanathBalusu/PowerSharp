// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Packaging.Detection;

/// <summary>
/// The outcome of <see cref="MediaSniffer.Sniff"/>: a media type and how sure the sniffer is.
/// </summary>
/// <param name="MediaType">The media type, or <c>application/octet-stream</c> when no signature matched.</param>
/// <param name="Confidence">
/// <see cref="DetectionConfidence.Certain"/> for a long or multi-field signature, <see cref="DetectionConfidence.High"/> for a complete
/// short signature, and <see cref="DetectionConfidence.Low"/> for a weak or unconfirmable one, and with <c>application/octet-stream</c>
/// for no match (FR-PKG-421).
/// </param>
public readonly record struct SniffResult(string MediaType, DetectionConfidence Confidence)
{
    /// <summary>Gets a value that tells whether a signature matched, that is, the media type is not <c>application/octet-stream</c>.</summary>
    public bool IsMatch => !string.Equals(MediaType, MediaSignatures.OctetStream, StringComparison.Ordinal);
}

/// <summary>
/// Identifies a file by its signature (FR-PKG-420, spec 06 section 6.13): images, fonts, audio, video, glTF, PDF, RTF, ZIP and compound
/// files. It reads at most 4 KiB, never throws and never allocates (FR-PKG-421). Images and their media types are the ones of
/// <see cref="ImageSniffer"/>.
/// </summary>
public static class MediaSniffer
{
    /// <summary>The most bytes of the header that the sniffer looks at (4 KiB).</summary>
    public const int MaxBytes = 4096;

    private static readonly SniffResult s_noMatch = new(MediaSignatures.OctetStream, DetectionConfidence.Low);

    /// <summary>Identifies a file from its first bytes.</summary>
    /// <param name="header">The first bytes of the file; bytes beyond <see cref="MaxBytes"/> are ignored.</param>
    /// <returns>
    /// The media type and the confidence; <c>application/octet-stream</c> with <see cref="DetectionConfidence.Low"/> when nothing matches,
    /// including a header that is truncated before its signature is complete.
    /// </returns>
    public static SniffResult Sniff(ReadOnlySpan<byte> header)
    {
        if (header.Length > MaxBytes)
        {
            header = header.Slice(0, MaxBytes);
        }

        if (header.Length < 4)
        {
            return s_noMatch;
        }

        if (TryExact(header, out SniffResult result))
        {
            return result;
        }

        ImageFormat image = ImageSniffer.DetectFormat(header);
        if (image != ImageFormat.Unknown)
        {
            return new SniffResult(ImageSniffer.GetContentType(image), MediaSignatures.GetImageConfidence(image));
        }

        if (TryIsoBaseMedia(header, out result) || TryMpegAudio(header, out result))
        {
            return result;
        }

        return s_noMatch;
    }

    // The signatures that are a fixed tag at a fixed place.
    private static bool TryExact(ReadOnlySpan<byte> header, out SniffResult result)
    {
        if (header.StartsWith(MediaSignatures.ZipLocalHeader) || header.StartsWith(MediaSignatures.ZipEmptyArchive))
        {
            result = new SniffResult(MediaSignatures.Zip, DetectionConfidence.High);
        }
        else if (header.StartsWith(MediaSignatures.CfbHeader))
        {
            result = new SniffResult(MediaSignatures.Cfb, DetectionConfidence.Certain);
        }
        else if (header.StartsWith(MediaSignatures.PdfHeader))
        {
            result = new SniffResult(MediaSignatures.Pdf, DetectionConfidence.High);
        }
        else if (header.StartsWith(MediaSignatures.RtfHeader))
        {
            result = new SniffResult(MediaSignatures.Rtf, DetectionConfidence.High);
        }
        else if (header.StartsWith(MediaSignatures.AsfHeader))
        {
            result = new SniffResult(MediaSignatures.Asf, DetectionConfidence.Certain);
        }
        else if (header.StartsWith("MThd"u8))
        {
            result = new SniffResult(MediaSignatures.Midi, DetectionConfidence.High);
        }
        else if (header.StartsWith("OggS"u8))
        {
            result = new SniffResult(MediaSignatures.Ogg, DetectionConfidence.High);
        }
        else if (header.StartsWith("fLaC"u8))
        {
            result = new SniffResult(MediaSignatures.Flac, DetectionConfidence.High);
        }
        else if (header.StartsWith("glTF"u8))
        {
            result = new SniffResult(MediaSignatures.GltfBinary, DetectionConfidence.High);
        }
        else if (header.StartsWith("wOFF"u8))
        {
            result = new SniffResult(MediaSignatures.Woff, DetectionConfidence.High);
        }
        else if (header.StartsWith("wOF2"u8))
        {
            result = new SniffResult(MediaSignatures.Woff2, DetectionConfidence.High);
        }
        else if (TryId3(header, out result) || TryFont(header, out result) || TryRiff(header, out result) || TryEot(header, out result))
        {
            return true;
        }
        else
        {
            result = s_noMatch;
            return false;
        }

        return true;
    }

    // ID3v2: the tag, a version byte 2 to 4 and a revision byte, neither 0xFF. A header cut off before them keeps the tag but is only weak.
    private static bool TryId3(ReadOnlySpan<byte> header, out SniffResult result)
    {
        result = s_noMatch;
        if (!header.StartsWith(MediaSignatures.Id3Header))
        {
            return false;
        }

        if (header.Length < 5)
        {
            result = new SniffResult(MediaSignatures.Mp3, DetectionConfidence.Low);
            return true;
        }

        if (header[3] is < 2 or > 4 || header[4] == 0xFF)
        {
            return false;
        }

        result = new SniffResult(MediaSignatures.Mp3, DetectionConfidence.High);
        return true;
    }

    // TrueType, OpenType and font collections. The tags 'true' and 'OTTO' and the version 0x00010000 are followed by the table directory
    // header: its search range and entry selector must follow from the table count. A header cut off before that is weak (and the
    // generic 0x00010000 is not a match at all).
    private static bool TryFont(ReadOnlySpan<byte> header, out SniffResult result)
    {
        result = s_noMatch;
        bool trueType = header.StartsWith(MediaSignatures.TrueTypeVersion1) || header.StartsWith("true"u8);
        bool openType = header.StartsWith("OTTO"u8);
        if (trueType || openType)
        {
            string type = openType ? MediaSignatures.Otf : MediaSignatures.Ttf;
            if (header.Length < 12)
            {
                if (!header.StartsWith(MediaSignatures.TrueTypeVersion1))
                {
                    result = new SniffResult(type, DetectionConfidence.Low);
                    return true;
                }

                return false;
            }

            int tables = BinaryPrimitives.ReadUInt16BigEndian(header.Slice(4, 2));
            if (!IsTableDirectory(tables, BinaryPrimitives.ReadUInt16BigEndian(header.Slice(6, 2)), BinaryPrimitives.ReadUInt16BigEndian(header.Slice(8, 2))))
            {
                return false;
            }

            result = new SniffResult(type, DetectionConfidence.Certain);
            return true;
        }

        if (header.StartsWith("ttcf"u8))
        {
            if (header.Length >= 12)
            {
                uint version = BinaryPrimitives.ReadUInt32BigEndian(header.Slice(4, 4));
                uint fonts = BinaryPrimitives.ReadUInt32BigEndian(header.Slice(8, 4));
                if ((version != 0x0001_0000u && version != 0x0002_0000u) || fonts == 0)
                {
                    return false;
                }

                result = new SniffResult(MediaSignatures.FontCollection, DetectionConfidence.Certain);
                return true;
            }

            result = new SniffResult(MediaSignatures.FontCollection, DetectionConfidence.Low);
            return true;
        }

        return false;
    }

    private static bool IsTableDirectory(int tables, int searchRange, int entrySelector)
    {
        if (tables is < 1 or > 1024 || entrySelector > 10)
        {
            return false;
        }

        // entrySelector = floor(log2(tables)) and searchRange = 16 * 2^entrySelector.
        int log2 = 31 - int.LeadingZeroCount(tables);
        return entrySelector == log2 && searchRange == 16 << log2;
    }

    // RIFF with the form types WAVE, AVI (and RMID, a MIDI file in a RIFF wrapper). WEBP is an image and is left to the image sniffer.
    private static bool TryRiff(ReadOnlySpan<byte> header, out SniffResult result)
    {
        result = s_noMatch;
        if (header.Length < 12 || !header.StartsWith("RIFF"u8))
        {
            return false;
        }

        ReadOnlySpan<byte> form = header.Slice(8, 4);
        if (form.SequenceEqual("WAVE"u8))
        {
            result = new SniffResult(MediaSignatures.Wav, DetectionConfidence.Certain);
        }
        else if (form.SequenceEqual("AVI "u8))
        {
            result = new SniffResult(MediaSignatures.Avi, DetectionConfidence.Certain);
        }
        else if (form.SequenceEqual("RMID"u8))
        {
            result = new SniffResult(MediaSignatures.Midi, DetectionConfidence.Certain);
        }
        else
        {
            return false;
        }

        return true;
    }

    // Embedded OpenType: EOTSize and FontDataSize, the version, flags, and the magic number 0x504C at offset 34.
    private static bool TryEot(ReadOnlySpan<byte> header, out SniffResult result)
    {
        result = s_noMatch;
        if (header.Length < MediaSignatures.EotMagicOffset + 2)
        {
            return false;
        }

        uint size = BinaryPrimitives.ReadUInt32LittleEndian(header);
        uint version = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(8, 4));
        ushort magic = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(MediaSignatures.EotMagicOffset, 2));
        if (magic != 0x504C || size < 82 || (version != 0x0001_0000u && version != 0x0002_0001u && version != 0x0002_0002u))
        {
            return false;
        }

        result = new SniffResult(MediaSignatures.Eot, DetectionConfidence.High);
        return true;
    }

    // The MP4 family: an ftyp box whose size is at least 16 (or 1 for a 64-bit size, or 0 for "to the end"), then the major brand.
    // The image brands (avif, heic and mif1) have been taken by the image sniffer by now.
    private static bool TryIsoBaseMedia(ReadOnlySpan<byte> header, out SniffResult result)
    {
        result = s_noMatch;
        if (header.Length < 12 || !header.Slice(4, 4).SequenceEqual("ftyp"u8))
        {
            return false;
        }

        uint size = BinaryPrimitives.ReadUInt32BigEndian(header);
        if (size is not (0 or 1) && size < 16)
        {
            return false;
        }

        string type = MediaSignatures.GetMp4FamilyType(header.Slice(8, 4), out DetectionConfidence confidence);
        result = new SniffResult(type, confidence);
        return true;
    }

    // MPEG audio without an ID3 tag: a frame header with the sync word and valid fields. The frame length that the header implies
    // locates the next header, which confirms the match; a file that ends before it (or a window that does) leaves the match weak.
    private static bool TryMpegAudio(ReadOnlySpan<byte> header, out SniffResult result)
    {
        result = s_noMatch;
        if (!TryReadMpegFrame(header, out int frameLength, out int signature))
        {
            return false;
        }

        if (frameLength + 4 > header.Length)
        {
            result = new SniffResult(MediaSignatures.Mp3, DetectionConfidence.Low);
            return true;
        }

        if (!TryReadMpegFrame(header.Slice(frameLength), out _, out int next) || next != signature)
        {
            return false;
        }

        result = new SniffResult(MediaSignatures.Mp3, DetectionConfidence.High);
        return true;
    }

    // signature holds the fields that stay the same from frame to frame: version, layer and sample rate.
    private static bool TryReadMpegFrame(ReadOnlySpan<byte> frame, out int frameLength, out int signature)
    {
        frameLength = 0;
        signature = 0;
        if (frame.Length < 4 || frame[0] != 0xFF || (frame[1] & 0xE0) != 0xE0)
        {
            return false;
        }

        int versionBits = (frame[1] >> 3) & 3;
        int layerBits = (frame[1] >> 1) & 3;
        if (versionBits == 1 || layerBits == 0)
        {
            return false;
        }

        bool mpeg1 = versionBits == 3;
        int layer = 4 - layerBits;
        int bitrate = MediaSignatures.GetMpegBitrate(mpeg1, layer, frame[2] >> 4);
        int sampleRate = MediaSignatures.GetMpegSampleRate(versionBits, (frame[2] >> 2) & 3);
        if (bitrate == 0 || sampleRate == 0)
        {
            return false;
        }

        int padding = (frame[2] >> 1) & 1;
        frameLength = layer == 1
            ? (((12 * bitrate / sampleRate) + padding) * 4)
            : (((layer == 3 && !mpeg1 ? 72 : 144) * bitrate / sampleRate) + padding);
        signature = (versionBits << 16) | (layerBits << 8) | ((frame[2] >> 2) & 3);
        return frameLength >= 4;
    }
}
