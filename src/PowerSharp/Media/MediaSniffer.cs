// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Linq;

namespace PowerSharp.Media;

/// <summary>What the first bytes of an audio or video file say about it.</summary>
/// <param name="Kind">Sound or video.</param>
/// <param name="ContentType">The content type of the media part.</param>
/// <param name="Extension">The file extension without the dot.</param>
internal readonly record struct MediaSignature(MediaKind Kind, string ContentType, string Extension);

/// <summary>
/// Recognizes audio and video containers by their signatures (spec 15 section 6.1, FR-MED-003, FR-MED-004). It looks at a prefix of the data only, never reads past it and decodes nothing.
/// </summary>
internal static class MediaSniffer
{
    /// <summary>The number of bytes to give to <see cref="Detect"/>: enough for the headers that say whether a container has video.</summary>
    internal const int PrefixLength = 64 * 1024;

    private const int AsfHeaderLength = 30;
    private const int AsfObjectLength = 24;
    private const int OggHeaderLength = 27;

    // The content types and extensions of one container. A caller that names one of them says more than the signature, which cannot tell M4V from MP4.
    private static readonly ImmutableArray<(string[] Types, string[] Extensions)> s_containers =
    [
        (["video/mp4", "audio/mp4", "video/quicktime", "video/x-m4v", "audio/x-m4a", "video/3gpp", "audio/3gpp"], ["mp4", "m4v", "m4a", "m4b", "mov", "qt", "3gp"]),
        (["audio/wav", "audio/x-wav", "audio/wave", "audio/vnd.wave"], ["wav"]),
        (["video/avi", "video/x-msvideo", "video/msvideo"], ["avi"]),
        (["video/x-ms-wmv", "audio/x-ms-wma", "video/x-ms-asf"], ["wmv", "wma", "asf"]),
        (["audio/mpeg", "audio/mp3", "audio/mpeg3"], ["mp3", "mp2", "mpga"]),
        (["video/mpeg", "video/mpg"], ["mpeg", "mpg", "mpe"]),
        (["audio/ogg", "video/ogg"], ["ogg", "oga", "ogv", "opus"]),
        (["audio/flac", "audio/x-flac"], ["flac"]),
        (["audio/aiff", "audio/x-aiff"], ["aiff", "aif", "aifc"]),
        (["audio/midi", "audio/mid", "audio/x-midi"], ["mid", "midi"]),
    ];

    private static ReadOnlySpan<byte> AsfHeader => [0x30, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11, 0xA6, 0xD9, 0x00, 0xAA, 0x00, 0x62, 0xCE, 0x6C];

    private static ReadOnlySpan<byte> AsfStreamProperties => [0x91, 0x07, 0xDC, 0xB7, 0xB7, 0xA9, 0xCF, 0x11, 0x8E, 0xE6, 0x00, 0xC0, 0x0C, 0x20, 0x53, 0x65];

    private static ReadOnlySpan<byte> AsfAudioStream => [0x40, 0x9E, 0x69, 0xF8, 0x4D, 0x5B, 0xCF, 0x11, 0xA8, 0xFD, 0x00, 0x80, 0x5F, 0x5C, 0x44, 0x2B];

    /// <summary>Recognizes the container of audio or video data.</summary>
    /// <param name="data">The start of the data, or all of it; <see cref="PrefixLength"/> bytes are enough.</param>
    /// <returns>The signature, or <see langword="null"/> when the data is not a recognized audio or video container.</returns>
    internal static MediaSignature? Detect(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 12 && data[4..].StartsWith("ftyp"u8))
        {
            return DetectIsoBaseMedia(data.Slice(8, 4));
        }

        if (data.Length >= 12 && data.StartsWith("RIFF"u8))
        {
            return data[8..].StartsWith("WAVE"u8) ? new MediaSignature(MediaKind.Audio, "audio/wav", "wav")
                : data[8..].StartsWith("AVI "u8) ? new MediaSignature(MediaKind.Video, "video/avi", "avi")
                : null;
        }

        if (data.Length >= 12 && data.StartsWith("FORM"u8))
        {
            return data[8..].StartsWith("AIFF"u8) || data[8..].StartsWith("AIFC"u8) ? new MediaSignature(MediaKind.Audio, "audio/aiff", "aiff") : null;
        }

