// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace PowerSharp.Imaging.Codecs.WebP;

/// <summary>The chunks of a WebP file (RFC 9649, section 2). Every range lies inside the data.</summary>
internal sealed class WebPContainer
{
    private const int HeaderBytes = 12;
    private const byte AlphaFlag = 0x10;
    private const byte AnimationFlag = 0x02;

    private WebPContainer()
    {
    }

    /// <summary>Gets the canvas size of the extended format, or zeros for a simple file.</summary>
    internal int CanvasWidth { get; private set; }

    internal int CanvasHeight { get; private set; }

    internal byte Flags { get; private set; }

    internal bool IsAnimated => (Flags & AnimationFlag) != 0;

    internal bool HasAlphaFlag => (Flags & AlphaFlag) != 0;

    /// <summary>Gets the image of a still file.</summary>
    internal Frame Still { get; private set; }

    internal List<Frame> Frames { get; } = [];

    internal Range IccProfile { get; private set; }

    internal Range Exif { get; private set; }

    internal int LoopCount { get; private set; } = 1;

    /// <summary>Reads the chunks, or returns <see langword="null"/> and the reason.</summary>
    /// <param name="data">The whole file.</param>
    /// <param name="maxFrames">The most frames that are read.</param>
    /// <param name="error">The reason of a failure.</param>
    /// <param name="framesDropped">Whether frames beyond the limit were left out.</param>
    internal static WebPContainer? Read(ReadOnlySpan<byte> data, int maxFrames, out string? error, out bool framesDropped)
    {
        error = null;
        framesDropped = false;
        if (data.Length < HeaderBytes || !data.StartsWith("RIFF"u8) || !data[8..].StartsWith("WEBP"u8))
        {
            error = "The data is not a WebP file or ends inside its header.";
            return null;
        }

        // Data after the size of the RIFF header is ignored; a size beyond the data means a truncated file.
        int end = (int)Math.Min(data.Length, 8L + BinaryPrimitives.ReadUInt32LittleEndian(data[4..]));
        var result = new WebPContainer();
        Frame still = default;
        int position = HeaderBytes;
        while (TryReadChunk(data, ref position, end, out ReadOnlySpan<byte> name, out Range body))
        {
            ReadOnlySpan<byte> content = data[body];
            if (name.SequenceEqual("VP8X"u8) && content.Length >= 10)
            {
                result.Flags = content[0];
                result.CanvasWidth = 1 + Read24(content[4..]);
                result.CanvasHeight = 1 + Read24(content[7..]);
            }
            else if (name.SequenceEqual("ICCP"u8))
            {
                result.IccProfile = body;
            }
            else if (name.SequenceEqual("EXIF"u8))
            {
                result.Exif = body;
            }
            else if (name.SequenceEqual("ANIM"u8) && content.Length >= 6)
            {
                result.LoopCount = BinaryPrimitives.ReadUInt16LittleEndian(content[4..]);
            }
            else if (name.SequenceEqual("ANMF"u8) && content.Length >= 16 && result.IsAnimated)
            {
                if (result.Frames.Count >= maxFrames)
                {
                    framesDropped = true;
                    continue;
                }

                var frame = new Frame
                {
                    X = 2 * Read24(content),
                    Y = 2 * Read24(content[3..]),
                    Width = 1 + Read24(content[6..]),
                    Height = 1 + Read24(content[9..]),
                    Duration = Read24(content[12..]),
                    Dispose = (content[15] & 1) != 0,
                    Overwrite = (content[15] & 2) != 0,
                };
                (int start, int length) = body.GetOffsetAndLength(data.Length);
                int inner = start + 16;
                while (TryReadChunk(data, ref inner, start + length, out ReadOnlySpan<byte> part, out Range partBody))
                {
                    Take(ref frame, part, partBody);
                }

                result.Frames.Add(frame);
            }
            else
            {
                Take(ref still, name, body);
            }
        }

        result.Still = still;
        if (result.IsAnimated ? result.Frames.Count == 0 : !still.HasBitstream)
        {
            error = "The data holds no image.";
            return null;
        }

        return result;
    }

    private static int Read24(ReadOnlySpan<byte> data)
    {
        return data[0] | (data[1] << 8) | (data[2] << 16);
    }

    private static void Take(ref Frame frame, ReadOnlySpan<byte> name, Range body)
    {
        if (name.SequenceEqual("ALPH"u8))
        {
            if (!frame.HasBitstream)
            {
                frame.Alpha = body;
                frame.HasAlphaChunk = true;
            }
        }
        else if (!frame.HasBitstream && (name.SequenceEqual("VP8 "u8) || name.SequenceEqual("VP8L"u8)))
        {
            frame.Bitstream = body;
            frame.HasBitstream = true;
            frame.Lossless = name[3] == (byte)'L';
        }
    }

    // A chunk that the data cuts off is returned with the bytes that are there; the bitstream decoders notice what is missing.
    private static bool TryReadChunk(ReadOnlySpan<byte> data, ref int position, int end, out ReadOnlySpan<byte> name, out Range body)
    {
        name = default;
        body = default;
        if (position > end - 8)
        {
            return false;
        }

        name = data.Slice(position, 4);
        uint size = BinaryPrimitives.ReadUInt32LittleEndian(data[(position + 4)..]);
        int start = position + 8;
        int length = (int)Math.Min(size, (uint)(end - start));
        body = start..(start + length);
        position = (int)Math.Min(end, start + (long)size + (size & 1));
        return true;
    }

    /// <summary>One image of the file, with its place on the canvas when the file is animated.</summary>
    internal struct Frame
    {
        internal int X;
        internal int Y;
        internal int Width;
        internal int Height;
        internal int Duration;
        internal bool Dispose;
        internal bool Overwrite;
        internal bool HasBitstream;
        internal bool Lossless;
        internal bool HasAlphaChunk;
        internal Range Bitstream;
        internal Range Alpha;
    }
}
