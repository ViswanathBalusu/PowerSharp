// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.IO;
using System.Numerics;
using System.Threading;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>
/// The baseline JPEG encoder (ITU-T T.81 annex F.1, annex K; JFIF 1.02; spec 14 section 4.12, FR-IMG-196, FR-IMG-270..274, NFR-IMG-010): a
/// sequential, Huffman-coded, 8-bit frame (SOF0) of one gray component or of Y, Cb and Cr with 4:4:4, 4:2:2 or 4:2:0 sampling, in one
/// interleaved scan, written forward so that the stream need not seek.
/// </summary>
/// <remarks>
/// <para>
/// <b>Segments</b> in this order (FR-IMG-270): SOI; APP0 JFIF 1.02 with the density (dots per inch from <see cref="JpegEncoderOptions.Dpi"/>
/// or the resolution of the image, else units 0 with a 1:1 aspect ratio and no thumbnail); APP2 with the ICC profile in as many segments as
/// it needs, when the image has a profile that fits the colour model of the output and
/// <see cref="JpegEncoderOptions.EmbedProfile"/> is set; DQT with the tables of annex K.1 scaled by the quality (FR-IMG-271); SOF0; DHT with
/// the tables of annex K.3, or with the tables of annex K.2 for the statistics of the image when
/// <see cref="JpegEncoderOptions.OptimizeHuffman"/> is set (FR-IMG-272); DRI when a restart interval is set; SOS; the entropy-coded data
/// with byte stuffing and RSTn markers; EOI.
/// </para>
/// <para>
/// <b>Pixels</b> (FR-IMG-273, FR-IMG-274): pixels with alpha are composited on <see cref="JpegEncoderOptions.Background"/> (white by
/// default) and PS1421 is reported when some alpha was below 255. Gray formats are written as one component, the others as YCbCr. The
/// conversions, the transform and the quantization use integer arithmetic only (see <see cref="JpegBlockSource"/> and
/// <see cref="ForwardDct"/>), so identical pixels and options give identical bytes on every platform. Pixel formats without a JPEG
/// equivalent (<see cref="PixelFormat.Cmyk32"/> and the indexed formats, whose palette the image does not carry) are refused with PS1404, and
/// so is an image of more than 65,535 pixels in a dimension.
/// </para>
/// </remarks>
internal sealed class JpegEncoder : IImageEncoder
{
    private const int MaxDimension = 65_535;
    private const int IccChunkBytes = 65_519;
    private const int MaxIccChunks = 255;
    private const double DefaultDpi = 96.0;

    private static ReadOnlySpan<byte> JfifIdentifier => "JFIF\0"u8;

    private static ReadOnlySpan<byte> IccIdentifier => "ICC_PROFILE\0"u8;

    /// <inheritdoc />
    public ImageFormat Format => ImageFormat.Jpeg;

