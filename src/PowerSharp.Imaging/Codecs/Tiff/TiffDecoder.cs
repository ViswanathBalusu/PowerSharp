// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Imaging.Codecs.Tiff;

/// <summary>
/// The TIFF decoder (TIFF 6.0 and BigTIFF; spec 14 section 4.15, FR-IMG-330..339): strips and tiles of chunky and planar pages, the
/// compressions of TIFF, and gray, RGB, palette, CMYK and YCbCr pixels. <see cref="DecodeOptions.FrameIndex"/> selects the page.
/// </summary>
internal sealed class TiffDecoder : IImageDecoder
{
    private static DiagnosticLocation Location { get; } = new(PartName: nameof(ImageFormat.Tiff));

    /// <inheritdoc />
    public ImageFormat Format => ImageFormat.Tiff;

    /// <inheritdoc />
    public RasterImage Decode(Stream data, DecodeRequest request)
    {
        byte[] buffer = CodecSupport.ReadAll(data, request, ImageFormat.Tiff, out int length);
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
        var reader = TiffReader.Open(data, request, out long first);
        List<Dictionary<int, TiffField>> pages = reader.ReadPages(first, request);
        if (pages.Count == 0)
        {
            request.Fail(ImageFormat.Tiff, "The data holds no page.", data.Length);
        }

        Dictionary<int, TiffField> entries = pages[CodecSupport.SelectFrame(request, ImageFormat.Tiff, pages.Count)];
        var layout = TiffPageLayout.Read(reader, entries, request);
        DecodeSize size = request.CheckSize(ImageFormat.Tiff, layout.Width, layout.Height, layout.Format);
        using var context = new DecodeContext(request, ImageFormat.Tiff, size, layout.Format);
        DecodeSegments(data, reader, entries, layout, size.ReductionShift, context);

        RasterImage image = context.Finish();
        try
        {
            if (layout.Associated)
            {
                Unpremultiply(image, request);
            }

            Attach(image, reader, entries, layout, request);
            return CodecSupport.ApplyPreferredFormat(image, request, ImageFormat.Tiff);
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    private static void DecodeSegments(
        ReadOnlySpan<byte> data,
        scoped TiffReader reader,
        Dictionary<int, TiffField> entries,
        TiffPageLayout layout,
        int shift,
        DecodeContext context)
    {
        DecodeRequest request = context.Request;
        int channels = layout.Planar ? 1 : layout.Samples;
        long across = ((long)layout.Width + layout.SegmentWidth - 1) / layout.SegmentWidth;
        long down = ((long)layout.Height + layout.SegmentHeight - 1) / layout.SegmentHeight;
        long perPlane = across * down;

        // YCbCr that is not inside JPEG comes in data units of subsampled chroma.
        bool units = layout.Photometric == 6 && layout.Compression != TiffTags.CompressionJpeg;
        int horizontal = 1;
        int vertical = 1;
        if (units)
        {
            bool stated = entries.TryGetValue(TiffTags.YCbCrSubSampling, out TiffField sampling) && sampling.Count >= 2;
            long h = stated ? reader.Value(sampling, 0) : 2;
            long v = stated ? reader.Value(sampling, 1) : 2;
            if (h is not (1 or 2 or 4) || v is not (1 or 2 or 4))
            {
                request.Fail(ImageFormat.Tiff, "The YCbCr subsampling is not 1, 2 or 4.");
            }

            horizontal = (int)h;
            vertical = (int)v;
        }

        int unitBytes = (horizontal * vertical) + 2;
        long rowBytes = units
            ? (((long)layout.SegmentWidth + horizontal - 1) / horizontal) * unitBytes
            : (((long)layout.SegmentWidth * channels * layout.StoredBits) + 7) / 8;
        long maxRows = units ? ((long)layout.SegmentHeight + vertical - 1) / vertical : layout.SegmentHeight;
        long expected = rowBytes * maxRows;
        bool jpeg = layout.Compression == TiffTags.CompressionJpeg;
        bool fax = layout.Compression is TiffTags.CompressionCcittRle or TiffTags.CompressionGroup3 or TiffTags.CompressionGroup4;
        if (expected > Array.MaxLength || expected > (long)request.Limits.MaxPixels * 8)
        {
            request.Fail(ImageFormat.Tiff, "A strip or tile of the page is larger than the limits allow.");
        }

        ReadOnlySpan<byte> palette = default;
        byte[] colours = [];
        if (layout.Photometric == 3)
        {
            TiffField map = entries[TiffTags.ColorMap];
            int entriesPerChannel = 1 << layout.Bits;
            colours = new byte[entriesPerChannel * 3];
            for (int i = 0; i < entriesPerChannel; i++)
            {
                for (int c = 0; c < 3; c++)
                {
                    colours[(i * 3) + c] = (byte)Math.Min(255, reader.Value(map, (c * entriesPerChannel) + i) / 257);
                }
            }

            palette = colours;
        }

        var ycbcr = YCbCr.Read(reader, entries);
        using RentedBuffer<byte> segment = request.RentBuffer<byte>(jpeg || fax ? 0 : (int)expected);
        using RentedBuffer<byte> workspace = request.RentBuffer<byte>(layout.Compression == TiffTags.CompressionLzw ? TiffLzw.WorkspaceBytes : 0);
        byte[] reversed = [];

        // Segments can share data, so the compressed bytes that are read have a bound of their own.
        long budget = (2L * data.Length) + (1 << 20);
        bool damaged = false;
        bool any = false;
        for (int plane = 0; plane < layout.Planes; plane++)
        {
            for (long index = 0; index < perPlane; index++)
            {
                context.CheckCancellation();
                long n = (plane * perPlane) + index;
                if (n >= layout.Offsets.Count || budget < 0)
                {
                    damaged = true;
                    break;
                }

                long offset = reader.Value(layout.Offsets, (int)n);
                long length = layout.Counts is { } counts && n < counts.Count ? reader.Value(counts, (int)n) : data.Length - offset;
                if (offset < 0 || offset >= data.Length || length < 1)
                {
                    damaged = true;
                    continue;
                }

                if (length > data.Length - offset)
                {
                    length = data.Length - offset;
                    damaged = true;
                }

                budget -= length;
                int x0 = (int)(index % across) * layout.SegmentWidth;
                int y0 = (int)(index / across) * layout.SegmentHeight;

                // The last strip holds only the rows that are left; a tile is always whole.
                int segmentRows = layout.Tiled ? layout.SegmentHeight : Math.Min(layout.SegmentHeight, layout.Height - y0);
                ReadOnlySpan<byte> packed = data.Slice((int)offset, (int)length);
                if (jpeg)
                {
                    bool decoded = DecodeJpeg(packed, reader, entries, layout, x0, y0, segmentRows, shift, context);
                    any |= decoded;
                    damaged |= !decoded;
                    continue;
                }

                ReadOnlySpan<byte> samples;
                int complete;
                Bitonal? bitonal = null;
                if (fax)
                {
                    if (layout.SegmentWidth > request.Limits.MaxDimension)
                    {
                        request.Fail(ImageFormat.Tiff, "A CCITT strip is wider than the limits allow.");
                    }

                    CcittFaxParameters parameters = TiffCcittBridge.Parameters(
                        layout.Compression, layout.SegmentWidth, segmentRows, layout.T4Options, layout.LeastSignificantBitFirst);
                    try
                    {
                        bitonal = CcittFax.DecodeCore(packed, parameters, request, ImageFormat.Tiff);
                    }
                    catch (ImageDecodeException)
                    {
                        damaged = true;
                        continue;
                    }

                    samples = bitonal.Rows;
                    complete = bitonal.Height;
                }
                else
                {
                    int byteRows = units ? (segmentRows + vertical - 1) / vertical : segmentRows;
                    Span<byte> target = segment.Span[..(int)(rowBytes * byteRows)];
                    int written = Decompress(packed, layout, target, workspace.Span, ref reversed);
                    complete = (int)(written / rowBytes);
                    if (written < target.Length)
                    {
                        damaged = true;
                    }

                    if (layout.LeastSignificantBitFirst && layout.Bits < 8)
                    {
                        ReverseBits(target[..written]);
                    }

                    if (layout.Predictor)
                    {
                        for (int row = 0; row < complete; row++)
                        {
                            Accumulate(target.Slice((int)(row * rowBytes), (int)rowBytes), channels, layout.StoredBits, reader);
                        }
                    }

                    if (layout.Converter is { } converter)
                    {
                        for (int row = 0; row < complete; row++)
                        {
                            converter.Convert(target.Slice((int)(row * rowBytes), (int)rowBytes), plane, channels, reader.BigEndian);
                        }
                    }

                    samples = target;
                    complete = units ? Math.Min(segmentRows, complete * vertical) : complete;
                }

                if (complete < segmentRows)
                {
                    damaged = true;
                }

                for (int row = 0; row < Math.Min(complete, segmentRows) && y0 + row < layout.Height; row++)
                {
                    int y = y0 + row;
                    if ((y & ((1 << shift) - 1)) != 0)
                    {
                        continue;
                    }

                    Span<byte> output = context.GetRow(y >> shift);
                    int columns = Math.Min(layout.SegmentWidth, layout.Width - x0);
                    any = true;
                    if (units)
                    {
                        ycbcr.Store(samples.Slice((int)((row / vertical) * rowBytes), (int)rowBytes), row % vertical, horizontal, vertical, x0, columns, shift, output);
                    }
                    else
                    {
                        int stride = fax ? bitonal!.Stride : (int)rowBytes;
                        Store(samples.Slice(row * stride, stride), layout, reader, plane, channels, palette, x0, columns, shift, output);
                    }
                }
            }
        }

        if (any)
        {
            context.CompleteRows(context.Height);
        }

        if (damaged || !any)
        {
            context.Damaged("A strip or tile is missing, short or corrupt.", data.Length);
        }
    }

    private static int Decompress(ReadOnlySpan<byte> packed, TiffPageLayout layout, Span<byte> target, Span<byte> workspace, ref byte[] reversed)
    {
        switch (layout.Compression)
        {
            case TiffTags.CompressionPackBits:
                return PackBits.Decode(packed, target);
            case TiffTags.CompressionLzw:
                return TiffLzw.Decode(packed, target, workspace);
            case TiffTags.CompressionDeflate or TiffTags.CompressionOldDeflate:
                return Inflate(packed, target);
            default:
                int length = Math.Min(packed.Length, target.Length);
                packed[..length].CopyTo(target);
                return length;
        }
    }

    private static int Inflate(ReadOnlySpan<byte> packed, Span<byte> target)
    {
        byte[] copy = ArrayPool<byte>.Shared.Rent(packed.Length);
        int written = 0;
        try
        {
            packed.CopyTo(copy);
            using var input = new MemoryStream(copy, 0, packed.Length, writable: false);
            using var zlib = new ZLibStream(input, CompressionMode.Decompress);
            while (written < target.Length)
            {
                int read = zlib.Read(target[written..]);
                if (read == 0)
                {
                    break;
                }

                written += read;
            }
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException)
        {
            // The rows before the bad block are kept; the caller reports the short strip.
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(copy);
        }

        return written;
    }

    private static void ReverseBits(Span<byte> bytes)
    {
        for (int i = 0; i < bytes.Length; i++)
        {
            int v = bytes[i];
            v = ((v & 0xF0) >> 4) | ((v & 0x0F) << 4);
            v = ((v & 0xCC) >> 2) | ((v & 0x33) << 2);
            bytes[i] = (byte)(((v & 0xAA) >> 1) | ((v & 0x55) << 1));
        }
    }

    // Undoes predictor 2: every sample is added to the same channel of the pixel before it.
    private static void Accumulate(Span<byte> row, int channels, int bits, scoped TiffReader reader)
    {
        if (bits == 8)
        {
            for (int i = channels; i < row.Length; i++)
            {
                row[i] += row[i - channels];
            }

            return;
        }

        for (int i = channels; i < row.Length / 2; i++)
        {
            ushort value = (ushort)(Sample16(row, i, reader.BigEndian) + Sample16(row, i - channels, reader.BigEndian));
            if (reader.BigEndian)
            {
                BinaryPrimitives.WriteUInt16BigEndian(row[(i * 2)..], value);
            }
            else
            {
                BinaryPrimitives.WriteUInt16LittleEndian(row[(i * 2)..], value);
            }
        }
    }

    private static ushort Sample16(ReadOnlySpan<byte> row, int index, bool bigEndian)
    {
        return bigEndian ? BinaryPrimitives.ReadUInt16BigEndian(row[(index * 2)..]) : BinaryPrimitives.ReadUInt16LittleEndian(row[(index * 2)..]);
    }

    // Puts the samples of one row of a segment into the image row.
    private static void Store(
        ReadOnlySpan<byte> samples,
        TiffPageLayout layout,
        scoped TiffReader reader,
        int plane,
        int channels,
        ReadOnlySpan<byte> palette,
        int x0,
        int columns,
        int shift,
        Span<byte> output)
    {
        int bits = layout.Bits;
        int max = (1 << bits) - 1;
        bool wide = layout.Format is PixelFormat.Gray16 or PixelFormat.Rgb48 or PixelFormat.Rgba64;
        bool gray = layout.Photometric is 0 or 1;
        int outputChannels = layout.Format.GetBytesPerPixel() / (wide ? 2 : 1);
        int step = 1 << shift;
        for (int x = (-x0) & (step - 1); x < columns; x += step)
        {
            int at = ((x0 + x) >> shift) * outputChannels;
            for (int c = 0; c < channels; c++)
            {
                int sample = layout.Planar ? plane : c;
                bool isAlpha = layout.Alpha && sample == layout.Colors;
                if (sample >= layout.Colors && !isAlpha)
                {
                    continue;
                }

                int index = (x * channels) + c;
                int value = bits switch
                {
                    8 => samples[index],
                    16 => Sample16(samples, index, reader.BigEndian),
                    _ => (samples[index * bits / 8] >> (8 - bits - (index * bits % 8))) & max,
                };
                if (layout.Photometric == 3)
                {
                    palette.Slice(value * 3, 3).CopyTo(output[at..]);
                    continue;
                }

                if (layout.Photometric == 0 && !isAlpha)
                {
                    value = max - value;
                }

                // Gray with alpha is gray and alpha at 8 bits and RGBA at 16, where no format holds two 16-bit samples.
                int target = isAlpha ? outputChannels - 1 : sample;
                int copies = gray && !isAlpha && outputChannels == 4 ? 3 : 1;
                for (int k = 0; k < copies; k++)
                {
                    if (wide)
                    {
                        BinaryPrimitives.WriteUInt16LittleEndian(output[((at + target + k) * 2)..], (ushort)value);
                    }
                    else
                    {
                        output[at + target + k] = bits switch
                        {
                            8 => (byte)value,
                            16 => (byte)((value + 128) / 257),
                            _ => (byte)(((value * 255) + (max / 2)) / max),
                        };
                    }
                }
            }
        }
    }

    // Decodes a strip or tile that is a JPEG datastream, with the tables of the page before it (TIFF Technical Note 2).
    private static bool DecodeJpeg(
        ReadOnlySpan<byte> packed,
        scoped TiffReader reader,
        Dictionary<int, TiffField> entries,
        TiffPageLayout layout,
        int x0,
        int y0,
        int rows,
        int shift,
        DecodeContext context)
    {
        DecodeRequest request = context.Request;
        ReadOnlySpan<byte> tables = entries.TryGetValue(TiffTags.JpegTables, out TiffField field) ? reader.Bytes(field) : default;
        if (packed.Length < 4 || packed[0] != 0xFF || packed[1] != 0xD8)
        {
            return false;
        }

        // An Adobe segment says that three components of an RGB page are RGB, which nothing else in such a stream says.
        ReadOnlySpan<byte> rgb = layout.Photometric == 2 && layout.Samples == 3
            ? [0xFF, 0xEE, 0, 14, (byte)'A', (byte)'d', (byte)'o', (byte)'b', (byte)'e', 0, 100, 0, 0, 0, 0, 0]
            : [];
        ReadOnlySpan<byte> inner = tables.Length > 4 && tables[0] == 0xFF && tables[1] == 0xD8 && tables[^1] == 0xD9 ? tables[2..^2] : default;
        byte[] stream = new byte[2 + rgb.Length + inner.Length + packed.Length - 2];
        packed[..2].CopyTo(stream);
        rgb.CopyTo(stream.AsSpan(2));
        inner.CopyTo(stream.AsSpan(2 + rgb.Length));
        packed[2..].CopyTo(stream.AsSpan(2 + rgb.Length + inner.Length));

        var options = new DecodeOptions
        {
            Limits = request.Limits,
            Diagnostics = request.Options.Diagnostics,
            Color = ColorConversion.None,
            PreferredFormat = layout.Photometric == 5 ? PixelFormat.Cmyk32 : null,
        };
        RasterImage tile;
        try
        {
            using var child = DecodeRequest.Create(options, request.CancellationToken);
            tile = new Jpeg.JpegDecoder().Decode(stream, child);
        }
        catch (ImageDecodeException)
        {
            return false;
        }

        using (tile)
        {
            PixelFormat source = tile.PixelFormat;
            int height = Math.Min(Math.Min(tile.Height, rows), layout.Height - y0);
            int columns = Math.Min(Math.Min(tile.Width, layout.SegmentWidth), layout.Width - x0);
            int bytes = layout.Format.GetBytesPerPixel();
            if (source != layout.Format && !Processing.PixelConverter.CanConvert(source, layout.Format))
            {
                return false;
            }

            using RentedBuffer<byte> converted = request.RentBuffer<byte>(tile.Width * bytes);
            int step = 1 << shift;
            for (int row = (-y0) & (step - 1); row < height; row += step)
            {
                Processing.PixelConverter.ConvertRow(tile.GetRowSpan(row), source, converted.Span, layout.Format, tile.Width);
                Span<byte> output = context.GetRow((y0 + row) >> shift);
                for (int x = (-x0) & (step - 1); x < columns; x += step)
                {
                    converted.Span.Slice(x * bytes, bytes).CopyTo(output[(((x0 + x) >> shift) * bytes)..]);
                }
            }

            return height >= Math.Min(rows, layout.Height - y0) && columns >= Math.Min(layout.SegmentWidth, layout.Width - x0);
        }
    }

    private static void Unpremultiply(RasterImage image, DecodeRequest request)
    {
        bool wide = image.PixelFormat == PixelFormat.Rgba64;
        int channels = image.PixelFormat == PixelFormat.GrayAlpha16 ? 2 : 4;
        int max = wide ? ushort.MaxValue : 255;
        for (int y = 0; y < image.Height; y++)
        {
            request.CancellationToken.ThrowIfCancellationRequested();
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < image.Width * channels; x += channels)
            {
                long alpha = Read(row, x + channels - 1, wide);
                for (int c = 0; c < channels - 1; c++)
                {
                    long value = alpha == 0 ? 0 : Math.Min(max, ((Read(row, x + c, wide) * max) + (alpha / 2)) / alpha);
                    if (wide)
                    {
                        BinaryPrimitives.WriteUInt16LittleEndian(row[((x + c) * 2)..], (ushort)value);
                    }
                    else
                    {
                        row[x + c] = (byte)value;
                    }
                }
            }
        }

        static long Read(ReadOnlySpan<byte> row, int index, bool wide)
        {
            return wide ? BinaryPrimitives.ReadUInt16LittleEndian(row[(index * 2)..]) : row[index];
        }
    }

    private static void Attach(RasterImage image, scoped TiffReader reader, Dictionary<int, TiffField> entries, TiffPageLayout layout, DecodeRequest request)
    {
        long unit = entries.TryGetValue(TiffTags.ResolutionUnit, out TiffField field) ? reader.Value(field, 0) : 2;
        double scale = unit switch { 2 => 1.0, 3 => 2.54, _ => 0.0 };
        double x = entries.TryGetValue(TiffTags.XResolution, out TiffField horizontal) ? reader.Rational(horizontal, 0) * scale : 0;
        double y = entries.TryGetValue(TiffTags.YResolution, out TiffField vertical) ? reader.Rational(vertical, 0) * scale : 0;
        image.SetDpi(x > 0 ? x : double.NaN, y > 0 ? y : double.NaN);

        long orientation = entries.TryGetValue(TiffTags.Orientation, out TiffField turned) ? reader.Value(turned, 0) : 1;
        byte[]? attached = null;
        if (entries.TryGetValue(TiffTags.IccProfile, out TiffField icc))
        {
            ReadOnlySpan<byte> profile = reader.Bytes(icc);
            if (profile.IsEmpty || profile.Length > request.Limits.MaxIccBytes)
            {
                request.Reporter.Report(DiagnosticDescriptors.IccProfileIgnored, Location, deduplicationKey: "icc");
            }
            else
            {
                byte[] copy = profile.ToArray();
                IccColorSpace space = layout.Photometric switch { 0 or 1 => IccColorSpace.Gray, 5 => IccColorSpace.Cmyk, _ => IccColorSpace.Rgb };
                DecoderColorManagement.Apply(image, copy, space, request, Location);
                attached = copy;
            }
        }

        image.SetMetadata(new ImageMetadata
        {
            Orientation = orientation is >= 2 and <= 8 ? (ExifOrientation)orientation : ExifOrientation.Unspecified,
            IccProfile = attached,
        });
    }

    // The conversion of TIFF 6.0 section 21: the codes are scaled by ReferenceBlackWhite, and the luma coefficients give R, G and B.
    private readonly struct YCbCr
    {
        private readonly double _lumaRed;
        private readonly double _lumaGreen;
        private readonly double _lumaBlue;
        private readonly double[] _reference;

        private YCbCr(double red, double green, double blue, double[] reference)
        {
            _lumaRed = red;
            _lumaGreen = green;
            _lumaBlue = blue;
            _reference = reference;
        }

        internal static YCbCr Read(scoped TiffReader reader, Dictionary<int, TiffField> entries)
        {
            double[] luma = [0.299, 0.587, 0.114];
            double[] reference = [0, 255, 128, 255, 128, 255];
            if (entries.TryGetValue(TiffTags.YCbCrCoefficients, out TiffField coefficients) && coefficients.Count >= 3)
            {
                for (int i = 0; i < 3; i++)
                {
                    luma[i] = reader.Rational(coefficients, i);
                }
            }

            if (entries.TryGetValue(TiffTags.ReferenceBlackWhite, out TiffField pairs) && pairs.Count >= 6)
            {
                for (int i = 0; i < 6; i++)
                {
                    reference[i] = reader.Rational(pairs, i);
                }
            }

            return new YCbCr(luma[0], luma[1] == 0 ? 0.587 : luma[1], luma[2], reference);
        }

        // One row of the image out of a row of data units: the Y samples of the row in each unit, then its Cb and Cr.
        internal void Store(ReadOnlySpan<byte> row, int line, int horizontal, int vertical, int x0, int columns, int shift, Span<byte> output)
        {
            int unitBytes = (horizontal * vertical) + 2;
            int step = 1 << shift;
            for (int x = (-x0) & (step - 1); x < columns; x += step)
            {
                ReadOnlySpan<byte> unit = row.Slice(x / horizontal * unitBytes, unitBytes);
                double y = Scale(unit[(line * horizontal) + (x % horizontal)], 0, 255);
                double cb = Scale(unit[unitBytes - 2], 2, 127);
                double cr = Scale(unit[unitBytes - 1], 4, 127);
                double red = (cr * (2 - (2 * _lumaRed))) + y;
                double blue = (cb * (2 - (2 * _lumaBlue))) + y;
                double green = (y - (_lumaBlue * blue) - (_lumaRed * red)) / _lumaGreen;
                int at = ((x0 + x) >> shift) * 3;
                output[at] = Clamp(red);
                output[at + 1] = Clamp(green);
                output[at + 2] = Clamp(blue);
            }
        }

        private static byte Clamp(double value)
        {
            return double.IsNaN(value) ? (byte)0 : (byte)Math.Clamp(Math.Floor(value + 0.5), 0, 255);
        }

        private double Scale(int code, int pair, int range)
        {
            double span = _reference[pair + 1] - _reference[pair];
            return span == 0 ? 0 : (code - _reference[pair]) * range / span;
        }
    }
}
