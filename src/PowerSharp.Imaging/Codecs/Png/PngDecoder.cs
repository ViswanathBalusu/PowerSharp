// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Imaging.Codecs.Png;

/// <summary>
/// The PNG decoder (W3C PNG Third Edition; spec 14 section 4.11): reads the chunks with <see cref="PngChunkReader"/>, concatenates the
/// IDAT chunks, inflates them with <see cref="ZLibStream"/> up to the size that IHDR implies, reverses the filters of every scanline,
/// reassembles the Adam7 passes and scales the samples into the nearest <see cref="PixelFormat"/> (FR-IMG-211, FR-IMG-213..215,
/// FR-IMG-225), applies the colour chunks (<see cref="PngColorInfo"/>, FR-IMG-218..220), exposes the metadata
/// (<see cref="PngMetadata"/>, FR-IMG-221, FR-IMG-222) and decodes the frames of an APNG (<see cref="ApngReader"/>, FR-IMG-223).
/// </summary>
/// <remarks>
/// <para>
/// Bounds: the image is sized by <see cref="DecodeRequest.CheckSize"/> before a pixel is allocated (FR-IMG-700), and the inflater is
/// never asked for more than the bytes that IHDR implies (<see cref="DecodeContext.ExpectOutput"/>), so a compressed bomb cannot produce
/// more than one image's worth of data (FR-IMG-701); what the stream holds beyond that is not read. An image above the pixel or
/// dimension limit with <c>Clamp</c> is decoded at the size that <see cref="DecodeRequest.CheckSize"/> chose, by keeping every
/// 2^shift-th pixel of every 2^shift-th row (<see cref="PassSampling"/>). A stream is read into memory first, up to
/// <c>MaxInputBytes</c>.
/// </para>
/// <para>
/// Damage (FR-IMG-193, FR-IMG-213, FR-IMG-214): image data that ends early, a zlib stream that is corrupt, or a filter type above 4
/// ends the decode at the last complete scanline; the rows decoded so far are kept, the rest are filled by <see cref="DecodeContext"/>
/// and PS1402 is reported. A plain image keeps every row before the damage; an Adam7 image keeps the rows from the top whose pixels all
/// passes have delivered. A file that ends after the image data but before IEND reports PS1402 too. A file without IDAT, or one whose
/// damage leaves no row, fails with <see cref="ImageDecodeException"/>.
/// </para>
/// <para>
/// Frames: <see cref="DecodeOptions.FrameIndex"/> 0 (and −1) decodes the default image as stored. A higher index of an APNG decodes the
/// canvas after that animation frame, in <see cref="PixelFormat.Rgba32"/> (<see cref="PixelFormat.Rgba64"/> for 16-bit images), with the
/// dispose and blend operations of the frames before it applied (spec 14 section 6.4.5); it needs the whole canvas, so an image that
/// <c>Clamp</c> would reduce is refused with PS1404 for such a frame. An index beyond the last frame (also for a still image) selects the
/// last frame and reports PS1415. The decoder is stateless and safe to use from several threads at once (NFR-IMG-012).
/// </para>
/// </remarks>
internal sealed class PngDecoder : IImageDecoder
{
    // The first size of the buffers that collect the image data and the bytes of a stream; they grow by doubling.
    private const int InitialBufferBytes = 64 * 1024;

    // The byte offset of the IHDR data, which the diagnostics about the size of the image name.
    private const long PngHeaderOffset = 16;

    private static DiagnosticLocation Location { get; } = new(PartName: nameof(ImageFormat.Png));

    /// <inheritdoc />
    public ImageFormat Format => ImageFormat.Png;

    /// <inheritdoc />
    public RasterImage Decode(Stream data, DecodeRequest request)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(request);

