// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Threading;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.Tiff;

/// <summary>
/// One page to be written: its compressed strips and the entries of its IFD. The layout is the IFD, the values that do not fit in an
/// entry, and the strips, so the page can be written forward once its place in the file is known.
/// </summary>
internal sealed class TiffPage
{
    // The name and the stable part of the package version: what follows a plus sign names the build, which must not change the bytes.
    private static readonly byte[] s_software = Software();

    private readonly bool _bigEndian;
    private readonly SortedList<int, Entry> _entries = [];
    private readonly List<byte[]> _strips = [];

    private TiffPage(bool bigEndian)
    {
        _bigEndian = bigEndian;
    }

    /// <summary>Where the offset of the next IFD is, from the start of the page.</summary>
    internal int NextFieldOffset => 2 + (12 * _entries.Count);

    /// <summary>Where the value of the PageNumber entry is, from the start of the page.</summary>
    internal int PageNumberOffset => 2 + (12 * _entries.IndexOfKey(TiffTags.PageNumber)) + 8;

    /// <summary>Where the value of the NewSubfileType entry is, from the start of the page.</summary>
    internal int SubfileTypeOffset => 2 + (12 * _entries.IndexOfKey(TiffTags.NewSubfileType)) + 8;

    /// <summary>Compresses an image into a page.</summary>
    /// <param name="image">The image.</param>
    /// <param name="options">The options.</param>
    /// <param name="pageName">The name of the page, or <see langword="null"/>.</param>
    /// <param name="pageNumber">The number of a page of a document, or -1 for a single image.</param>
    /// <param name="bigEndian">The byte order of the file.</param>
    /// <param name="cancellationToken">The token.</param>
    internal static TiffPage Create(RasterImage image, TiffEncoderOptions options, string? pageName, int pageNumber, bool bigEndian, CancellationToken cancellationToken)
    {
        int compression = CompressionNumber(options.Compression);
        PixelFormat format = image.PixelFormat;
        bool bilevel = format == PixelFormat.Indexed1;
        bool palette = format is PixelFormat.Indexed4 or PixelFormat.Indexed8;
        if (compression is TiffTags.CompressionCcittRle or TiffTags.CompressionGroup3 or TiffTags.CompressionGroup4 && !bilevel)
        {
            throw new ArgumentException("A CCITT compression needs a 1-bit image; the pixel format is " + format + ".", nameof(image));
        }

        if (palette && options.Palette.IsEmpty)
        {
            throw new ArgumentException("An image of the pixel format " + format + " needs TiffEncoderOptions.Palette.", nameof(options));
        }

        if (!bilevel && !palette)
        {
            CodecSupport.RequireEncodable(image, "TIFF");
        }

        // The format the samples are stored from, the colour model, and the alpha sample.
        (PixelFormat stored, int photometric, int samples, int bits, bool alpha) = format switch
        {
            PixelFormat.Indexed1 => (format, compression is TiffTags.CompressionCcittRle or TiffTags.CompressionGroup3 or TiffTags.CompressionGroup4 ? 0 : 1, 1, 1, false),
            PixelFormat.Indexed4 => (format, 3, 1, 4, false),
            PixelFormat.Indexed8 => (format, 3, 1, 8, false),
            PixelFormat.Gray8 => (format, 1, 1, 8, false),
            PixelFormat.Gray16 => (format, 1, 1, 16, false),
            PixelFormat.GrayAlpha16 => (format, 1, 2, 8, true),
            PixelFormat.Rgb24 => (format, 2, 3, 8, false),
            PixelFormat.Rgb48 => (format, 2, 3, 16, false),
            PixelFormat.Rgba64 => (format, 2, 4, 16, true),
            PixelFormat.Cmyk32 => (format, 5, 4, 8, false),
            _ => (PixelFormat.Rgba32, 2, 4, 8, true),
        };

        var page = new TiffPage(bigEndian);
        int width = image.Width;
        int height = image.Height;
        int rowBytes = checked((int)((((long)width * samples * bits) + 7) / 8));
        int rowsPerStrip = Math.Clamp(options.StripTargetBytes / rowBytes, 1, height);
        bool predictor = options.HorizontalPredictor
            && ((compression == TiffTags.CompressionLzw && bits >= 8) || (compression == TiffTags.CompressionDeflate && bits == 8));
        page.Compress(image, stored, compression, rowBytes, rowsPerStrip, samples, bits, predictor, cancellationToken);

        // 0 for a file of one page; TiffWriter writes 2 and sets the first page back to 0 when it stays the only one.
        page.Longs(TiffTags.NewSubfileType, pageNumber >= 0 ? 2u : 0u);
        if (pageNumber >= 0)
        {
            page.Shorts(TiffTags.PageNumber, (ushort)pageNumber, 0);
        }

        page.Longs(TiffTags.ImageWidth, (uint)width);
        page.Longs(TiffTags.ImageLength, (uint)height);
        ushort[] bitsPerSample = new ushort[samples];
        Array.Fill(bitsPerSample, (ushort)bits);
        page.Shorts(TiffTags.BitsPerSample, bitsPerSample);
        page.Shorts(TiffTags.Compression, (ushort)compression);
        page.Shorts(TiffTags.Photometric, (ushort)photometric);
        page.Longs(TiffTags.StripOffsets, new uint[page._strips.Count]);
        page.Shorts(TiffTags.SamplesPerPixel, (ushort)samples);
        page.Longs(TiffTags.RowsPerStrip, (uint)rowsPerStrip);
        uint[] counts = new uint[page._strips.Count];
        for (int i = 0; i < counts.Length; i++)
        {
            counts[i] = (uint)page._strips[i].Length;
        }

        page.Longs(TiffTags.StripByteCounts, counts);
        _ = CodecSupport.TryGetDpi(image, options.Dpi, out double x, out double y);
        page.Rational(TiffTags.XResolution, x);
        page.Rational(TiffTags.YResolution, y);
        page.Shorts(TiffTags.PlanarConfiguration, 1);
        page.Shorts(TiffTags.ResolutionUnit, 2);
        page.Add(TiffTags.Software, TiffTags.TypeAscii, s_software.Length, s_software);
        if (palette)
        {
            page.ColourMap(options.Palette.Span, 1 << bits);
        }

        if (pageName is not null)
        {
            byte[] name = Encoding.UTF8.GetBytes(pageName + "\0");
            page.Add(TiffTags.PageName, TiffTags.TypeAscii, name.Length, name);
        }

        if (compression == TiffTags.CompressionGroup3)
        {
            page.Longs(TiffTags.T4Options, 0);
        }
        else if (compression == TiffTags.CompressionGroup4)
        {
            page.Longs(TiffTags.T6Options, 0);
        }

        if (predictor)
        {
            page.Shorts(TiffTags.Predictor, 2);
        }

        if (photometric == 5)
        {
            page.Shorts(TiffTags.InkSet, 1);
        }

        if (alpha)
        {
            page.Shorts(TiffTags.ExtraSamples, 2);
        }

        IccColorSpace space = photometric switch { 2 => IccColorSpace.Rgb, 5 => IccColorSpace.Cmyk, _ => IccColorSpace.Gray };
        if (!bilevel && !palette && image.Profile is { } profile && profile.ColorSpace == space)
        {
            byte[] data = profile.Data.ToArray();
            page.Add(TiffTags.IccProfile, TiffTags.TypeUndefined, data.Length, data);
        }

        return page;
    }

