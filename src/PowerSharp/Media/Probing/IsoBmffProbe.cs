// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;

namespace PowerSharp.Media;

/// <summary>
/// ISO base media files (ISO/IEC 14496-12): <c>moov/mvhd</c> for the duration, each <c>trak</c> with <c>tkhd</c>, <c>mdhd</c>, <c>hdlr</c>, <c>stsd</c> and <c>stts</c> for sizes, codecs and the frame
/// rate. <c>moov</c> is found by seeking over the boxes before it, also at the end of the file. The nesting is fixed and the number of boxes and table entries is bounded.
/// </summary>
internal static class IsoBmffProbe
{
    private const int MaxBoxes = 10_000;
    private const int MaxTimeEntries = 4096;

    internal static MediaProbeInfo Read(ProbeSource source)
    {
        var walk = new Walk(source);
        foreach (Box box in walk.Children(0, source.Length))
        {
            if (box.Type == "moov")
            {
                ReadMovie(walk, box);
                return walk.Info with { IsPartial = walk.IsPartial };
            }
        }

        return walk.Info with { IsPartial = true };
    }

    private static void ReadMovie(Walk walk, Box movie)
    {
        foreach (Box box in walk.Children(movie.Start, movie.End))
        {
            if (box.Type == "mvhd" && TryReadTimes(walk, box, out uint scale, out ulong duration))
            {
                walk.Info = walk.Info with { Duration = MediaProbe.Duration(duration, scale) };
            }
            else if (box.Type == "trak")
            {
                ReadTrack(walk, box);
            }
        }
    }

    // mvhd and mdhd: version, flags, two times, the timescale and the duration, whose all-ones value means unknown.
    private static bool TryReadTimes(Walk walk, Box box, out uint scale, out ulong duration)
    {
        scale = 0;
        duration = 0;
        Span<byte> data = stackalloc byte[32];
        int length = (int)Math.Min(data.Length, box.End - box.Start);
        if (length < 20 || !walk.Read(box.Start, data[..length]) || data[0] > 1 || (data[0] == 1 && length < 32))
        {
            walk.IsPartial = true;
            return false;
        }

        bool isLong = data[0] == 1;
        scale = BinaryPrimitives.ReadUInt32BigEndian(data[(isLong ? 20 : 12)..]);
        duration = isLong ? BinaryPrimitives.ReadUInt64BigEndian(data[24..]) : BinaryPrimitives.ReadUInt32BigEndian(data[16..]);
        if (duration == (isLong ? ulong.MaxValue : uint.MaxValue))
        {
            duration = 0;
        }

        return true;
    }

    private static void ReadTrack(Walk walk, Box track)
    {
        uint width = 0;
        uint height = 0;
        Box? media = null;
        Span<byte> size = stackalloc byte[8];
        Span<byte> handlerData = stackalloc byte[12];
        foreach (Box box in walk.Children(track.Start, track.End))
        {
            if (box.Type == "tkhd")
            {
                // The last two fields are the width and the height as 16.16 numbers.
                if (box.End - box.Start >= 84 && walk.Read(box.End - size.Length, size))
                {
                    width = BinaryPrimitives.ReadUInt32BigEndian(size) >> 16;
                    height = BinaryPrimitives.ReadUInt32BigEndian(size[4..]) >> 16;
                }
                else
                {
                    walk.IsPartial = true;
                }
            }
            else if (box.Type == "mdia")
            {
                media = box;
            }
        }

        if (media is not { } mediaBox)
        {
            return;
        }

        string handler = string.Empty;
        uint scale = 0;
        Box? information = null;
        foreach (Box box in walk.Children(mediaBox.Start, mediaBox.End))
        {
            if (box.Type == "mdhd")
            {
                _ = TryReadTimes(walk, box, out scale, out _);
            }
            else if (box.Type == "hdlr")
            {
                if (box.End - box.Start >= handlerData.Length && walk.Read(box.Start, handlerData))
                {
                    handler = MediaProbe.FourCc(handlerData[8..]);
                }
            }
            else if (box.Type == "minf")
            {
                information = box;
            }
        }

        // The first track of each kind is described.
        bool isVideo = handler == "vide" && walk.Info.VideoCodec is null;
        bool isAudio = handler == "soun" && walk.Info.AudioCodec is null;
        if ((!isVideo && !isAudio) || information is not { } informationBox)
        {
            return;
        }

        if (isVideo)
        {
            walk.Info = walk.Info with { VideoWidth = MediaProbe.Size(width), VideoHeight = MediaProbe.Size(height) };
        }

        foreach (Box table in walk.Children(informationBox.Start, informationBox.End))
        {
            if (table.Type != "stbl")
            {
                continue;
            }

            foreach (Box box in walk.Children(table.Start, table.End))
            {
                if (box.Type == "stsd")
                {
                    ReadDescription(walk, box, isVideo);
                }
                else if (box.Type == "stts" && isVideo)
                {
                    ReadFrameRate(walk, box, scale);
                }
            }
        }
    }