        // The chunk reader works on the whole file in memory; MaxInputBytes bounds what a stream may bring.
        long limit = Math.Min(request.Limits.ToResourceLimits().MaxInputBytes, Array.MaxLength);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(InitialBufferBytes);
        int length = 0;
        try
        {
            using (var limited = new LimitedReadStream(data, limit, LimitIds.MaxInputBytes, request.Reporter, Location, leaveOpen: true))
            {
                while (true)
                {
                    request.CancellationToken.ThrowIfCancellationRequested();
                    if (length == buffer.Length)
                    {
                        if (length >= Array.MaxLength)
                        {
                            break;
                        }

                        Grow(ref buffer, length, (long)length + 1);
                    }

                    int read = limited.Read(buffer, length, buffer.Length - length);
                    if (read == 0)
                    {
                        break;
                    }

                    length += read;
                }
            }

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
        request.CancellationToken.ThrowIfCancellationRequested();
        var reader = new PngChunkReader(data, request);
        PngHeader header = reader.Header;
        var color = new PngColorInfo(request);
        var metadata = new PngMetadata(request);
        var animation = new ApngReader(request, header);
        byte[] compressed = ArrayPool<byte>.Shared.Rent(Math.Min(InitialBufferBytes, data.Length));
        int compressedLength = 0;
        try
        {
            // FR-IMG-213: the IDAT chunks are one zlib stream. The reader delivers only the consecutive run, the truncated tail of a
            // cut file included; the other chunks that it delivers say how to show the image.
            long imageDataEnd = 0;
            bool imageDataSeen = false;
            while (reader.TryRead(out PngChunk chunk))
            {
                ReadOnlySpan<byte> bytes = reader.GetData(chunk);
                switch (chunk.Type)
                {
                    case PngChunkType.Idat:
                        if (bytes.Length > compressed.Length - compressedLength)
                        {
                            Grow(ref compressed, compressedLength, (long)compressedLength + bytes.Length);
                        }

                        bytes.CopyTo(compressed.AsSpan(compressedLength));
                        compressedLength += bytes.Length;
                        imageDataEnd = (long)chunk.DataOffset + chunk.Length;
                        imageDataSeen = true;
                        break;
                    case PngChunkType.Actl:
                        animation.ReadControl(bytes, chunk.Offset, imageDataSeen);
                        break;
                    case PngChunkType.Fctl:
                        animation.ReadFrameControl(bytes, chunk.Offset, imageDataSeen);
                        break;
                    case PngChunkType.Fdat:
                        animation.ReadFrameData(chunk);
                        break;
                    default:
                        if (!metadata.Read(chunk.Type, bytes, chunk.Offset))
                        {
                            _ = color.Read(chunk.Type, bytes, chunk.Offset);
                        }

                        break;
                }
            }

            if (!reader.HasImageData)
            {
                request.Fail(
                    ImageFormat.Png,
                    reader.End == PngReadEnd.Complete ? "The file has no IDAT chunk." : reader.EndReason ?? "The data ends before the image data.",
                    reader.EndOffset);
            }

            animation.Complete();
            bool hasTransparency = reader.TransparentColor is not null || !reader.PaletteAlpha.IsEmpty;
            int frameIndex = SelectFrame(request, animation);
            bool isGray = header.ColorType is PngColorType.Grayscale or PngColorType.GrayscaleAlpha;
            string? endReason = reader.End != PngReadEnd.Complete ? reader.EndReason ?? "The data ends before the IEND chunk." : null;
            RasterImage image;
            if (frameIndex == 0)
            {
                PixelFormat format = ChooseFormat(header, hasTransparency, request);
                DecodeSize size = request.CheckSize(ImageFormat.Png, header.Width, header.Height, format);
                CheckRowLength(header, request);
                PngColorTransform? transform = PngRowConverter.IsIndexed(format) ? null : color.CreateTransform(isGray);
                var source = new PngPixelSource(header, reader.Palette.ToArray(), reader.PaletteAlpha.ToArray(), reader.TransparentColor, transform);
                image = DecodeImageData(request, source, compressed, compressedLength, imageDataEnd, format, size, endReason, reader.EndOffset);
            }
            else
            {
                PixelFormat canvasFormat = header.BitDepth == 16 ? PixelFormat.Rgba64 : PixelFormat.Rgba32;
                ReportUnmetPreference(request, canvasFormat);
                CheckRowLength(header, request);
                var source = new PngPixelSource(header, reader.Palette.ToArray(), reader.PaletteAlpha.ToArray(), reader.TransparentColor, color.CreateTransform(isGray));
                image = DecodeAnimated(
                    request,
                    data,
                    source,
                    animation,
                    frameIndex,
                    new PngImageData(compressed, compressedLength, imageDataEnd),
                    canvasFormat,
                    endReason,
                    reader.EndOffset);
            }

            try
            {
                Attach(image, request, metadata, color, isGray, animation);
                return image;
            }
            catch
            {
                image.Dispose();
                throw;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(compressed);
        }
    }

    /// <summary>
    /// Chooses the pixel format of the decoded image: <see cref="DecodeOptions.PreferredFormat"/> when the image can give it, otherwise
    /// the nearest format (FR-IMG-192); a preferred format that the image cannot give is reported once with PS1404.
    /// </summary>
    private static PixelFormat ChooseFormat(PngHeader header, bool hasTransparency, DecodeRequest request)
    {
        PixelFormat nearest = PngRowConverter.GetNearestFormat(header, hasTransparency);
        if (request.Options.PreferredFormat is not { } preferred)
        {
            return nearest;
        }

        if (PngRowConverter.CanProduce(header, preferred))
        {
            return preferred;
        }

        ReportPreference(request, preferred);
        return nearest;
    }

    private static void ReportPreference(DecodeRequest request, PixelFormat preferred)
    {
        request.Reporter.Report(
            DiagnosticDescriptors.ImageFeatureUnsupported,
            Location,
            deduplicationKey: string.Create(CultureInfo.InvariantCulture, $"preferred:{preferred}"));
    }

    // An animation frame is composed on a straight-alpha canvas of the format named; another preferred format is reported and not given.
    private static void ReportUnmetPreference(DecodeRequest request, PixelFormat canvasFormat)
    {
        if (request.Options.PreferredFormat is { } preferred && preferred != canvasFormat)
        {
            ReportPreference(request, preferred);
        }
    }

    private static void CheckRowLength(PngHeader header, DecodeRequest request)
    {
        if (header.GetRowBytes(header.Width) >= Array.MaxLength)
        {
            request.FailUnsupported(ImageFormat.Png, "A scanline of the image is longer than one buffer can hold.", PngHeaderOffset);
        }
    }

    // The frame to decode: the requested one, or the last one when the request is beyond the frames (PS1415).
    private static int SelectFrame(DecodeRequest request, ApngReader animation)
    {
        int requested = Math.Max(request.Options.FrameIndex, 0);
        int count = animation.FrameCount;
        if (requested < count)
        {
            return requested;
        }

        request.Reporter.Report(DiagnosticDescriptors.PictureValueClamped, Location, deduplicationKey: "frame");
        return count - 1;
    }

    // Puts the resolution, the profile and the metadata of the file on the decoded image.
    private static void Attach(RasterImage image, DecodeRequest request, PngMetadata metadata, PngColorInfo color, bool isGray, ApngReader animation)
    {
        if (metadata.DpiX is not null || metadata.DpiY is not null)
        {
            image.SetDpi(metadata.DpiX ?? double.NaN, metadata.DpiY ?? double.NaN);
        }

        if (!color.HasCicp)
        {
            DecoderColorManagement.Apply(image, color.IccProfile, isGray ? IccColorSpace.Gray : IccColorSpace.Rgb, request, Location);
        }

        IReadOnlyList<TimeSpan> delays = animation.GetDelays();
        if (metadata.TextEntries.Count == 0 && metadata.Orientation == ExifOrientation.Unspecified && color.IccProfile.IsEmpty && delays.Count == 0)
        {
            return;
        }

        image.SetMetadata(new ImageMetadata
        {
            Orientation = metadata.Orientation,
            IccProfile = color.IccProfile,
            TextEntries = [.. metadata.TextEntries],
            FrameDelays = delays,
            LoopCount = animation.IsAnimated ? animation.PlayCount : 0,
        });
    }

    // Inflates, unfilters and converts the image data of one image (the default image or one frame) into a new image.
    private static RasterImage DecodeImageData(
        DecodeRequest request,
        PngPixelSource source,
        byte[] compressed,
        int compressedLength,
        long dataEnd,
        PixelFormat format,
        DecodeSize size,
        string? endReason,
        long? endOffset)
    {
        PngHeader header = source.Header;
        using var converter = new PngRowConverter(header, format, source.Palette, source.PaletteAlpha, source.Key, size.Width, source.Transform);
        using var context = new DecodeContext(request, ImageFormat.Png, size, format);
        context.ExpectOutput(header.ImpliedDataLength);
        using (var input = new MemoryStream(compressed, 0, compressedLength, writable: false))
        using (var inflater = new ZLibStream(input, CompressionMode.Decompress))
        {
            DecodePasses(header, inflater, dataEnd, size.ReductionShift, converter, context);
        }

        if (endReason is not null)
        {
            context.Damaged(endReason, endOffset);
        }

        return context.Finish();
    }

    // Draws the animation frames up to the one requested onto a canvas, with the dispose and blend operations of each (spec 14 6.4.5).
    private static RasterImage DecodeAnimated(
        DecodeRequest request,
        ReadOnlySpan<byte> file,
        PngPixelSource source,
        ApngReader animation,
        int frameIndex,
        PngImageData defaultImage,
        PixelFormat canvasFormat,
        string? endReason,
        long? endOffset)
    {
        PngHeader header = source.Header;
        DecodeSize size = request.CheckSize(ImageFormat.Png, header.Width, header.Height, canvasFormat);
        if (size.IsReduced)
        {
            request.FailUnsupported(ImageFormat.Png, "A frame of an animation above the image limits cannot be decoded at a reduced size.", PngHeaderOffset);
        }

        using var context = new DecodeContext(request, ImageFormat.Png, size, canvasFormat);
        RasterImage canvas = context.Image;
        IReadOnlyList<ApngFrame> frames = animation.AnimationFrames;
        int last = frameIndex - animation.FirstAnimationIndex;
        ApngFrame? previous = null;
        ApngRegionSnapshot? snapshot = null;
        try
        {
            for (int index = 0; index <= last; index++)
            {
                ApngFrame frame = frames[index];
                if (previous is not null)
                {
                    DisposeFrame(canvas, previous, snapshot);
                    snapshot?.Dispose();
                    snapshot = null;
                }

                if (frame.Dispose == ApngDispose.Previous && index < last)
                {
                    snapshot = new ApngRegionSnapshot(canvas, frame);
                }

                using RasterImage piece = DecodeFrame(request, file, source, frame, defaultImage, canvasFormat);
                ApngCompositor.Draw(canvas, piece, frame);
                previous = frame;
                context.CheckCancellation();
            }
        }
        finally
        {
            snapshot?.Dispose();
        }

        context.CompleteRows(context.Height);
        if (endReason is not null)
        {
            context.Damaged(endReason, endOffset);
        }

        return context.Finish();
    }

    private static void DisposeFrame(RasterImage canvas, ApngFrame frame, ApngRegionSnapshot? snapshot)
    {
        switch (frame.Dispose)
        {
            case ApngDispose.Background:
                ApngCompositor.Clear(canvas, frame);
                break;
            case ApngDispose.Previous:
                // On the first frame the region held nothing, so restoring it clears it, which is what the specification asks for.
                if (snapshot is not null)
                {
                    snapshot.Restore(canvas);
                }
                else
                {
                    ApngCompositor.Clear(canvas, frame);
                }

                break;
            default:
                break;
        }
    }

    // Decodes the image data of one frame to a new image of the frame's size, in the format of the canvas.
    private static RasterImage DecodeFrame(
        DecodeRequest request,
        ReadOnlySpan<byte> file,
        PngPixelSource source,
        ApngFrame frame,
        PngImageData defaultImage,
        PixelFormat canvasFormat)
    {
        PngHeader frameHeader = source.Header with { Width = frame.Width, Height = frame.Height };
        PngPixelSource frameSource = source with { Header = frameHeader };
        long bytes = (long)frame.Width * frame.Height * canvasFormat.GetBytesPerPixel();
        var size = new DecodeSize(frame.Width, frame.Height, 0, bytes);
        if (frame.UsesDefaultImage)
        {
            return DecodeImageData(request, frameSource, defaultImage.Bytes, defaultImage.Length, defaultImage.End, canvasFormat, size, null, null);
        }

        long total = 0;
        foreach (ApngDataRun run in frame.Runs)
        {
            total += run.Length;
        }

        byte[] joined = ArrayPool<byte>.Shared.Rent((int)Math.Min(total, Array.MaxLength));
        try
        {
            int length = 0;
            foreach (ApngDataRun run in frame.Runs)
            {
                file.Slice(run.Offset, run.Length).CopyTo(joined.AsSpan(length));
                length += run.Length;
            }

            return DecodeImageData(request, frameSource, joined, length, frame.DataEnd, canvasFormat, size, null, null);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(joined);
        }
    }

    // Inflates, unfilters and converts every scanline of every pass, and marks the rows that are complete.
    private static void DecodePasses(PngHeader header, Stream inflater, long imageDataEnd, int shift, PngRowConverter converter, DecodeContext context)
    {
        int capacity = (int)header.GetRowBytes(header.Width) + 1;
        byte[] current = ArrayPool<byte>.Shared.Rent(capacity);
        byte[] previous = ArrayPool<byte>.Shared.Rent(capacity);
        Span<int> rowsDone = stackalloc int[Adam7.PassCount];
        bool checkEveryRow = header.IsInterlaced || shift > 0;
        int scanlines = 0;
        try
        {
            bool damaged = false;
            for (int pass = 0; pass < header.PassCount && !damaged; pass++)
            {
                PngPass geometry = Adam7.GetPass(header, pass);
                if (geometry.IsEmpty)
                {
                    // An empty pass has no scanlines in the stream at all, not even filter bytes (PNG section 8.2).
                    continue;
                }

                var columns = PassSampling.Create(geometry.StartX, geometry.StepX, geometry.Width, shift);
                var rows = PassSampling.Create(geometry.StartY, geometry.StepY, geometry.Height, shift);
                int rowBytes = (int)header.GetRowBytes(geometry.Width);
                for (int y = 0; y < geometry.Height; y++)
                {
                    Span<byte> line = current.AsSpan(0, rowBytes + 1);
                    if (!TryReadScanline(header, inflater, line, imageDataEnd, context))
                    {
                        damaged = true;
                        break;
                    }

                    Span<byte> scanline = line[1..];
                    ReadOnlySpan<byte> above = y == 0 ? default : previous.AsSpan(1, rowBytes);
                    if (!PngUnfilter.TryReverse(line[0], scanline, above, header.FilterUnitBytes))
                    {
                        context.Damaged(string.Create(
                            CultureInfo.InvariantCulture,
                            $"Scanline {y} of pass {pass + 1} has the undefined filter type {line[0]}."));
                        damaged = true;
                        break;
                    }

                    if (rows.TryMap(y, out int target))
                    {
                        converter.Convert(scanline, columns, context.GetRow(target));
                        if (!header.IsInterlaced)
                        {
                            context.CompleteRow();
                        }
                    }

                    rowsDone[pass] = y + 1;
                    (current, previous) = (previous, current);
                    if (checkEveryRow && (++scanlines % PartialDecodePolicy.CancellationRowInterval) == 0)
                    {
                        context.CheckCancellation();
                    }
                }
            }

            if (header.IsInterlaced)
            {
                context.CompleteRows(CountCompleteRows(header, shift, context.Height, rowsDone));
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(current);
            ArrayPool<byte>.Shared.Return(previous);
        }
    }

    // Reads the filter type byte and the bytes of one scanline; false, with the damage recorded, when the data is short or corrupt.
    private static bool TryReadScanline(PngHeader header, Stream inflater, Span<byte> line, long imageDataEnd, DecodeContext context)
    {
        int read;
        try
        {
            read = context.ReadOutput(inflater, line);
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException)
        {
            context.Damaged("The zlib stream of the image data is corrupt.", imageDataEnd);
            return false;
        }

        if (read < line.Length)
        {
            long implied = header.ImpliedDataLength;
            long delivered = implied - context.RemainingOutput;
            context.Damaged(
                string.Create(CultureInfo.InvariantCulture, $"The image data ends after {delivered} of the {implied} bytes that IHDR implies."),
                imageDataEnd);
            return false;
        }

        return true;
    }

    /// <summary>
    /// Counts the rows of the decoded image from the top that every pass has delivered: a row is complete when each non-empty pass that
    /// has pixels in it (at the reduced size) decoded the scanline that holds them.
    /// </summary>
    private static int CountCompleteRows(PngHeader header, int shift, int height, ReadOnlySpan<int> rowsDone)
    {
        Span<PngPass> passes = stackalloc PngPass[Adam7.PassCount];
        Span<bool> lands = stackalloc bool[Adam7.PassCount];
        for (int pass = 0; pass < Adam7.PassCount; pass++)
        {
            passes[pass] = Adam7.GetPass(header, pass);
            lands[pass] = !passes[pass].IsEmpty && PassSampling.Create(passes[pass].StartX, passes[pass].StepX, passes[pass].Width, shift).Count > 0;
        }

        int cappedShift = Math.Min(shift, 32);
        for (int row = 0; row < height; row++)
        {
            long y = (long)row << cappedShift;
            for (int pass = 0; pass < Adam7.PassCount; pass++)
            {
                PngPass geometry = passes[pass];
                if (!lands[pass] || y < geometry.StartY || (y - geometry.StartY) % geometry.StepY != 0)
                {
                    continue;
                }

                if ((y - geometry.StartY) / geometry.StepY >= rowsDone[pass])
                {
                    return row;
                }
            }
        }

        return height;
    }

    private static void Grow(ref byte[] buffer, int length, long needed)
    {
        long size = Math.Min(Math.Max(needed, (long)buffer.Length * 2), Array.MaxLength);
        byte[] larger = ArrayPool<byte>.Shared.Rent((int)size);
        buffer.AsSpan(0, length).CopyTo(larger);
        ArrayPool<byte>.Shared.Return(buffer);
        buffer = larger;
    }

    // What the row converter needs to turn the data of an image into pixels; copies of the PLTE and tRNS bytes, so that it outlives the reader.
    private sealed record PngPixelSource(PngHeader Header, byte[] Palette, byte[] PaletteAlpha, PngTransparentColor? Key, PngColorTransform? Transform);

    // The compressed bytes of the default image (the IDAT chunks), in a pooled buffer that the decode owns, and where they end in the file.
    private readonly record struct PngImageData(byte[] Bytes, int Length, long End);
}
