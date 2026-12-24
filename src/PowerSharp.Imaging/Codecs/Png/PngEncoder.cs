// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.Png;

/// <summary>
/// The PNG encoder (W3C PNG Third Edition; spec 14 section 4.11, FR-IMG-196, FR-IMG-230..233, NFR-IMG-010): looks at the pixels to choose
/// the smallest lossless colour model (or takes the one that <see cref="PngEncoderOptions.ColorMode"/> names), filters every scanline,
/// compresses the result with <see cref="ZLibStream"/> and writes the chunks forward, so the stream need not seek.
/// </summary>
/// <remarks>
/// <para>
/// <b>Chunks</b> in this order (FR-IMG-231): IHDR; iCCP when the image has a usable ICC profile, otherwise sRGB when
/// <see cref="PngEncoderOptions.WriteSrgbChunk"/> is set; pHYs when a resolution is to be written; PLTE and tRNS of a palette image; IDAT
/// chunks of at most 256 KiB of compressed data; IEND. No tIME, text or other chunk is written. An ICC profile is written only when its colour
/// space fits the colour type (PNG section 11.3.2.3): an RGB profile only with colour, a gray profile only with gray.
/// </para>
/// <para>
/// <b>Auto mode</b> (FR-IMG-230) scans the image once for the number of distinct RGBA values (up to 256), whether R = G = B everywhere,
/// whether any alpha is below the maximum and whether a 16-bit source has samples that 8 bits cannot hold, and then takes the candidate with
/// the fewest bytes before compression: a palette (1, 2, 4 or 8 bits per index, translucent entries first so that tRNS is short) or the
/// direct model (gray at 1, 2, 4, 8 or 16 bits, gray and alpha, RGB or RGBA), where an alpha channel exists only when some alpha is below
/// the maximum. A tie takes the direct model.
/// </para>
/// <para>
/// <b>Determinism</b> (FR-IMG-196, NFR-IMG-010): palette order, filter choice (ties go to the lower filter type) and the order of rows are
/// fixed, so identical pixels and options give identical bytes. The Deflate bytes come from the runtime's zlib, which may change between
/// .NET runtime versions. Pixel formats without a PNG equivalent (<see cref="PixelFormat.Cmyk32"/> and the indexed formats, whose palette
/// the image does not carry) are refused with PS1404.
/// </para>
/// </remarks>
internal sealed class PngEncoder : IImageEncoder
{
    /// <summary>The most bytes of compressed data in one IDAT chunk (FR-IMG-231).</summary>
    internal const int IdatChunkBytes = 256 * 1024;

    /// <summary>The sequence number of <see cref="WriteImageData"/> that asks for IDAT chunks.</summary>
    internal const long NoSequence = -1;

    private const int IhdrBytes = 13;
    private const double InchesPerMetre = 0.0254;
    private const double DefaultDpi = 96.0;
    private const string IccProfileName = "ICC Profile";

    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <inheritdoc />
    public ImageFormat Format => ImageFormat.Png;

    /// <inheritdoc />
    public void Encode(RasterImage image, Stream output, EncoderOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(options);
        if (options is not PngEncoderOptions png)
        {
            throw new ArgumentException("The options are not PngEncoderOptions.", nameof(options));
        }

        cancellationToken.ThrowIfCancellationRequested();
        RequireSupported(image.PixelFormat);
        PngProfileKind profile = ClassifyProfile(image.Profile is { } attached ? attached.Data.Span : default);
        var plan = PngEncodingPlan.Create(image, png, profile, cancellationToken);

        WriteStart(output, image, png, plan);
        if (plan.Palette is not null)
        {
            WritePalette(output, plan);
        }

        WriteImageData(output, image, png, plan, NoSequence, cancellationToken);
        WriteChunk(output, "IEND"u8, []);
    }

    /// <summary>Checks that an image can be written and gives the plan for it, for the writer of animations.</summary>
    internal static PngEncodingPlan CreatePlan(RasterImage image, PngEncoderOptions options, CancellationToken cancellationToken)
    {
        RequireSupported(image.PixelFormat);
        return PngEncodingPlan.Create(image, options, ClassifyProfile(image.Profile is { } attached ? attached.Data.Span : default), cancellationToken);
    }

    /// <summary>Writes the signature and the chunks before the palette.</summary>
    internal static void WriteStart(Stream output, RasterImage image, PngEncoderOptions options, PngEncodingPlan plan)
    {
        output.Write(Signature);
        WriteHeader(output, image, plan);
        WriteColorChunk(output, image, options, plan);
        WritePhysicalSize(output, image, options);
    }

    private static void RequireSupported(PixelFormat format)
    {
        if (format is PixelFormat.Cmyk32 or PixelFormat.Indexed1 or PixelFormat.Indexed2 or PixelFormat.Indexed4 or PixelFormat.Indexed8)
        {
            DiagnosticDescriptor descriptor = DiagnosticDescriptors.ImageFeatureUnsupported;
            new DiagnosticsReporter(DiagnosticsSinks.Null).ReportAndThrow(
                descriptor,
                new UnsupportedFormatException(descriptor.Code, "The PNG encoder cannot write the pixel format " + format + "."));
        }
    }