    /// <inheritdoc />
    public void Encode(RasterImage image, Stream output, EncoderOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(options);
        if (options is not JpegEncoderOptions jpeg)
        {
            throw new ArgumentException("The options are not JpegEncoderOptions.", nameof(options));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var reporter = new DiagnosticsReporter(jpeg.Diagnostics ?? DiagnosticsSinks.Null);
        RequireSupported(image, reporter);

        Rgba32 background = jpeg.Background ?? new Rgba32(255, 255, 255, 255);
        bool gray = IsGray(image.PixelFormat, background);
        JpegEncodeComponent[] components = CreateComponents(gray, jpeg.Subsampling);
        ushort[][] quantization = CreateQuantization(gray, jpeg.Quality);
        var source = new JpegBlockSource(image, components, quantization, background);

        HuffmanEncoder[] dcTables = [];
        HuffmanEncoder[] acTables = [];
        if (jpeg.Progressive)
        {
            // Every scan makes its own tables.
        }
        else if (jpeg.OptimizeHuffman)
        {
            int slots = gray ? 1 : 2;
            long[][] dcStats = NewStatistics(slots);
            long[][] acStats = NewStatistics(slots);
            CodeScan(source, components, writer: null, dcTables: null, acTables: null, dcStats, acStats, jpeg.RestartInterval, cancellationToken);
            dcTables = new HuffmanEncoder[slots];
            acTables = new HuffmanEncoder[slots];
            for (int slot = 0; slot < slots; slot++)
            {
                dcTables[slot] = HuffmanEncoder.Optimize(dcStats[slot]);
                acTables[slot] = HuffmanEncoder.Optimize(acStats[slot]);
            }
        }
        else
        {
            dcTables = gray ? [StandardDc(luminance: true)] : [StandardDc(luminance: true), StandardDc(luminance: false)];
            acTables = gray ? [StandardAc(luminance: true)] : [StandardAc(luminance: true), StandardAc(luminance: false)];
        }

        var writer = new JpegBitWriter(output);
        writer.WriteMarker(0xD8);
        WriteJfif(writer, image, jpeg);
        if (jpeg.EmbedProfile)
        {
            WriteProfile(writer, image.Profile is { } profile ? profile.Data.Span : default, gray, reporter);
        }

        if (jpeg.Progressive)
        {
            JpegProgressiveEncoder.WriteProgressive(writer, Transform(source, components, quantization, cancellationToken), jpeg.RestartInterval, cancellationToken);
        }
        else
        {
            WriteQuantization(writer, quantization);
            WriteFrame(writer, image, components);
            WriteHuffman(writer, dcTables, acTables);
            if (jpeg.RestartInterval > 0)
            {
                writer.WriteRaw([0xFF, 0xDD, 0x00, 0x04, (byte)(jpeg.RestartInterval >> 8), (byte)jpeg.RestartInterval]);
            }

            WriteScanHeader(writer, components);
            CodeScan(source, components, writer, dcTables, acTables, dcStats: null, acStats: null, jpeg.RestartInterval, cancellationToken);
            writer.AlignWithOnes();
        }

        writer.WriteMarker(0xD9);
        writer.Flush();
        output.Flush();

        if (source.SawTranslucency)
        {
            reporter.Report(DiagnosticDescriptors.JpegAlphaFlattened, new DiagnosticLocation(PartName: nameof(ImageFormat.Jpeg)));
        }

        reporter.Complete();
    }

    private static void RequireSupported(RasterImage image, DiagnosticsReporter reporter)
    {
        PixelFormat format = image.PixelFormat;
        if (format is PixelFormat.Cmyk32 or PixelFormat.Indexed1 or PixelFormat.Indexed2 or PixelFormat.Indexed4 or PixelFormat.Indexed8)
        {
            Refuse(reporter, "The JPEG encoder cannot write the pixel format " + format + ".");
        }

        if (image.Width > MaxDimension || image.Height > MaxDimension)
        {
            Refuse(reporter, "A JPEG image has at most 65,535 pixels in each dimension.");
        }
    }

    private static void Refuse(DiagnosticsReporter reporter, string message)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.ImageFeatureUnsupported;
        reporter.ReportAndThrow(descriptor, new UnsupportedFormatException(descriptor.Code, message));
    }

    // Gray pixels are written as one component; gray with alpha only when the background is gray too, else the composite has colour.
    private static bool IsGray(PixelFormat format, Rgba32 background)
    {
        return format switch
        {
            PixelFormat.Gray8 or PixelFormat.Gray16 => true,
            PixelFormat.GrayAlpha16 => background.R == background.G && background.G == background.B,
            _ => false,
        };
    }

    private static JpegEncodeComponent[] CreateComponents(bool gray, ChromaSubsampling subsampling)
    {
        if (gray)
        {
            return [new JpegEncodeComponent(1, 1, 1, 0)];
        }

        (int horizontal, int vertical) = subsampling switch
        {
            ChromaSubsampling.Yuv444 => (1, 1),
            ChromaSubsampling.Yuv422 => (2, 1),
            _ => (2, 2),
        };
        return
        [
            new JpegEncodeComponent(1, horizontal, vertical, 0),
            new JpegEncodeComponent(2, 1, 1, 1),
            new JpegEncodeComponent(3, 1, 1, 1),
        ];
    }

    private static ushort[][] CreateQuantization(bool gray, int quality)
    {
        ushort[] luminance = new ushort[JpegZigzag.BlockLength];
        JpegStandardTables.Scale(JpegStandardTables.LuminanceQuantization, quality, luminance);
        if (gray)
        {
            return [luminance];
        }

        ushort[] chrominance = new ushort[JpegZigzag.BlockLength];
        JpegStandardTables.Scale(JpegStandardTables.ChrominanceQuantization, quality, chrominance);
        return [luminance, chrominance];
    }