        if (data.StartsWith(AsfHeader))
        {
            return IsAsfAudioOnly(data) ? new MediaSignature(MediaKind.Audio, "audio/x-ms-wma", "wma") : new MediaSignature(MediaKind.Video, "video/x-ms-wmv", "wmv");
        }

        if (data.StartsWith((ReadOnlySpan<byte>)[0x00, 0x00, 0x01, 0xBA]))
        {
            return new MediaSignature(MediaKind.Video, "video/mpeg", "mpeg");
        }

        if (data.StartsWith("OggS"u8))
        {
            return HasTheora(data) ? new MediaSignature(MediaKind.Video, "video/ogg", "ogv") : new MediaSignature(MediaKind.Audio, "audio/ogg", "ogg");
        }

        if (data.StartsWith("fLaC"u8))
        {
            return new MediaSignature(MediaKind.Audio, "audio/flac", "flac");
        }

        if (data.StartsWith("MThd"u8))
        {
            return new MediaSignature(MediaKind.Audio, "audio/midi", "mid");
        }

        return data.StartsWith("ID3"u8) || IsMpegAudioFrame(data) ? new MediaSignature(MediaKind.Audio, "audio/mpeg", "mp3") : null;
    }

    /// <summary>Decides the content type and extension of added media (FR-MED-003, FR-MED-004).</summary>
    /// <param name="data">The start of the data.</param>
    /// <param name="contentType">The content type that the caller gives, or <see langword="null"/>.</param>
    /// <param name="extension">The extension that the caller gives, without the dot, or <see langword="null"/>.</param>
    /// <returns>
    /// What the signature says, with the type and extension of the caller when they name the same container; the values of the caller for data without a known signature; or
    /// <see langword="null"/> for such data without a content type.
    /// </returns>
    internal static (string ContentType, string? Extension)? Describe(ReadOnlySpan<byte> data, string? contentType, string? extension)
    {
        if (Detect(data) is not { } signature)
        {
            return string.IsNullOrEmpty(contentType) ? null : (contentType, extension ?? ExtensionOf(contentType));
        }

        (string[] types, string[] extensions) = s_containers.First(container => container.Types.Contains(signature.ContentType));
        bool hasExtension = extension is not null && extensions.Contains(extension, StringComparer.OrdinalIgnoreCase);
        if (contentType is not null && types.Contains(contentType, StringComparer.OrdinalIgnoreCase))
        {
            return (contentType, hasExtension ? extension : ExtensionOf(contentType) ?? signature.Extension);
        }

        // Without a type, the extension tells the members of a container apart that the signature gives one name.
        return hasExtension ? (TypeOf(extension!) ?? signature.ContentType, extension) : (signature.ContentType, signature.Extension);
    }

    private static string? ExtensionOf(string contentType)
    {
        return contentType.ToUpperInvariant() switch
        {
            "VIDEO/MP4" => "mp4",
            "VIDEO/X-M4V" => "m4v",
            "AUDIO/MP4" or "AUDIO/X-M4A" => "m4a",
            "VIDEO/QUICKTIME" => "mov",
            "VIDEO/3GPP" or "AUDIO/3GPP" => "3gp",
            "AUDIO/WAV" or "AUDIO/X-WAV" or "AUDIO/WAVE" or "AUDIO/VND.WAVE" => "wav",
            "VIDEO/AVI" or "VIDEO/X-MSVIDEO" or "VIDEO/MSVIDEO" => "avi",
            "VIDEO/X-MS-WMV" => "wmv",
            "AUDIO/X-MS-WMA" => "wma",
            "VIDEO/X-MS-ASF" => "asf",
            "AUDIO/MPEG" or "AUDIO/MP3" or "AUDIO/MPEG3" => "mp3",
            "VIDEO/MPEG" or "VIDEO/MPG" => "mpeg",
            "AUDIO/OGG" => "ogg",
            "VIDEO/OGG" => "ogv",
            "AUDIO/FLAC" or "AUDIO/X-FLAC" => "flac",
            "AUDIO/AIFF" or "AUDIO/X-AIFF" => "aiff",
            "AUDIO/MIDI" or "AUDIO/MID" or "AUDIO/X-MIDI" => "mid",
            _ => null,
        };
    }

    private static string? TypeOf(string extension)
    {
        return extension.ToUpperInvariant() switch
        {
            "MP4" or "M4V" => "video/mp4",
            "M4A" or "M4B" => "audio/mp4",
            "MOV" or "QT" => "video/quicktime",
            "WMV" => "video/x-ms-wmv",
            "WMA" => "audio/x-ms-wma",
            _ => null,
        };
    }

    // ISO/IEC 14496-12 section 4.3: the major brand of the ftyp box.
    private static MediaSignature? DetectIsoBaseMedia(ReadOnlySpan<byte> brand)
    {
        if (brand.SequenceEqual("qt  "u8))
        {
            return new MediaSignature(MediaKind.Video, "video/quicktime", "mov");
        }

        if (brand.SequenceEqual("M4A "u8) || brand.SequenceEqual("M4B "u8) || brand.SequenceEqual("M4P "u8))
        {
            return new MediaSignature(MediaKind.Audio, "audio/mp4", "m4a");
        }

        // The same box starts still images (ISO/IEC 23008-12 and AVIF).
        bool isImage = brand.StartsWith("hei"u8) || brand.StartsWith("hev"u8) || brand.StartsWith("avi"u8) || brand.SequenceEqual("mif1"u8) || brand.SequenceEqual("msf1"u8);
        return isImage ? null : new MediaSignature(MediaKind.Video, "video/mp4", "mp4");
    }

    // ASF header object: 16-byte GUID, 8-byte size, 4-byte count, 2 reserved bytes; then objects with a GUID, a size and data. A stream properties object starts with the GUID of its stream type.
    private static bool IsAsfAudioOnly(ReadOnlySpan<byte> data)
    {
        bool hasAudio = false;
        int position = AsfHeaderLength;
        while (position <= data.Length - AsfObjectLength)
        {
            ReadOnlySpan<byte> item = data[position..];
            ulong size = BinaryPrimitives.ReadUInt64LittleEndian(item[16..]);
            if (item.StartsWith(AsfStreamProperties) && item.Length >= AsfObjectLength + 16)
            {
                if (!item[AsfObjectLength..].StartsWith(AsfAudioStream))
                {
                    return false;
                }

                hasAudio = true;
            }

            if (size < AsfObjectLength || size > (ulong)item.Length)
            {
                break;
            }

            position += (int)size;
        }

        return hasAudio;
    }

    // RFC 3533: the first page of every logical stream comes before any other page and starts with the identification of its codec.
    private static bool HasTheora(ReadOnlySpan<byte> data)
    {
        while (data.Length >= OggHeaderLength && data.StartsWith("OggS"u8) && (data[5] & 2) != 0)
        {
            int segments = data[26];
            if (data.Length < OggHeaderLength + segments)
            {
                return false;
            }

            int length = 0;
            foreach (byte segment in data.Slice(OggHeaderLength, segments))
            {
                length += segment;
            }

            ReadOnlySpan<byte> page = data[(OggHeaderLength + segments)..];
            if (page.StartsWith((ReadOnlySpan<byte>)[0x80, (byte)'t', (byte)'h', (byte)'e', (byte)'o', (byte)'r', (byte)'a']))
            {
                return true;
            }

            if (length >= page.Length)
            {
                return false;
            }

            data = page[length..];
        }

        return false;
    }

    // ISO/IEC 11172-3 section 2.4.1.3: 11 set bits, version, layer, protection, bit rate and sampling rate. Layer I and the reserved values are refused, because a UTF-16 byte order mark has them.
    private static bool IsMpegAudioFrame(ReadOnlySpan<byte> data)
    {
        return data.Length >= 4
            && data[0] == 0xFF
            && (data[1] & 0xE0) == 0xE0
            && (data[1] & 0x18) != 0x08
            && (data[1] & 0x06) is 0x02 or 0x04
            && (data[2] & 0xF0) != 0xF0
            && (data[2] & 0x0C) != 0x0C;
    }
}