    // The colour space of an ICC profile (bytes 16 to 19 of the header), as far as PNG cares: RGB or gray; a profile of any other kind is not written.
    private static PngProfileKind ClassifyProfile(ReadOnlySpan<byte> profile)
    {
        if (profile.Length < 128 || !profile.Slice(36, 4).SequenceEqual("acsp"u8))
        {
            return PngProfileKind.None;
        }

        ReadOnlySpan<byte> space = profile.Slice(16, 4);
        if (space.SequenceEqual("RGB "u8))
        {
            return PngProfileKind.Rgb;
        }

        return space.SequenceEqual("GRAY"u8) ? PngProfileKind.Gray : PngProfileKind.None;
    }

    private static void WriteHeader(Stream output, RasterImage image, PngEncodingPlan plan)
    {
        Span<byte> data = stackalloc byte[IhdrBytes];
        BinaryPrimitives.WriteUInt32BigEndian(data, (uint)image.Width);
        BinaryPrimitives.WriteUInt32BigEndian(data[4..], (uint)image.Height);
        data[8] = (byte)plan.BitDepth;
        data[9] = plan.ColorType;
        data[10] = 0;
        data[11] = 0;
        data[12] = 0;
        WriteChunk(output, "IHDR"u8, data);
    }

    private static void WriteColorChunk(Stream output, RasterImage image, PngEncoderOptions options, PngEncodingPlan plan)
    {
        if (plan.ProfileFits)
        {
            WriteProfile(output, image.Profile!.Data.Span, options.Level);
        }
        else if (options.WriteSrgbChunk)
        {
            // Rendering intent 0, perceptual.
            WriteChunk(output, "sRGB"u8, [0]);
        }
    }

    // iCCP: profile name, NUL, compression method 0, zlib stream of the profile (PNG section 11.3.2.3).
    private static void WriteProfile(Stream output, ReadOnlySpan<byte> profile, CompressionLevel level)
    {
        using var data = new MemoryStream();
        data.Write(System.Text.Encoding.Latin1.GetBytes(IccProfileName));
        data.WriteByte(0);
        data.WriteByte(0);
        using (var zlib = new ZLibStream(data, level, leaveOpen: true))
        {
            zlib.Write(profile);
        }

        WriteChunk(output, "iCCP"u8, data.ToArray());
    }

    private static void WritePhysicalSize(Stream output, RasterImage image, PngEncoderOptions options)
    {
        double dpiX;
        double dpiY;
        if (options.Dpi is { } dpi)
        {
            dpiX = dpi;
            dpiY = dpi;
        }
        else if (image.DpiX != DefaultDpi || image.DpiY != DefaultDpi)
        {
            dpiX = image.DpiX;
            dpiY = image.DpiY;
        }
        else
        {
            return;
        }

        Span<byte> data = stackalloc byte[9];
        BinaryPrimitives.WriteUInt32BigEndian(data, ToPixelsPerMetre(dpiX));
        BinaryPrimitives.WriteUInt32BigEndian(data[4..], ToPixelsPerMetre(dpiY));
        data[8] = 1;
        WriteChunk(output, "pHYs"u8, data);
    }

    private static uint ToPixelsPerMetre(double dpi)
    {
        return (uint)Math.Round(dpi / InchesPerMetre, MidpointRounding.AwayFromZero);
    }

    private static void WritePalette(Stream output, PngEncodingPlan plan)
    {
        PngPalette palette = plan.Palette!;
        byte[] colors = new byte[palette.Count * 3];
        for (int index = 0; index < palette.Count; index++)
        {
            uint color = palette.Colors[index];
            colors[index * 3] = (byte)(color >> 24);
            colors[(index * 3) + 1] = (byte)(color >> 16);
            colors[(index * 3) + 2] = (byte)(color >> 8);
        }

        WriteChunk(output, "PLTE"u8, colors);
        if (palette.TranslucentCount > 0)
        {
            byte[] alpha = new byte[palette.TranslucentCount];
            for (int index = 0; index < alpha.Length; index++)
            {
                alpha[index] = (byte)palette.Colors[index];
            }

            WriteChunk(output, "tRNS"u8, alpha);
        }
    }