    private static HuffmanEncoder StandardDc(bool luminance)
    {
        return HuffmanEncoder.FromCounts(
            luminance ? JpegStandardTables.LuminanceDcCounts : JpegStandardTables.ChrominanceDcCounts,
            JpegStandardTables.DcSymbols);
    }

    private static HuffmanEncoder StandardAc(bool luminance)
    {
        return luminance
            ? HuffmanEncoder.FromCounts(JpegStandardTables.LuminanceAcCounts, JpegStandardTables.LuminanceAcSymbols)
            : HuffmanEncoder.FromCounts(JpegStandardTables.ChrominanceAcCounts, JpegStandardTables.ChrominanceAcSymbols);
    }

    private static long[][] NewStatistics(int slots)
    {
        long[][] statistics = new long[slots][];
        for (int slot = 0; slot < slots; slot++)
        {
            statistics[slot] = new long[HuffmanEncoder.MaxSymbols];
        }

        return statistics;
    }

    // APP0: JFIF 1.02, density units 1 (dots per inch) or 0 (aspect ratio only), no thumbnail (JFIF section 2.2.1).
    private static void WriteJfif(JpegBitWriter writer, RasterImage image, JpegEncoderOptions options)
    {
        double dpiX;
        double dpiY;
        bool dense;
        if (options.Dpi is { } dpi)
        {
            dpiX = dpi;
            dpiY = dpi;
            dense = true;
        }
        else if (image.DpiX != DefaultDpi || image.DpiY != DefaultDpi)
        {
            dpiX = image.DpiX;
            dpiY = image.DpiY;
            dense = true;
        }
        else
        {
            dpiX = 1;
            dpiY = 1;
            dense = false;
        }

        Span<byte> segment = stackalloc byte[18];
        segment[0] = 0xFF;
        segment[1] = 0xE0;
        BinaryPrimitives.WriteUInt16BigEndian(segment[2..], 16);
        JfifIdentifier.CopyTo(segment[4..]);
        segment[9] = 1;
        segment[10] = 2;
        segment[11] = dense ? (byte)1 : (byte)0;
        BinaryPrimitives.WriteUInt16BigEndian(segment[12..], ToDensity(dpiX));
        BinaryPrimitives.WriteUInt16BigEndian(segment[14..], ToDensity(dpiY));
        segment[16] = 0;
        segment[17] = 0;
        writer.WriteRaw(segment);
    }

    private static ushort ToDensity(double dpi)
    {
        double rounded = Math.Round(dpi, MidpointRounding.AwayFromZero);
        return (ushort)Math.Clamp(rounded, 1.0, 65_535.0);
    }

    // APP2: the profile in chunks (ICC.1 annex B.4): "ICC_PROFILE", a zero, the 1-based number of the chunk and the number of chunks.
    private static void WriteProfile(JpegBitWriter writer, ReadOnlySpan<byte> profile, bool gray, DiagnosticsReporter reporter)
    {
        if (profile.IsEmpty)
        {
            return;
        }

        int chunks = (profile.Length + IccChunkBytes - 1) / IccChunkBytes;
        if (!ProfileFits(profile, gray) || chunks > MaxIccChunks)
        {
            reporter.Report(DiagnosticDescriptors.IccProfileIgnored, new DiagnosticLocation(PartName: nameof(ImageFormat.Jpeg)), deduplicationKey: "icc");
            return;
        }

        Span<byte> header = stackalloc byte[18];
        for (int chunk = 0; chunk < chunks; chunk++)
        {
            ReadOnlySpan<byte> data = profile.Slice(chunk * IccChunkBytes, Math.Min(IccChunkBytes, profile.Length - (chunk * IccChunkBytes)));
            header[0] = 0xFF;
            header[1] = 0xE2;
            BinaryPrimitives.WriteUInt16BigEndian(header[2..], (ushort)(2 + IccIdentifier.Length + 2 + data.Length));
            IccIdentifier.CopyTo(header[4..]);
            header[16] = (byte)(chunk + 1);
            header[17] = (byte)chunks;
            writer.WriteRaw(header);
            writer.WriteRaw(data);
        }
    }

    // An RGB profile goes with the colour output, a gray profile with the gray output (header bytes 16 to 19 and 36 to 39, ICC.1).
    private static bool ProfileFits(ReadOnlySpan<byte> profile, bool gray)
    {
        if (profile.Length < 128 || !profile.Slice(36, 4).SequenceEqual("acsp"u8))
        {
            return false;
        }

        return profile.Slice(16, 4).SequenceEqual(gray ? "GRAY"u8 : "RGB "u8);
    }