    /// <summary>The bytes of the page at a position of the file, without the padding that makes the next position even.</summary>
    internal long Length()
    {
        long length = 2 + (12L * _entries.Count) + 4;
        foreach (Entry entry in _entries.Values)
        {
            if (entry.Value.Length > 4)
            {
                length += entry.Value.Length + (entry.Value.Length & 1);
            }
        }

        foreach (byte[] strip in _strips)
        {
            length += strip.Length + (strip.Length & 1);
        }

        return length;
    }

    /// <summary>Writes the page.</summary>
    /// <param name="output">The stream, positioned at <paramref name="position"/> of the file.</param>
    /// <param name="position">The even offset of the page from the start of the file.</param>
    /// <param name="next">The offset of the next IFD, or 0.</param>
    internal void Write(Stream output, long position, uint next)
    {
        if (position + Length() > uint.MaxValue)
        {
            throw new InvalidOperationException("A classic TIFF file cannot be larger than 4 GiB.");
        }

        long at = position + 2 + (12L * _entries.Count) + 4;
        long strip = at;
        foreach (Entry entry in _entries.Values)
        {
            if (entry.Value.Length > 4)
            {
                strip += entry.Value.Length + (entry.Value.Length & 1);
            }
        }

        byte[] offsets = _entries[TiffTags.StripOffsets].Value;
        for (int i = 0; i < _strips.Count; i++)
        {
            Put32(offsets.AsSpan(i * 4), (uint)strip);
            strip += _strips[i].Length + (_strips[i].Length & 1);
        }

        Span<byte> field = stackalloc byte[12];
        Put16(field, (ushort)_entries.Count);
        output.Write(field[..2]);
        foreach ((int tag, Entry entry) in _entries)
        {
            field.Clear();
            Put16(field, (ushort)tag);
            Put16(field[2..], (ushort)entry.Type);
            Put32(field[4..], (uint)entry.Count);
            if (entry.Value.Length <= 4)
            {
                entry.Value.CopyTo(field[8..]);
            }
            else
            {
                Put32(field[8..], (uint)at);
                at += entry.Value.Length + (entry.Value.Length & 1);
            }

            output.Write(field);
        }

        Put32(field, next);
        output.Write(field[..4]);
        foreach (Entry entry in _entries.Values)
        {
            if (entry.Value.Length > 4)
            {
                WritePadded(output, entry.Value);
            }
        }

        foreach (byte[] data in _strips)
        {
            WritePadded(output, data);
        }
    }