    // stsd: version and flags, the number of entries, then the entries, each a box whose type is the codec. A sample entry starts with six reserved bytes and a data reference index.
    private static void ReadDescription(Walk walk, Box box, bool isVideo)
    {
        Span<byte> data = stackalloc byte[44];
        int length = (int)Math.Min(data.Length, box.End - box.Start);
        if (length < 16 || !walk.Read(box.Start, data[..length]))
        {
            walk.IsPartial = true;
            return;
        }

        string codec = MediaProbe.FourCc(data[12..]);
        if (isVideo)
        {
            walk.Info = walk.Info with { VideoCodec = codec };

            // VisualSampleEntry: width and height after sixteen more bytes. They stand in for a track header without a size.
            if (length >= 44)
            {
                walk.Info = walk.Info with
                {
                    VideoWidth = walk.Info.VideoWidth ?? MediaProbe.Size(BinaryPrimitives.ReadUInt16BigEndian(data[40..])),
                    VideoHeight = walk.Info.VideoHeight ?? MediaProbe.Size(BinaryPrimitives.ReadUInt16BigEndian(data[42..])),
                };
            }
        }
        else
        {
            walk.Info = walk.Info with { AudioCodec = codec };

            // AudioSampleEntry: eight reserved bytes, the channel count, the sample size, four bytes and the rate as a 16.16 number.
            if (length >= 44)
            {
                ushort channels = BinaryPrimitives.ReadUInt16BigEndian(data[32..]);
                walk.Info = walk.Info with
                {
                    AudioChannels = channels > 0 ? channels : null,
                    AudioSampleRate = MediaProbe.Size(BinaryPrimitives.ReadUInt32BigEndian(data[40..]) >> 16),
                };
            }
        }
    }

    // stts: pairs of a number of samples and the duration of each, in the media timescale.
    private static void ReadFrameRate(Walk walk, Box box, uint scale)
    {
        Span<byte> data = stackalloc byte[8];
        if (box.End - box.Start < data.Length || !walk.Read(box.Start, data))
        {
            walk.IsPartial = true;
            return;
        }

        uint count = BinaryPrimitives.ReadUInt32BigEndian(data[4..]);
        if (count is 0 or > MaxTimeEntries || count * 8L > box.End - box.Start - 8)
        {
            return;
        }

        byte[] entries = new byte[count * 8];
        if (!walk.Read(box.Start + 8, entries))
        {
            walk.IsPartial = true;
            return;
        }

        double samples = 0;
        double ticks = 0;
        for (int i = 0; i < entries.Length; i += 8)
        {
            uint number = BinaryPrimitives.ReadUInt32BigEndian(entries.AsSpan(i));
            samples += number;
            ticks += (double)number * BinaryPrimitives.ReadUInt32BigEndian(entries.AsSpan(i + 4));
        }

        if (ticks > 0 && scale > 0)
        {
            walk.Info = walk.Info with { FrameRate = samples * scale / ticks };
        }
    }

    // The data of a box: after its header, up to its end.
    private readonly record struct Box(string Type, long Start, long End);

    private sealed class Walk(ProbeSource source)
    {
        private int _boxes;

        public MediaProbeInfo Info { get; set; } = new();

        public bool IsPartial { get; set; }

        public bool Read(long offset, Span<byte> buffer)
        {
            return source.TryRead(offset, buffer);
        }

        // Box header: a 32-bit size and a type; size 1 is followed by a 64-bit size, size 0 runs to the end. A box beyond its container is cut there.
        public System.Collections.Generic.IEnumerable<Box> Children(long start, long end)
        {
            byte[] header = new byte[16];
            long position = start;
            while (position <= end - 8)
            {
                if (++_boxes > MaxBoxes || !source.TryRead(position, header.AsSpan(0, 8)))
                {
                    IsPartial = true;
                    yield break;
                }

                ulong size = BinaryPrimitives.ReadUInt32BigEndian(header);
                int headerLength = 8;
                if (size == 1)
                {
                    if (!source.TryRead(position + 8, header.AsSpan(8, 8)))
                    {
                        IsPartial = true;
                        yield break;
                    }

                    size = BinaryPrimitives.ReadUInt64BigEndian(header.AsSpan(8));
                    headerLength = 16;
                }
                else if (size == 0)
                {
                    size = (ulong)(end - position);
                }

                if (size < (ulong)headerLength)
                {
                    IsPartial = true;
                    yield break;
                }

                long next = end;
                if (size <= (ulong)(end - position))
                {
                    next = position + (long)size;
                }
                else
                {
                    IsPartial = true;
                }

                string type = MediaProbe.FourCc(header.AsSpan(4, 4));
                if (position + headerLength <= next)
                {
                    yield return new Box(type, position + headerLength, next);
                }

                position = next;
            }
        }
    }
}
