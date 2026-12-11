// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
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
/// FR-IMG-225).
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
/// The colour chunks, metadata and APNG frames are read by T14.02.06; this decoder skips them. The decoder is stateless and safe to use
/// from several threads at once (NFR-IMG-012).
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
        byte[] compressed = ArrayPool<byte>.Shared.Rent(Math.Min(InitialBufferBytes, data.Length));
        int compressedLength = 0;
        try
        {
            // FR-IMG-213: the IDAT chunks are one zlib stream. The reader delivers only the consecutive run, the truncated tail of a
            // cut file included; every other chunk is for T14.02.06.
            long imageDataEnd = 0;
            while (reader.TryRead(out PngChunk chunk))
            {
                if (chunk.Type == PngChunkType.Idat)
                {
                    ReadOnlySpan<byte> bytes = reader.GetData(chunk);
                    if (bytes.Length > compressed.Length - compressedLength)
                    {
                        Grow(ref compressed, compressedLength, (long)compressedLength + bytes.Length);
                    }

                    bytes.CopyTo(compressed.AsSpan(compressedLength));
                    compressedLength += bytes.Length;
                    imageDataEnd = (long)chunk.DataOffset + chunk.Length;
                }
            }

            if (!reader.HasImageData)
            {
                request.Fail(
                    ImageFormat.Png,
                    reader.End == PngReadEnd.Complete ? "The file has no IDAT chunk." : reader.EndReason ?? "The data ends before the image data.",
                    reader.EndOffset);
            }

            bool hasTransparency = reader.TransparentColor is not null || !reader.PaletteAlpha.IsEmpty;
            PixelFormat format = ChooseFormat(header, hasTransparency, request);
            DecodeSize size = request.CheckSize(ImageFormat.Png, header.Width, header.Height, format);
            if (header.GetRowBytes(header.Width) >= Array.MaxLength)
            {
                request.FailUnsupported(ImageFormat.Png, "A scanline of the image is longer than one buffer can hold.", PngHeaderOffset);
            }

            using var converter = new PngRowConverter(header, format, reader.Palette, reader.PaletteAlpha, reader.TransparentColor, size.Width);
            using var context = new DecodeContext(request, ImageFormat.Png, size, format);
            context.ExpectOutput(header.ImpliedDataLength);
            using (var input = new MemoryStream(compressed, 0, compressedLength, writable: false))
            using (var inflater = new ZLibStream(input, CompressionMode.Decompress))
            {
                DecodePasses(header, inflater, imageDataEnd, size.ReductionShift, converter, context);
            }

            if (reader.End != PngReadEnd.Complete)
            {
                context.Damaged(reader.EndReason ?? "The data ends before the IEND chunk.", reader.EndOffset);
            }

            return context.Finish();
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

        request.Reporter.Report(
            DiagnosticDescriptors.ImageFeatureUnsupported,
            Location,
            deduplicationKey: string.Create(CultureInfo.InvariantCulture, $"preferred:{preferred}"));
        return nearest;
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
        catch (InvalidDataException)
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
}
