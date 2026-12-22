// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Imaging.Codecs.Gif;

/// <summary>
/// The GIF decoder (GIF89a; spec 14 section 4.13, FR-IMG-290..297): GIF87a and GIF89a, interlace, local colour tables, and animation
/// frames composited on a transparent canvas of the logical screen size.
/// </summary>
/// <remarks>The pixels are RGBA. The blocks of the whole file are walked without decoding, then only the frames up to the wanted one.</remarks>
internal sealed class GifDecoder : IImageDecoder
{
    private static DiagnosticLocation Location { get; } = new(PartName: nameof(ImageFormat.Gif));

    /// <inheritdoc />
    public ImageFormat Format => ImageFormat.Gif;

    /// <inheritdoc />
    public RasterImage Decode(Stream data, DecodeRequest request)
    {
        byte[] buffer = CodecSupport.ReadAll(data, request, ImageFormat.Gif, out int length);
        try
        {
            return Decode(buffer.AsSpan(0, length), request);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <inheritdoc />
    public RasterImage Decode(ReadOnlySpan<byte> data, DecodeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (data.Length < 13 || !(data.StartsWith("GIF87a"u8) || data.StartsWith("GIF89a"u8)))
        {
            request.Fail(ImageFormat.Gif, "The data is not a GIF file or ends inside its header.", data.Length);
        }

        int screenWidth = BinaryPrimitives.ReadUInt16LittleEndian(data[6..]);
        int screenHeight = BinaryPrimitives.ReadUInt16LittleEndian(data[8..]);
        int position = 13;
        int globalOffset = 0;
        int globalCount = 0;
        if ((data[10] & 0x80) != 0)
        {
            globalOffset = position;
            globalCount = 2 << (data[10] & 7);
            position += globalCount * 3;
        }

        var frames = new List<Frame>();
        int loopCount = Scan(data, position, frames, request);
        if (frames.Count == 0)
        {
            request.Fail(ImageFormat.Gif, "The data holds no image.", data.Length);
        }

        if (screenWidth == 0 || screenHeight == 0)
        {
            screenWidth = frames[0].Width;
            screenHeight = frames[0].Height;
        }

        if (screenWidth == 0 || screenHeight == 0)
        {
            request.Fail(ImageFormat.Gif, "The logical screen and the first image are empty.", data.Length);
        }

        int target = CodecSupport.SelectFrame(request, ImageFormat.Gif, frames.Count);
        DecodeSize size = request.CheckSize(ImageFormat.Gif, screenWidth, screenHeight, PixelFormat.Rgba32);
        using var context = new DecodeContext(request, ImageFormat.Gif, size, PixelFormat.Rgba32);
        Compose(data, frames, target, globalOffset, globalCount, screenWidth, screenHeight, size.ReductionShift, context);

        RasterImage image = context.Finish();
        try
        {
            var delays = new TimeSpan[frames.Count];
            for (int i = 0; i < delays.Length; i++)
            {
                // Delays of 0 and 1 centisecond play as 10 (FR-IMG-295).
                int delay = frames[i].Delay;
                delays[i] = TimeSpan.FromMilliseconds((delay <= 1 ? 10 : delay) * 10);
            }

            image.SetMetadata(new ImageMetadata { FrameDelays = delays, LoopCount = loopCount });
            return CodecSupport.ApplyPreferredFormat(image, request, ImageFormat.Gif);
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    // Walks the blocks, collects the images and returns the loop count. A block that ends early or is unknown ends the walk.
    private static int Scan(ReadOnlySpan<byte> data, int position, List<Frame> frames, DecodeRequest request)
    {
        int loopCount = 1;
        var control = new Frame { Transparent = -1 };
        while (position < data.Length)
        {
            request.CancellationToken.ThrowIfCancellationRequested();
            byte introducer = data[position++];
            if (introducer == 0x2C)
            {
                if (position + 10 > data.Length)
                {
                    break;
                }

                if (frames.Count >= request.Limits.MaxFrames)
                {
                    request.Reporter.Report(DiagnosticDescriptors.ImageLimitReached, Location, deduplicationKey: "frames");
                    break;
                }

                Frame frame = control;
                frame.Left = BinaryPrimitives.ReadUInt16LittleEndian(data[position..]);
                frame.Top = BinaryPrimitives.ReadUInt16LittleEndian(data[(position + 2)..]);
                frame.Width = BinaryPrimitives.ReadUInt16LittleEndian(data[(position + 4)..]);
                frame.Height = BinaryPrimitives.ReadUInt16LittleEndian(data[(position + 6)..]);
                int packed = data[position + 8];
                position += 9;
                frame.Interlaced = (packed & 0x40) != 0;
                if ((packed & 0x80) != 0)
                {
                    frame.TableOffset = position;
                    frame.TableCount = 2 << (packed & 7);
                    position += frame.TableCount * 3;
                }

                if (position >= data.Length)
                {
                    break;
                }

                frame.DataOffset = position;
                frames.Add(frame);
                control = new Frame { Transparent = -1 };
                position = SkipBlocks(data, position + 1);
            }
            else if (introducer == 0x21 && position < data.Length)
            {
                byte label = data[position++];
                if (label == 0xF9 && position + 5 <= data.Length && data[position] >= 4)
                {
                    int packed = data[position + 1];
                    control.Disposal = (packed >> 2) & 7;
                    control.Delay = BinaryPrimitives.ReadUInt16LittleEndian(data[(position + 2)..]);
                    control.Transparent = (packed & 1) != 0 ? data[position + 4] : -1;
                }
                else if (label == 0xFF && position + 16 <= data.Length && data[position] == 11)
                {
                    ReadOnlySpan<byte> name = data.Slice(position + 1, 11);
                    if ((name.SequenceEqual("NETSCAPE2.0"u8) || name.SequenceEqual("ANIMEXTS1.0"u8)) && data[position + 12] >= 3 && data[position + 13] == 1)
                    {
                        // The field holds the repeats after the first play, 0 for ever (see GifWriter.WriteLoop). PowerPoint
                        // ignores ANIMEXTS1.0 (observed with it); FR-IMG-295 wants it read the same way.
                        int repeats = BinaryPrimitives.ReadUInt16LittleEndian(data[(position + 14)..]);
                        loopCount = repeats == 0 ? 0 : repeats + 1;
                    }
                }
                else if (label == 0x01)
                {
                    // A plain text block uses up the graphic control extension.
                    control = new Frame { Transparent = -1 };
                }

                position = SkipBlocks(data, position);
            }
            else
            {
                break;
            }
        }

        return loopCount;
    }

    private static int SkipBlocks(ReadOnlySpan<byte> data, int position)
    {
        while (position < data.Length)
        {
            int length = data[position];
            position += 1 + length;
            if (length == 0)
            {
                break;
            }
        }

        return position;
    }

    // Draws the frames up to the target on the canvas, which holds one of every 2^shift columns and rows of the screen.
    private static void Compose(
        ReadOnlySpan<byte> data,
        List<Frame> frames,
        int target,
        int globalOffset,
        int globalCount,
        int screenWidth,
        int screenHeight,
        int shift,
        DecodeContext context)
    {
        DecodeRequest request = context.Request;
        using RentedBuffer<byte> workspace = request.RentBuffer<byte>(LzwDecoder.WorkspaceBytes);
        Span<byte> palette = stackalloc byte[256 * 4];
        long work = 0;
        long workLimit = request.Limits.MaxPixels > long.MaxValue / 4 ? long.MaxValue : request.Limits.MaxPixels * 4;
        bool damaged = false;
        bool drawn = false;
        for (int index = 0; index <= target; index++)
        {
            context.CheckCancellation();
            Frame frame = frames[index];
            int visibleWidth = Math.Max(0, Math.Min(frame.Width, screenWidth - frame.Left));
            int visibleHeight = Math.Max(0, Math.Min(frame.Height, screenHeight - frame.Top));

            // The reduced columns and rows that the frame covers.
            int x0 = (frame.Left + (1 << shift) - 1) >> shift;
            int y0 = (frame.Top + (1 << shift) - 1) >> shift;
            int x1 = Math.Min(context.Width, (frame.Left + visibleWidth + (1 << shift) - 1) >> shift);
            int y1 = Math.Min(context.Height, (frame.Top + visibleHeight + (1 << shift) - 1) >> shift);
            int columns = Math.Max(0, x1 - x0);
            int rows = Math.Max(0, y1 - y0);

            // Frames after the first can each cover the screen with next to no data, so their total area has a bound.
            work += (long)visibleWidth * visibleHeight;
            if (index > 0 && work > workLimit)
            {
                request.Reporter.Report(DiagnosticDescriptors.ImageLimitReached, Location, deduplicationKey: "frames");
                break;
            }

            bool restore = frame.Disposal == 3 && index < target && columns > 0 && rows > 0;
            using RentedBuffer<byte> saved = request.RentBuffer<byte>(restore ? columns * rows * 4 : 0);
            if (restore)
            {
                for (int y = 0; y < rows; y++)
                {
                    context.GetRow(y0 + y).Slice(x0 * 4, columns * 4).CopyTo(saved.Span[(y * columns * 4)..]);
                }
            }

            ReadPalette(data, frame.TableCount > 0 ? frame.TableOffset : globalOffset, frame.TableCount > 0 ? frame.TableCount : globalCount, palette);
            bool complete = Draw(data, frame, visibleWidth, visibleHeight, shift, palette, workspace.Span, context, out bool wrote);
            drawn |= wrote || complete;
            damaged |= !complete;

            if (index == target)
            {
                break;
            }

            if (frame.Disposal == 2)
            {
                for (int y = 0; y < rows; y++)
                {
                    context.GetRow(y0 + y).Slice(x0 * 4, columns * 4).Clear();
                }
            }
            else if (restore)
            {
                for (int y = 0; y < rows; y++)
                {
                    saved.Span.Slice(y * columns * 4, columns * 4).CopyTo(context.GetRow(y0 + y)[(x0 * 4)..]);
                }
            }
        }

        if (drawn)
        {
            context.CompleteRows(context.Height);
        }

        if (damaged)
        {
            context.Damaged("The image data ends early or is corrupt.", data.Length);
        }
    }

    private static void ReadPalette(ReadOnlySpan<byte> data, int offset, int count, Span<byte> palette)
    {
        for (int i = 0; i < 256; i++)
        {
            bool present = i < count && offset + (i * 3) + 3 <= data.Length;
            palette[i * 4] = present ? data[offset + (i * 3)] : (byte)0;
            palette[(i * 4) + 1] = present ? data[offset + (i * 3) + 1] : (byte)0;
            palette[(i * 4) + 2] = present ? data[offset + (i * 3) + 2] : (byte)0;
            palette[(i * 4) + 3] = 255;
        }
    }

    // Decodes the rows of a frame and draws the visible ones; returns false when the data ends before the rows that are needed.
    private static bool Draw(
        ReadOnlySpan<byte> data,
        Frame frame,
        int visibleWidth,
        int visibleHeight,
        int shift,
        ReadOnlySpan<byte> palette,
        Span<byte> workspace,
        DecodeContext context,
        out bool wrote)
    {
        wrote = false;
        if (visibleWidth == 0 || visibleHeight == 0)
        {
            return true;
        }

        var decoder = new LzwDecoder(data[(frame.DataOffset + 1)..], data[frame.DataOffset], workspace);
        using RentedBuffer<byte> line = context.Request.RentBuffer<byte>(frame.Width);
        Span<byte> indices = line.Span[..frame.Width];
        int mask = (1 << shift) - 1;
        int pass = 0;
        int row = 0;
        for (int i = 0; i < frame.Height; i++)
        {
            if ((i & 63) == 0)
            {
                context.CheckCancellation();
            }

            if (!frame.Interlaced && i >= visibleHeight)
            {
                break;
            }

            int read = decoder.Read(indices);
            int y = frame.Top + row;
            if (row < visibleHeight && (y & mask) == 0)
            {
                Span<byte> target = context.GetRow(y >> shift);
                for (int x = (-frame.Left) & mask; x < Math.Min(read, visibleWidth); x += mask + 1)
                {
                    int value = indices[x];
                    if (value != frame.Transparent)
                    {
                        palette.Slice(value * 4, 4).CopyTo(target[(((frame.Left + x) >> shift) * 4)..]);
                    }
                }
            }

            wrote |= read > 0;
            if (read < indices.Length)
            {
                return false;
            }

            row = frame.Interlaced ? NextRow(ref pass, row, frame.Height) : row + 1;
        }

        return true;
    }

    // The four passes of GIF89a appendix E: every 8th row from 0 and from 4, every 4th from 2, every 2nd from 1.
    private static int NextRow(ref int pass, int row, int height)
    {
        row += pass switch { 0 => 8, 1 => 8, 2 => 4, _ => 2 };
        while (row >= height && pass < 3)
        {
            pass++;
            row = pass switch { 1 => 4, 2 => 2, _ => 1 };
        }

        return row;
    }

    private struct Frame
    {
        public int Left;
        public int Top;
        public int Width;
        public int Height;
        public bool Interlaced;
        public int TableOffset;
        public int TableCount;
        public int DataOffset;
        public int Transparent;
        public int Delay;
        public int Disposal;
    }
}