    /// <summary>Writes the pixels as IDAT chunks or, from a first sequence number on, as the fdAT chunks of an animation.</summary>
    /// <returns>The sequence number after the last one used.</returns>
    internal static long WriteImageData(Stream output, RasterImage image, PngEncoderOptions options, PngEncodingPlan plan, long sequence, CancellationToken cancellationToken)
    {
        int width = image.Width;
        int rawBytes = plan.GetRowBytes(width);
        bool filtered = plan.BitDepth >= 8 && plan.ColorType != 3;
        int unit = Math.Max(1, plan.BitsPerPixel / 8);
        PngFilterStrategy strategy = filtered ? options.Filter : PngFilterStrategy.None;
        byte[] rawBuffer = ArrayPool<byte>.Shared.Rent(rawBytes);
        byte[] previousBuffer = ArrayPool<byte>.Shared.Rent(rawBytes);
        byte[] lineBuffer = ArrayPool<byte>.Shared.Rent(rawBytes + 1);
        byte[] scratchBuffer = ArrayPool<byte>.Shared.Rent(rawBytes);
        ushort[] samples = ArrayPool<ushort>.Shared.Rent(width * 4);
        try
        {
            previousBuffer.AsSpan(0, rawBytes).Clear();
            using var idat = new IdatStream(output, sequence);
            using (var zlib = new ZLibStream(idat, options.Level, leaveOpen: true))
            {
                for (int y = 0; y < image.Height; y++)
                {
                    if ((y % PartialDecodePolicy.CancellationRowInterval) == 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }

                    PngPixels.ReadRow(image, y, samples.AsSpan(0, width * 4));
                    Span<byte> raw = rawBuffer.AsSpan(0, rawBytes);
                    plan.PackRow(samples.AsSpan(0, width * 4), width, raw);
                    Span<byte> line = lineBuffer.AsSpan(0, rawBytes + 1);
                    PngFilterSelector.Apply(strategy, unit, raw, previousBuffer.AsSpan(0, rawBytes), line, scratchBuffer.AsSpan(0, rawBytes));
                    zlib.Write(line);
                    (rawBuffer, previousBuffer) = (previousBuffer, rawBuffer);
                }
            }

            return idat.Finish();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rawBuffer);
            ArrayPool<byte>.Shared.Return(previousBuffer);
            ArrayPool<byte>.Shared.Return(lineBuffer);
            ArrayPool<byte>.Shared.Return(scratchBuffer);
            ArrayPool<ushort>.Shared.Return(samples);
        }
    }

    // A chunk: the length, the type, the data and the CRC-32 of type and data (PNG section 5.3).
    internal static void WriteChunk(Stream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> header = stackalloc byte[8];
        BinaryPrimitives.WriteUInt32BigEndian(header, (uint)data.Length);
        type.CopyTo(header[4..]);
        output.Write(header);
        output.Write(data);
        Span<byte> crc = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, PngCrc32.Compute(type, data));
        output.Write(crc);
    }

    // The stream that the compressor writes to: it cuts the compressed bytes into IDAT chunks of at most IdatChunkBytes.
    private sealed class IdatStream : Stream
    {
        private readonly Stream _output;
        private readonly byte[] _buffer = new byte[IdatChunkBytes];
        private readonly int _start;
        private long _sequence;
        private int _length;

        internal IdatStream(Stream output, long sequence)
        {
            _output = output;
            _sequence = sequence;
            _start = sequence == NoSequence ? 0 : sizeof(uint);
            _length = _start;
        }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            Write(buffer.AsSpan(offset, count));
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            while (!buffer.IsEmpty)
            {
                int count = Math.Min(buffer.Length, _buffer.Length - _length);
                buffer[..count].CopyTo(_buffer.AsSpan(_length));
                _length += count;
                buffer = buffer[count..];
                if (_length == _buffer.Length)
                {
                    Emit();
                }
            }
        }

        public override void Flush()
        {
        }

        /// <summary>Writes the bytes that are left as the last chunk and returns the next sequence number.</summary>
        internal long Finish()
        {
            if (_length > _start)
            {
                Emit();
            }

            return _sequence;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        private void Emit()
        {
            if (_sequence != NoSequence)
            {
                BinaryPrimitives.WriteUInt32BigEndian(_buffer, (uint)_sequence++);
            }

            WriteChunk(_output, _sequence == NoSequence ? "IDAT"u8 : "fdAT"u8, _buffer.AsSpan(0, _length));
            _length = _start;
        }
    }
}

/// <summary>The palette of a PNG image: the colours as 0xRRGGBBAA, the translucent ones first.</summary>
internal sealed class PngPalette
{
    private readonly Dictionary<uint, byte> _indices;

    /// <summary>Initializes a palette.</summary>
    /// <param name="colors">The colours in file order as 0xRRGGBBAA, in the order that the palette gets: translucent entries first.</param>
    /// <param name="translucentCount">The number of leading entries whose alpha is below 255.</param>
    internal PngPalette(uint[] colors, int translucentCount)
    {
        Colors = colors;
        TranslucentCount = translucentCount;
        _indices = new Dictionary<uint, byte>(colors.Length);
        for (int index = 0; index < colors.Length; index++)
        {
            _indices[colors[index]] = (byte)index;
        }
    }

    /// <summary>Gets the colours as 0xRRGGBBAA.</summary>
    internal uint[] Colors { get; }

    /// <summary>Gets the number of entries.</summary>
    internal int Count => Colors.Length;

    /// <summary>Gets the number of leading entries that are not opaque, which is the length of the tRNS chunk.</summary>
    internal int TranslucentCount { get; }

    /// <summary>Gets the index of a colour.</summary>
    /// <param name="color">The colour as 0xRRGGBBAA; it is in the palette.</param>
    /// <returns>The index.</returns>
    internal byte IndexOf(uint color)
    {
        return _indices[color];
    }
}
