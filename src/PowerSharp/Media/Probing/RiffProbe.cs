// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;

namespace PowerSharp.Media;

/// <summary>
/// RIFF files: WAVE (<c>fmt </c> with a <c>WAVEFORMATEX</c>, and the size of <c>data</c>) and AVI (<c>avih</c>, and <c>strh</c> with <c>strf</c> of each stream; Microsoft, AVI RIFF file reference).
/// Chunks are padded to words. The lists are walked in one flat loop that is bounded.
/// </summary>
internal static class RiffProbe
{
    private const int MaxChunks = 10_000;

    internal static MediaProbeInfo Read(ProbeSource source)
    {
        Span<byte> header = stackalloc byte[12];
        if (!source.TryRead(0, header))
        {
            return new MediaProbeInfo { IsPartial = true };
        }

        bool isWave = header[8..].SequenceEqual("WAVE"u8);
        if (!isWave && !header[8..].SequenceEqual("AVI "u8))
        {
            return new MediaProbeInfo { IsPartial = true };
        }

        var info = new MediaProbeInfo();
        bool isPartial = false;
        uint bytesPerSecond = 0;
        long dataLength = -1;
        uint streamType = 0;
        bool hasHeader = false;
        Span<byte> chunk = stackalloc byte[8];
        Span<byte> data = stackalloc byte[56];
        long end = 8L + BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
        if (end > source.Length)
        {
            isPartial = true;
            end = source.Length;
        }

        long position = 12;
        for (int count = 0; position <= end - chunk.Length; count++)
        {
            if (count == MaxChunks || !source.TryRead(position, chunk))
            {
                isPartial = true;
                break;
            }

            uint size = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);
            long start = position + chunk.Length;
            long available = Math.Min(size, end - start);
            isPartial |= available < size;
            if (chunk.StartsWith("LIST"u8))
            {
                // The header lists of AVI are entered; the movie data is passed over.
                if (available >= 4 && source.TryRead(start, data[..4]) && (data.StartsWith("hdrl"u8) || data.StartsWith("strl"u8)))
                {
                    position = start + 4;
                    continue;
                }
            }
            else
            {
                int length = (int)Math.Min(available, data.Length);
                if (isWave && chunk.StartsWith("data"u8))
                {
                    dataLength = available;
                }
                else if ((isWave && chunk.StartsWith("fmt "u8) && length >= 12) || (!isWave && (chunk.StartsWith("avih"u8) || chunk.StartsWith("strh"u8) || chunk.StartsWith("strf"u8))))
                {
                    if (!source.TryRead(start, data[..length]))
                    {
                        isPartial = true;
                        break;
                    }

                    if (isWave)
                    {
                        info = MediaProbe.WithWaveFormat(info, data);
                        bytesPerSecond = BinaryPrimitives.ReadUInt32LittleEndian(data[8..]);
                        hasHeader = true;
                    }
                    else if (chunk.StartsWith("avih"u8) && length >= 40)
                    {
                        // AVIMAINHEADER: microseconds per frame, then total frames, width and height.
                        uint perFrame = BinaryPrimitives.ReadUInt32LittleEndian(data);
                        uint frames = BinaryPrimitives.ReadUInt32LittleEndian(data[16..]);
                        info = info with
                        {
                            Duration = MediaProbe.Duration((double)perFrame * frames, 1_000_000),
                            VideoWidth = MediaProbe.Size(BinaryPrimitives.ReadUInt32LittleEndian(data[32..])),
                            VideoHeight = MediaProbe.Size(BinaryPrimitives.ReadUInt32LittleEndian(data[36..])),
                        };
                        hasHeader = true;
                    }
                    else if (chunk.StartsWith("strh"u8) && length >= 28)
                    {
                        // AVISTREAMHEADER: type, handler, and at 20 the scale and the rate.
                        streamType = BinaryPrimitives.ReadUInt32LittleEndian(data);
                        uint scale = BinaryPrimitives.ReadUInt32LittleEndian(data[20..]);
                        uint rate = BinaryPrimitives.ReadUInt32LittleEndian(data[24..]);
                        if (data.StartsWith("vids"u8))
                        {
                            info = info with
                            {
                                FrameRate = scale > 0 && rate > 0 ? (double)rate / scale : info.FrameRate,
                                VideoCodec = MediaProbe.FourCc(data[4..]),
                            };
                        }
                    }
                    else if (chunk.StartsWith("strf"u8))
                    {
                        if (streamType == BinaryPrimitives.ReadUInt32LittleEndian("auds"u8) && length >= 8)
                        {
                            info = MediaProbe.WithWaveFormat(info, data);
                        }
                        else if (streamType == BinaryPrimitives.ReadUInt32LittleEndian("vids"u8) && length >= 20 && BinaryPrimitives.ReadUInt32LittleEndian(data[16..]) != 0)
                        {
                            // BITMAPINFOHEADER: the compression is the codec, more exact than the handler.
                            info = info with { VideoCodec = MediaProbe.FourCc(data[16..]) };
                        }
                    }
                }
            }

            position = start + size + (size & 1);
        }

        if (isWave && bytesPerSecond > 0 && dataLength >= 0)
        {
            info = info with { Duration = MediaProbe.Duration(dataLength, bytesPerSecond) };
        }

        return info with { IsPartial = isPartial || !hasHeader || (isWave && dataLength < 0) };
    }
}