    private static void WriteQuantization(JpegBitWriter writer, ushort[][] tables)
    {
        int length = 2 + (tables.Length * 65);
        writer.WriteRaw([0xFF, 0xDB, (byte)(length >> 8), (byte)length]);
        for (int slot = 0; slot < tables.Length; slot++)
        {
            writer.WriteRaw([(byte)slot]);
            foreach (ushort value in tables[slot])
            {
                writer.WriteRaw([(byte)value]);
            }
        }
    }

    private static void WriteFrame(JpegBitWriter writer, RasterImage image, JpegEncodeComponent[] components)
    {
        int length = 8 + (components.Length * 3);
        Span<byte> header = stackalloc byte[10];
        header[0] = 0xFF;
        header[1] = 0xC0;
        BinaryPrimitives.WriteUInt16BigEndian(header[2..], (ushort)length);
        header[4] = 8;
        BinaryPrimitives.WriteUInt16BigEndian(header[5..], (ushort)image.Height);
        BinaryPrimitives.WriteUInt16BigEndian(header[7..], (ushort)image.Width);
        header[9] = (byte)components.Length;
        writer.WriteRaw(header);
        foreach (JpegEncodeComponent component in components)
        {
            writer.WriteRaw([component.Id, (byte)((component.Horizontal << 4) | component.Vertical), (byte)component.TableSlot]);
        }
    }

    private static void WriteHuffman(JpegBitWriter writer, HuffmanEncoder[] dcTables, HuffmanEncoder[] acTables)
    {
        int length = 2;
        foreach (HuffmanEncoder table in dcTables)
        {
            length += 17 + table.Symbols.Length;
        }

        foreach (HuffmanEncoder table in acTables)
        {
            length += 17 + table.Symbols.Length;
        }

        writer.WriteRaw([0xFF, 0xC4, (byte)(length >> 8), (byte)length]);
        for (int slot = 0; slot < dcTables.Length; slot++)
        {
            WriteHuffmanTable(writer, (byte)slot, dcTables[slot]);
            WriteHuffmanTable(writer, (byte)(0x10 | slot), acTables[slot]);
        }
    }

    private static void WriteHuffmanTable(JpegBitWriter writer, byte classAndSlot, HuffmanEncoder table)
    {
        writer.WriteRaw([classAndSlot]);
        writer.WriteRaw(table.Counts);
        writer.WriteRaw(table.Symbols);
    }

    private static void WriteScanHeader(JpegBitWriter writer, JpegEncodeComponent[] components)
    {
        int length = 6 + (components.Length * 2);
        writer.WriteRaw([0xFF, 0xDA, (byte)(length >> 8), (byte)length, (byte)components.Length]);
        foreach (JpegEncodeComponent component in components)
        {
            writer.WriteRaw([component.Id, (byte)((component.TableSlot << 4) | component.TableSlot)]);
        }

        writer.WriteRaw([0, 63, 0]);
    }

    // The coefficients of the whole image, which the scans of a progressive file go over one after the other; two bytes for each sample.
    private static JpegCoefficientImage Transform(JpegBlockSource source, JpegEncodeComponent[] components, ushort[][] quantization, CancellationToken cancellationToken)
    {
        short[][][] rows = new short[components.Length][][];
        for (int c = 0; c < components.Length; c++)
        {
            rows[c] = new short[source.McuRows * components[c].Vertical][];
            for (int row = 0; row < rows[c].Length; row++)
            {
                rows[c][row] = new short[source.McusPerRow * components[c].Horizontal * ForwardDct.BlockLength];
            }
        }

        for (int mcuRow = 0; mcuRow < source.McuRows; mcuRow++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReadOnlySpan<short> blocks = source.GetMcuRow(mcuRow);
            for (int mcu = 0; mcu < source.McusPerRow; mcu++)
            {
                for (int c = 0; c < components.Length; c++)
                {
                    for (int block = 0; block < components[c].Horizontal * components[c].Vertical; block++)
                    {
                        (int by, int bx) = Math.DivRem(block, components[c].Horizontal);
                        Span<short> line = rows[c][(mcuRow * components[c].Vertical) + by];
                        blocks[..ForwardDct.BlockLength].CopyTo(line[(((mcu * components[c].Horizontal) + bx) * ForwardDct.BlockLength)..]);
                        blocks = blocks[ForwardDct.BlockLength..];
                    }
                }
            }
        }

        return new JpegCoefficientImage(
            source.Width,
            source.Height,
            Array.ConvertAll(components, static c => new JpegCoefficientComponent(c.Id, c.Horizontal, c.Vertical, c.TableSlot, c.TableSlot)),
            quantization,
            (component, row) => rows[component][row]);
    }

