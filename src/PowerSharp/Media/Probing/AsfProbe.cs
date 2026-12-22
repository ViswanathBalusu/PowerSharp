// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;

namespace PowerSharp.Media;

/// <summary>
/// ASF files (Microsoft, Advanced Systems Format specification): the File Properties Object for the duration (play duration in 100 ns less the preroll in milliseconds) and each Stream Properties Object
/// for the audio format (a <c>WAVEFORMATEX</c>) or the video size and compression.
/// </summary>
internal static class AsfProbe
{
    private const int ObjectHeaderLength = 24;
    private const int MaxObjects = 1000;

    internal static ReadOnlySpan<byte> HeaderObject => [0x30, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11, 0xA6, 0xD9, 0x00, 0xAA, 0x00, 0x62, 0xCE, 0x6C];

    private static ReadOnlySpan<byte> FileProperties => [0xA1, 0xDC, 0xAB, 0x8C, 0x47, 0xA9, 0xCF, 0x11, 0x8E, 0xE4, 0x00, 0xC0, 0x0C, 0x20, 0x53, 0x65];

    private static ReadOnlySpan<byte> StreamProperties => [0x91, 0x07, 0xDC, 0xB7, 0xB7, 0xA9, 0xCF, 0x11, 0x8E, 0xE6, 0x00, 0xC0, 0x0C, 0x20, 0x53, 0x65];

    private static ReadOnlySpan<byte> AudioMedia => [0x40, 0x9E, 0x69, 0xF8, 0x4D, 0x5B, 0xCF, 0x11, 0xA8, 0xFD, 0x00, 0x80, 0x5F, 0x5C, 0x44, 0x2B];

    private static ReadOnlySpan<byte> VideoMedia => [0xC0, 0xEF, 0x19, 0xBC, 0x4D, 0x5B, 0xCF, 0x11, 0xA8, 0xFD, 0x00, 0x80, 0x5F, 0x5C, 0x44, 0x2B];

    internal static MediaProbeInfo Read(ProbeSource source)
    {
        var info = new MediaProbeInfo();
        Span<byte> header = stackalloc byte[30];
        if (!source.TryRead(0, header))
        {
            return info with { IsPartial = true };
        }

        bool isPartial = false;
        bool hasFile = false;
        ulong headerSize = BinaryPrimitives.ReadUInt64LittleEndian(header[16..]);
        long end = headerSize <= (ulong)source.Length ? (long)headerSize : source.Length;
        isPartial |= headerSize > (ulong)source.Length;
        long position = header.Length;
        Span<byte> data = stackalloc byte[128];
        for (int count = 0; position <= end - ObjectHeaderLength; count++)
        {
            if (count == MaxObjects || !source.TryRead(position, data[..ObjectHeaderLength]))
            {
                isPartial = true;
                break;
            }

            ulong size = BinaryPrimitives.ReadUInt64LittleEndian(data[16..]);
            if (size < ObjectHeaderLength || size > (ulong)(end - position))
            {
                isPartial = true;
                break;
            }

            bool isFile = data.StartsWith(FileProperties);
            if (isFile || data.StartsWith(StreamProperties))
            {
                int length = (int)Math.Min(size, (ulong)data.Length);
                if (!source.TryRead(position, data[..length]))
                {
                    isPartial = true;
                    break;
                }

                if (isFile && length >= 92)
                {
                    // Play duration at 64, preroll at 80, flags at 88; the broadcast flag makes the duration invalid.
                    ulong play = BinaryPrimitives.ReadUInt64LittleEndian(data[64..]);
                    ulong preroll = BinaryPrimitives.ReadUInt64LittleEndian(data[80..]);
                    bool isBroadcast = (BinaryPrimitives.ReadUInt32LittleEndian(data[88..]) & 1) != 0;
                    double seconds = (play / 10_000_000.0) - (preroll / 1000.0);
                    info = info with { Duration = isBroadcast ? null : MediaProbe.Duration(seconds, 1) };
                    hasFile = true;
                }
                else if (!isFile && length >= 78)
                {
                    info = ReadStream(info, data[..length]);
                }
                else
                {
                    isPartial = true;
                }
            }

            position += (long)size;
        }

        return info with { IsPartial = isPartial || !hasFile };
    }

    // Stream type at 24; the type-specific data starts at 78.
    private static MediaProbeInfo ReadStream(MediaProbeInfo info, ReadOnlySpan<byte> data)
    {
        ReadOnlySpan<byte> type = data.Slice(24, 16);
        ReadOnlySpan<byte> specific = data[78..];
        if (type.SequenceEqual(AudioMedia) && info.AudioCodec is null && specific.Length >= 8)
        {
            return MediaProbe.WithWaveFormat(info, specific);
        }

        // Encoded width and height, a flag byte, the format size, then a BITMAPINFOHEADER whose compression is at 16.
        if (type.SequenceEqual(VideoMedia) && info.VideoWidth is null && specific.Length >= 8)
        {
            info = info with
            {
                VideoWidth = MediaProbe.Size(BinaryPrimitives.ReadUInt32LittleEndian(specific)),
                VideoHeight = MediaProbe.Size(BinaryPrimitives.ReadUInt32LittleEndian(specific[4..])),
                VideoCodec = specific.Length >= 31 ? MediaProbe.FourCc(specific[27..]) : null,
            };
        }

        return info;
    }
}