    /// <summary>Gives the BigTIFF directory of a page that <see cref="Write"/> has written at a position.</summary>
    internal BigTiffDirectory CreateDirectory(long position)
    {
        var directory = new BigTiffDirectory(_bigEndian);
        long at = position + 2 + (12L * _entries.Count) + 4;
        foreach ((int tag, Entry entry) in _entries)
        {
            directory.Add(tag, entry.Type, entry.Count, entry.Value, at);
            if (entry.Value.Length > 4)
            {
                at += entry.Value.Length + (entry.Value.Length & 1);
            }
        }

        return directory;
    }

    /// <summary>Writes the strips and the large values of a page of a BigTIFF file, without its directory.</summary>
    /// <param name="output">The stream, positioned at <paramref name="position"/> of the file.</param>
    /// <param name="position">The even offset from the start of the file.</param>
    /// <param name="end">Receives the offset after the last byte written.</param>
    internal BigTiffDirectory WriteBig(Stream output, long position, out long end)
    {
        byte[] offsets = new byte[8L * _strips.Count];
        for (int i = 0; i < _strips.Count; i++)
        {
            BigTiffDirectory.Put(offsets.AsSpan(i * 8), position, 8, _bigEndian);
            WritePadded(output, _strips[i]);
            position += _strips[i].Length + (_strips[i].Length & 1);
        }

        _entries[TiffTags.StripOffsets] = new Entry(TiffTags.TypeLong8, _strips.Count, offsets);
        var directory = new BigTiffDirectory(_bigEndian);
        foreach ((int tag, Entry entry) in _entries)
        {
            directory.Add(tag, entry.Type, entry.Count, entry.Value, position);
            if (entry.Value.Length > BigTiffDirectory.InlineBytes)
            {
                WritePadded(output, entry.Value);
                position += entry.Value.Length + (entry.Value.Length & 1);
            }
        }

        end = position;
        return directory;
    }

    private static void WritePadded(Stream output, byte[] data)
    {
        output.Write(data);
        if ((data.Length & 1) != 0)
        {
            output.WriteByte(0);
        }
    }

    private static int CompressionNumber(TiffCompression compression)
    {
        switch (compression)
        {
            case TiffCompression.None:
                return TiffTags.CompressionNone;
            case TiffCompression.PackBits:
                return TiffTags.CompressionPackBits;
            case TiffCompression.Lzw:
                return TiffTags.CompressionLzw;
            case TiffCompression.Deflate:
                return TiffTags.CompressionDeflate;
            case TiffCompression.CcittRle:
                return TiffTags.CompressionCcittRle;
            case TiffCompression.CcittGroup3:
                return TiffTags.CompressionGroup3;
            case TiffCompression.CcittGroup4:
                return TiffTags.CompressionGroup4;
            default:
                DiagnosticDescriptor descriptor = DiagnosticDescriptors.ImageFeatureUnsupported;
                new DiagnosticsReporter(DiagnosticsSinks.Null).ReportAndThrow(
                    descriptor,
                    new UnsupportedFormatException(descriptor.Code, "The TIFF encoder does not write the JPEG compression."));
                return 0;
        }
    }