    // The entropy-coded segment (T.81 F.1.2): writes the blocks with the tables, or only counts the symbols when the tables are not known yet.
    private static void CodeScan(
        JpegBlockSource source,
        JpegEncodeComponent[] components,
        JpegBitWriter? writer,
        HuffmanEncoder[]? dcTables,
        HuffmanEncoder[]? acTables,
        long[][]? dcStats,
        long[][]? acStats,
        int restartInterval,
        CancellationToken cancellationToken)
    {
        int[] predictors = new int[components.Length];
        ReadOnlySpan<int> blockComponents = source.BlockComponents;
        int mcuIndex = 0;
        int restartNumber = 0;
        for (int row = 0; row < source.McuRows; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReadOnlySpan<short> blocks = source.GetMcuRow(row);
            for (int mcu = 0; mcu < source.McusPerRow; mcu++, mcuIndex++)
            {
                if (restartInterval > 0 && mcuIndex > 0 && mcuIndex % restartInterval == 0)
                {
                    if (writer is not null)
                    {
                        writer.AlignWithOnes();
                        writer.WriteMarker((byte)(0xD0 + (restartNumber & 7)));
                    }

                    restartNumber++;
                    Array.Clear(predictors);
                }

                for (int b = 0; b < blockComponents.Length; b++)
                {
                    int component = blockComponents[b];
                    int slot = components[component].TableSlot;
                    ReadOnlySpan<short> block = blocks.Slice(((mcu * blockComponents.Length) + b) * ForwardDct.BlockLength, ForwardDct.BlockLength);
                    if (writer is not null)
                    {
                        CodeBlock(block, ref predictors[component], writer, dcTables![slot], acTables![slot], null, null);
                    }
                    else
                    {
                        CodeBlock(block, ref predictors[component], null, null, null, dcStats![slot], acStats![slot]);
                    }
                }
            }
        }
    }

    // One block (T.81 F.1.2.1 and F.1.2.2): the DC difference as a size and its bits, the AC coefficients as run and size symbols with
    // ZRL (0xF0) for runs of 16 zeros and EOB (0x00) for the zeros up to the end.
    private static void CodeBlock(
        ReadOnlySpan<short> block,
        ref int predictor,
        JpegBitWriter? writer,
        HuffmanEncoder? dc,
        HuffmanEncoder? ac,
        long[]? dcStats,
        long[]? acStats)
    {
        int difference = block[0] - predictor;
        predictor = block[0];
        int size = SizeOf(difference);
        Emit(writer, dc, dcStats, size, difference, size);

        int run = 0;
        for (int k = 1; k < ForwardDct.BlockLength; k++)
        {
            int value = block[k];
            if (value == 0)
            {
                run++;
                continue;
            }

            while (run >= 16)
            {
                Emit(writer, ac, acStats, 0xF0, 0, 0);
                run -= 16;
            }

            int category = SizeOf(value);
            Emit(writer, ac, acStats, (run << 4) | category, value, category);
            run = 0;
        }

        if (run > 0)
        {
            Emit(writer, ac, acStats, 0x00, 0, 0);
        }
    }

    // The number of bits of the magnitude: the category of T.81 table F.1.
    private static int SizeOf(int value)
    {
        int magnitude = Math.Abs(value);
        return magnitude == 0 ? 0 : BitOperations.Log2((uint)magnitude) + 1;
    }

    // Writes (or counts) a symbol and the extra bits of the value: the value itself, or its ones' complement when it is negative.
    private static void Emit(JpegBitWriter? writer, HuffmanEncoder? table, long[]? statistics, int symbol, int value, int size)
    {
        if (writer is null)
        {
            statistics![symbol]++;
            return;
        }

        table!.Write(writer, symbol);
        if (size > 0)
        {
            uint bits = (uint)(value < 0 ? value - 1 : value) & ((1u << size) - 1);
            writer.PutBits(bits, size);
        }
    }
}
