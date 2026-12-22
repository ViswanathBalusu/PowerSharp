// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.IO;
using PowerSharp.Imaging.Codecs.Png;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.WebP;

/// <summary>Decodes WebP files (RFC 9649): lossy, lossless and extended ones, and the frames of animations.</summary>
internal sealed class WebPDecoder : IImageDecoder
{
    public ImageFormat Format => ImageFormat.WebP;

    private static DiagnosticLocation Location => new(PartName: nameof(ImageFormat.WebP));

    public RasterImage Decode(Stream data, DecodeRequest request)
    {
        byte[] buffer = CodecSupport.ReadAll(data, request, ImageFormat.WebP, out int length);
        try
        {
            return DecodeCore(buffer, length, request);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    public RasterImage Decode(ReadOnlySpan<byte> data, DecodeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DecodeCore(data.ToArray(), data.Length, request);
    }

    private static RasterImage DecodeCore(byte[] data, int length, DecodeRequest request)
    {
        var container = WebPContainer.Read(data.AsSpan(0, length), request.Limits.MaxFrames, out string? error, out bool framesDropped);
        if (container is null)
        {
            request.Fail(ImageFormat.WebP, error!, length);
        }

        if (framesDropped)
        {
            request.Reporter.Report(DiagnosticDescriptors.ImageLimitReached, Location, deduplicationKey: "frames");
        }

        RasterImage image = container.IsAnimated ? Compose(data, container, request) : DecodeStill(data, container, request);
        try
        {
            ApplyMetadata(image, data, container, request);
            return CodecSupport.ApplyPreferredFormat(image, request, ImageFormat.WebP);
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    private static RasterImage DecodeStill(byte[] data, WebPContainer container, DecodeRequest request)
    {
        WebPContainer.Frame frame = container.Still;
        _ = WebPFrameDecoder.TryReadSize(data, frame, request, out int width, out int height);

        // The pixels tell whether an alpha channel is needed, so the limits are checked for the larger format first.
        DecodeSize size = request.CheckSize(ImageFormat.WebP, width, height, PixelFormat.Rgba32);
        request.CheckMemory(ImageFormat.WebP, ((long)width * height * sizeof(uint)) + size.Bytes);
        uint[] pixels = WebPFrameDecoder.Decode(data, frame, request);
        bool alpha = frame.HasAlphaChunk;
        if (!alpha && frame.Lossless)
        {
            foreach (uint pixel in pixels)
            {
                if (pixel < 0xFF000000)
                {
                    alpha = true;
                    break;
                }
            }
        }

        return Store(pixels, width, size, alpha ? PixelFormat.Rgba32 : PixelFormat.Rgb24, request);
    }

    private static RasterImage Store(uint[] pixels, int sourceWidth, DecodeSize size, PixelFormat format, DecodeRequest request)
    {
        using var context = new DecodeContext(request, ImageFormat.WebP, size, format);
        int bytes = format == PixelFormat.Rgba32 ? 4 : 3;
        for (int y = 0; y < size.Height; y++)
        {
            Span<byte> row = context.GetRow(y);
            long source = ((long)y << size.ReductionShift) * sourceWidth;
            for (int x = 0; x < size.Width; x++)
            {
                uint pixel = pixels[source + ((long)x << size.ReductionShift)];
                row[x * bytes] = (byte)(pixel >> 16);
                row[(x * bytes) + 1] = (byte)(pixel >> 8);
                row[(x * bytes) + 2] = (byte)pixel;
                if (bytes == 4)
                {
                    row[(x * bytes) + 3] = (byte)(pixel >> 24);
                }
            }

            context.CompleteRow();
        }

        return context.Finish();
    }

    // RFC 9649, section 2.7.2. The canvas starts transparent, and a disposed rectangle is transparent again: the background color of the
    // file is a hint that viewers need not use. Frames are blended without a conversion to linear light.
    private static RasterImage Compose(byte[] data, WebPContainer container, DecodeRequest request)
    {
        int width = container.CanvasWidth;
        int height = container.CanvasHeight;
        int target = CodecSupport.SelectFrame(request, ImageFormat.WebP, container.Frames.Count);
        DecodeSize size = request.CheckSize(ImageFormat.WebP, width, height, PixelFormat.Rgba32);
        request.CheckMemory(ImageFormat.WebP, (2L * width * height * sizeof(uint)) + size.Bytes);
        uint[] canvas = new uint[(long)width * height];
        for (int index = 0; index <= target; index++)
        {
            request.CancellationToken.ThrowIfCancellationRequested();
            if (index > 0 && container.Frames[index - 1] is { Dispose: true } previous)
            {
                for (int y = previous.Y; y < previous.Y + previous.Height; y++)
                {
                    canvas.AsSpan((y * width) + previous.X, previous.Width).Clear();
                }
            }

            WebPContainer.Frame frame = container.Frames[index];
            if (!frame.HasBitstream || (long)frame.X + frame.Width > width || (long)frame.Y + frame.Height > height)
            {
                request.Fail(ImageFormat.WebP, "A frame holds no image or does not fit the canvas.");
            }

            _ = WebPFrameDecoder.TryReadSize(data, frame, request, out int frameWidth, out int frameHeight);
            if (frameWidth != frame.Width || frameHeight != frame.Height)
            {
                request.Fail(ImageFormat.WebP, "The image of a frame does not have the size of the frame.");
            }

            uint[] pixels = WebPFrameDecoder.Decode(data, frame, request);
            for (int y = 0; y < frame.Height; y++)
            {
                Span<uint> row = canvas.AsSpan(((frame.Y + y) * width) + frame.X, frame.Width);
                ReadOnlySpan<uint> source = pixels.AsSpan(y * frame.Width, frame.Width);
                if (frame.Overwrite)
                {
                    source.CopyTo(row);
                    continue;
                }

                for (int x = 0; x < row.Length; x++)
                {
                    row[x] = Blend(source[x], row[x]);
                }
            }
        }

        RasterImage image = Store(canvas, width, size, PixelFormat.Rgba32, request);
        var delays = new TimeSpan[container.Frames.Count];
        for (int i = 0; i < delays.Length; i++)
        {
            // Delays of 10 ms or less play as 100 ms, as those of GIF do.
            int duration = container.Frames[i].Duration;
            delays[i] = TimeSpan.FromMilliseconds(duration <= 10 ? 100 : duration);
        }

        image.SetMetadata(new ImageMetadata { FrameDelays = delays, LoopCount = container.LoopCount });
        return image;
    }

    private static uint Blend(uint source, uint destination)
    {
        uint sourceAlpha = source >> 24;
        if (sourceAlpha == 255)
        {
            return source;
        }

        if (sourceAlpha == 0)
        {
            return destination;
        }

        // Alphas in units of 1 / (255 * 255).
        uint over = sourceAlpha * 255;
        uint under = (destination >> 24) * (255 - sourceAlpha);
        uint total = over + under;
        uint result = ((total + 127) / 255) << 24;
        for (int shift = 0; shift < 24; shift += 8)
        {
            uint value = ((((source >> shift) & 255) * over) + (((destination >> shift) & 255) * under) + (total / 2)) / total;
            result |= value << shift;
        }

        return result;
    }

    private static void ApplyMetadata(RasterImage image, byte[] data, WebPContainer container, DecodeRequest request)
    {
        ReadOnlyMemory<byte> profile = data.AsMemory()[container.IccProfile].ToArray();
        ReadOnlySpan<byte> exif = data.AsSpan()[container.Exif];
        if (exif.StartsWith("Exif\0\0"u8))
        {
            exif = exif[6..];
        }

        ExifOrientation orientation = ExifOrientation.Unspecified;
        if (!exif.IsEmpty)
        {
            if (PngExif.Read(exif, request.Limits.MaxIfdEntries, out PngExifInfo info))
            {
                orientation = info.Orientation;
                image.SetDpi(info.DpiX ?? double.NaN, info.DpiY ?? double.NaN);
            }
            else
            {
                request.Reporter.Report(DiagnosticDescriptors.ImageFeatureUnsupported, Location, deduplicationKey: "ignored:Exif");
            }
        }

        DecoderColorManagement.Apply(image, profile, IccColorSpace.Rgb, request, Location);
        if (orientation == ExifOrientation.Unspecified && profile.IsEmpty)
        {
            return;
        }

        image.SetMetadata(new ImageMetadata
        {
            Orientation = orientation,
            IccProfile = profile,
            FrameDelays = image.Metadata.FrameDelays,
            LoopCount = image.Metadata.LoopCount,
        });
    }
}