    private void Compress(
        RasterImage image,
        PixelFormat stored,
        int compression,
        int rowBytes,
        int rowsPerStrip,
        int samples,
        int bits,
        bool predictor,
        CancellationToken cancellationToken)
    {
        bool fax = compression is TiffTags.CompressionCcittRle or TiffTags.CompressionGroup3 or TiffTags.CompressionGroup4;
        byte[] raw = ArrayPool<byte>.Shared.Rent(checked(rowBytes * rowsPerStrip));
        try
        {
            using var buffer = new MemoryStream();
            for (int first = 0; first < image.Height; first += rowsPerStrip)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int rows = Math.Min(rowsPerStrip, image.Height - first);
                buffer.SetLength(0);
                if (fax)
                {
                    TiffCcittBridge.Encode(image, first, rows, compression, buffer, cancellationToken);
                    _strips.Add(buffer.ToArray());
                    continue;
                }

                for (int y = 0; y < rows; y++)
                {
                    Span<byte> row = raw.AsSpan(y * rowBytes, rowBytes);
                    if (stored == image.PixelFormat)
                    {
                        image.GetRowSpan(first + y)[..rowBytes].CopyTo(row);
                    }
                    else
                    {
                        PixelConverter.ConvertRow(image.GetRowSpan(first + y), image.PixelFormat, row, stored, image.Width);
                    }

                    int used = (int)(((long)image.Width * bits) & 7);
                    if (bits < 8 && used != 0)
                    {
                        row[^1] &= (byte)(0xFF << (8 - used));
                    }
                    else if (bits == 16)
                    {
                        Order16(row, predictor ? samples : 0);
                    }
                    else if (predictor)
                    {
                        for (int i = row.Length - 1; i >= samples; i--)
                        {
                            row[i] -= row[i - samples];
                        }
                    }
                }

                ReadOnlySpan<byte> strip = raw.AsSpan(0, rows * rowBytes);
                switch (compression)
                {
                    case TiffTags.CompressionPackBits:
                        for (int y = 0; y < rows; y++)
                        {
                            PackBits.Encode(strip.Slice(y * rowBytes, rowBytes), buffer);
                        }

                        break;
                    case TiffTags.CompressionLzw:
                        TiffLzw.Encode(strip, buffer);
                        break;
                    case TiffTags.CompressionDeflate:
                        using (var zlib = new ZLibStream(buffer, CompressionLevel.Optimal, leaveOpen: true))
                        {
                            zlib.Write(strip);
                        }

                        break;
                    default:
                        buffer.Write(strip);
                        break;
                }

                _strips.Add(buffer.ToArray());
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(raw);
        }
    }

    // Puts the 16-bit samples of a row, which an image holds little-endian, in the order of the file, after the differences when
    // the predictor has a sample offset.
    private void Order16(Span<byte> row, int offset)
    {
        for (int i = (row.Length / 2) - 1; i >= 0; i--)
        {
            ushort value = BinaryPrimitives.ReadUInt16LittleEndian(row[(i * 2)..]);
            if (offset > 0 && i >= offset)
            {
                value -= BinaryPrimitives.ReadUInt16LittleEndian(row[((i - offset) * 2)..]);
            }

            Put16(row[(i * 2)..], value);
        }
    }

    private static byte[] Software()
    {
        string? version = typeof(TiffPage).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        int build = version?.IndexOf('+', StringComparison.Ordinal) ?? -1;
        string stable = build < 0 ? version ?? string.Empty : version![..build];
        return Encoding.ASCII.GetBytes((stable.Length == 0 ? "PowerSharp" : "PowerSharp " + stable) + "\0");
    }

    // TIFF 6.0 section 5: all reds, then all greens, then all blues, each of 16 bits; entries the palette lacks are black.
    private void ColourMap(ReadOnlySpan<byte> palette, int entries)
    {
        ushort[] map = new ushort[entries * 3];
        for (int i = 0; i < Math.Min(entries, palette.Length / 4); i++)
        {
            for (int c = 0; c < 3; c++)
            {
                map[(c * entries) + i] = (ushort)(palette[(i * 4) + c] * 257);
            }
        }

        Shorts(TiffTags.ColorMap, map);
    }

    private void Add(int tag, int type, int count, byte[] value)
    {
        _entries.Add(tag, new Entry(type, count, value));
    }

    private void Shorts(int tag, params ushort[] values)
    {
        byte[] bytes = new byte[values.Length * 2];
        for (int i = 0; i < values.Length; i++)
        {
            Put16(bytes.AsSpan(i * 2), values[i]);
        }

        Add(tag, TiffTags.TypeShort, values.Length, bytes);
    }

    private void Longs(int tag, params uint[] values)
    {
        byte[] bytes = new byte[values.Length * 4];
        for (int i = 0; i < values.Length; i++)
        {
            Put32(bytes.AsSpan(i * 4), values[i]);
        }

        Add(tag, TiffTags.TypeLong, values.Length, bytes);
    }

    // Whole values as v/1, others with four decimals.
    private void Rational(int tag, double value)
    {
        double dpi = double.IsFinite(value) && value > 0 ? Math.Min(value, 100_000) : 96;
        uint denominator = dpi == Math.Floor(dpi) ? 1u : 10_000u;
        byte[] bytes = new byte[8];
        Put32(bytes, (uint)Math.Round(dpi * denominator));
        Put32(bytes.AsSpan(4), denominator);
        Add(tag, TiffTags.TypeRational, 1, bytes);
    }

    private void Put16(Span<byte> target, ushort value)
    {
        if (_bigEndian)
        {
            BinaryPrimitives.WriteUInt16BigEndian(target, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt16LittleEndian(target, value);
        }
    }

    private void Put32(Span<byte> target, uint value)
    {
        if (_bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(target, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(target, value);
        }
    }

    private readonly record struct Entry(int Type, int Count, byte[] Value);
}
