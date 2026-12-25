// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.IO.Hashing;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt.Pictures;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// Collects the pictures of a save and writes the picture store of the drawing group with the <c>Pictures</c> stream ([MS-ODRAW] 2.2.20 to 2.2.32, FR-PPT-325, FR-PPT-326).
/// </summary>
/// <remarks>
/// <para>
/// <b>Forms.</b> PNG, JPEG, TIFF, DIB, EMF, WMF and PICT stay as they are; a bitmap loses its file header and a metafile is compressed. Every other picture is converted by the services of
/// the save and reported with <c>PS2255</c>. SVG uses the raster picture that the model has beside it, when there is one. Without a service the picture is left out and reported with
/// <c>PS0102</c>.
/// </para>
/// <para>
/// <b>Identity.</b> The file names a picture by the MD4 of its bytes, of a metafile before it is compressed. PowerPoint compares names when it merges pictures; this class compares the
/// blobs of the model, which have the SHA-256 of their content as key.
/// </para>
/// </remarks>
internal sealed class BlipStoreWriter
{
    private const byte EntryVersion = 2;
    private const byte Tag = 0xFF;
    private const int UidSize = Md4.DigestSize;
    private const int PlaceableHeaderSize = 22;
    private const uint PlaceableKey = 0x9AC6CDD7;
    private const byte NoFilter = 0xFE;
    private const int MaxInstance = 0xFFF;
    private const int MaxBulletPictures = 0xFFF;

    // Where PICT data without the header has it, at offset 10.

    // A converted vector picture has 192 pixels to the inch, and at most this many on a side.
    private const int PixelsPerInch = 192;
    private const int MaxPixels = 4096;

    private readonly Presentation _presentation;
    private readonly OperationScope _scope;
    private readonly bool _compress;
    private readonly LayoutServices _services;
    private readonly PptWriteLosses _losses;
    private readonly List<Entry> _entries = [];
    private readonly Dictionary<BlobId, int> _byImage = [];
    private readonly Dictionary<PresetPattern, int> _byPattern = [];
    private readonly List<StoredBlip> _bullets = [];
    private readonly Dictionary<BlobId, int?> _byBullet = [];
    private long _position;

    /// <summary>Initializes a new instance of the <see cref="BlipStoreWriter"/> class.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options of the save.</param>
    /// <param name="scope">The operation.</param>
    /// <param name="services">Converts the pictures that the format has no form for.</param>
    /// <param name="losses">Receives what is converted and what cannot be.</param>
    internal BlipStoreWriter(Presentation presentation, PptSaveOptions options, OperationScope scope, LayoutServices services, PptWriteLosses losses)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(services);
        _presentation = presentation;
        _compress = options.CompressMetafiles;
        _scope = scope;
        _services = services;
        ArgumentNullException.ThrowIfNull(losses);
        _losses = losses;
    }

    /// <summary>Gets the number of pictures in the store.</summary>
    internal int Count => _entries.Count;

    /// <summary>Counts a use of a picture and adds it to the store at the first one.</summary>
    /// <param name="blip">The picture.</param>
    /// <returns>The index, from 1, or 0 when the store does not get it.</returns>
    internal uint Add(Blip blip)
    {
        ArgumentNullException.ThrowIfNull(blip);
        if (Find(blip) is not { } image)
        {
            return 0;
        }

        BlobId key = image.Id;
        if (!_byImage.TryGetValue(key, out int index))
        {
            index = Store(Create(image));
            _byImage.Add(key, index);
        }

        return Use(index);
    }

    /// <summary>Counts a use of a pattern and adds its bitmap to the store at the first one.</summary>
    /// <param name="pattern">The pattern.</param>
    /// <returns>The index, from 1, or 0 for a pattern that has no cells.</returns>
    internal uint Add(PresetPattern pattern)
    {
        if (!_byPattern.TryGetValue(pattern, out int index))
        {
            index = PatternMasks.Find(pattern) is { } mask ? Store(CreatePng(CreatePatternPng(mask.Foreground))) : 0;
            _byPattern.Add(pattern, index);
        }

        return Use(index);
    }

    /// <summary>Adds the picture of a bullet to the list of the document tags.</summary>
    /// <param name="picture">The picture.</param>
    /// <returns>The index, from 0, or <see langword="null"/> when the file does not get it.</returns>
    internal int? AddBullet(ImageReference picture)
    {
        if (_presentation.Images.FindForUse(picture) is not { } image)
        {
            return null;
        }

        if (!_byBullet.TryGetValue(image.Id, out int? index))
        {
            if (_bullets.Count < MaxBulletPictures && Create(image) is { } blip)
            {
                index = _bullets.Count;
                _bullets.Add(blip);
            }

            _byBullet.Add(image.Id, index);
        }

        return index;
    }

    /// <summary>Writes the <c>OfficeArtBStoreContainer</c> when there are pictures.</summary>
    /// <param name="writer">The writer, in the <c>OfficeArtDggContainer</c>.</param>
    internal void WriteStore(RecordWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (_entries.Count == 0)
        {
            return;
        }

        // The instance has twelve bits; readers count the entries.
        writer.BeginContainer((ushort)RecordType.OfficeArtBStoreContainer, (ushort)Math.Min(_entries.Count, MaxInstance));
        foreach (Entry entry in _entries)
        {
            writer.BeginAtom((ushort)RecordType.OfficeArtFBSE, EntryVersion, entry.Blip.WindowsType);
            writer.WriteByte(entry.Blip.WindowsType);
            writer.WriteByte(entry.Blip.MacintoshType);
            writer.Write(entry.Blip.Uid);
            writer.WriteUInt16(Tag);
            writer.WriteUInt32((uint)entry.Blip.Length);
            writer.WriteUInt32(entry.Uses);
            writer.WriteUInt32(entry.Offset);
            writer.WriteUInt32(0);
            writer.EndAtom();
        }

        writer.EndContainer();
    }

    /// <summary>Writes the <c>BlipCollection9Container</c> when bullets have pictures.</summary>
    /// <param name="writer">The writer, in the data of the <c>___PPT9</c> tag of the document.</param>
    internal void WriteBullets(RecordWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (_bullets.Count == 0)
        {
            return;
        }

        writer.BeginContainer((ushort)RecordType.BlipCollection9);
        byte[] buffer = new byte[64 * 1024];
        for (int i = 0; i < _bullets.Count; i++)
        {
            StoredBlip blip = _bullets[i];
            writer.BeginAtom((ushort)RecordType.BlipEntity9Atom, instance: (ushort)i);
            writer.WriteByte(blip.WindowsType);
            writer.WriteByte(0);
            using (Stream content = blip.OpenRead())
            {
                for (int read = content.Read(buffer); read > 0; read = content.Read(buffer))
                {
                    writer.Write(buffer.AsSpan(0, read));
                }
            }

            writer.EndAtom();
        }

        writer.EndContainer();
    }

    /// <summary>Gives the <c>Pictures</c> stream.</summary>
    /// <returns>The stream, or <see langword="null"/> when there are no pictures.</returns>
    internal IBlobSource? GetPictureStream()
    {
        return _entries.Count == 0 ? null : new PictureStream([.. _entries], _position);
    }

    /// <summary>Creates the picture of a pattern as PowerPoint does: 8 × 8 pixels, white where the foreground color shows and black elsewhere.</summary>
    /// <param name="mask">The cells, the first row in the highest byte and the first cell in its highest bit.</param>
    /// <returns>A PNG file.</returns>
    internal static byte[] CreatePatternPng(ulong mask)
    {
        const int Size = 8;

        // One bit for a pixel, in gray, so that a set bit is white. Each row has a filter byte, and one stored block needs no compressor.
        Span<byte> rows = stackalloc byte[Size * 2];
        rows.Clear();
        BinaryPrimitives.WriteUInt64BigEndian(rows, mask);
        for (int i = Size - 1; i >= 0; i--)
        {
            rows[(2 * i) + 1] = rows[i];
            rows[2 * i] = 0;
        }

        return CreatePng([0, 0, 0, Size, 0, 0, 0, Size, 1, 0, 0, 0, 0], rows);
    }

    /// <summary>Creates a small picture of 8 bits for each of red, green and blue.</summary>
    /// <param name="size">The number of columns and of rows, up to 128.</param>
    /// <param name="pixels">The colors of the pixels, row by row.</param>
    /// <returns>A PNG file.</returns>
    /// <exception cref="ArgumentException"><paramref name="pixels"/> does not have three bytes for each pixel.</exception>
    internal static byte[] CreateColorPng(int size, ReadOnlySpan<byte> pixels)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size, 128);
        int stride = size * 3;
        if (pixels.Length != stride * size)
        {
            throw new ArgumentException("A pixel has three bytes.", nameof(pixels));
        }

        byte[] rows = new byte[(stride + 1) * size];
        for (int i = 0; i < size; i++)
        {
            pixels.Slice(i * stride, stride).CopyTo(rows.AsSpan((i * (stride + 1)) + 1));
        }

        return CreatePng([0, 0, 0, (byte)size, 0, 0, 0, (byte)size, 8, 2, 0, 0, 0], rows);
    }

    // The rows are one stored block, so they are at most 65,535 bytes.
    private static byte[] CreatePng(ReadOnlySpan<byte> header, ReadOnlySpan<byte> rows)
    {
        byte[] data = new byte[2 + 5 + rows.Length + sizeof(uint)];
        data[0] = 0x78;
        data[1] = 0x01;
        data[2] = 1;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(3), (ushort)rows.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(5), (ushort)~rows.Length);
        rows.CopyTo(data.AsSpan(7));
        uint a = 1;
        uint b = 0;
        foreach (byte value in rows)
        {
            a = (a + value) % 65521;
            b = (b + a) % 65521;
        }

        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(data.Length - sizeof(uint)), (b << 16) | a);
        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        WriteChunk(png, "IHDR"u8, header);
        WriteChunk(png, "IDAT"u8, data);
        WriteChunk(png, "IEND"u8, []);
        return png.ToArray();
    }

    private static void WriteChunk(Stream target, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(number, (uint)data.Length);
        target.Write(number);
        target.Write(type);
        target.Write(data);
        var checksum = new Crc32();
        checksum.Append(type);
        checksum.Append(data);
        BinaryPrimitives.WriteUInt32BigEndian(number, checksum.GetCurrentHashAsUInt32());
        target.Write(number);
    }

    private static bool HasForm(PresentationImage image)
    {
        return image.Format is ImageFormat.Png or ImageFormat.Jpeg or ImageFormat.Tiff or ImageFormat.Emf or ImageFormat.Wmf or ImageFormat.Bmp or ImageFormat.Dib or ImageFormat.Pict
            || image.ContentType == KeptPict.ContentType;
    }

    // The picture that needs no conversion, when the model has more than one.
    private PresentationImage? Find(Blip blip)
    {
        PresentationImage? image = blip.Image is { } main ? _presentation.Images.FindForUse(main) : null;
        if (image is not null && HasForm(image))
        {
            return image;
        }

        return image ?? (blip.SvgImage is { } vector ? _presentation.Images.FindForUse(vector) : null);
    }

    private uint Use(int index)
    {
        if (index > 0)
        {
            Entry entry = _entries[index - 1];
            _entries[index - 1] = entry with { Uses = entry.Uses + 1 };
        }

        return (uint)index;
    }

    /// <summary>Adds a picture that no image of the presentation has, such as one that a service drew.</summary>
    /// <param name="picture">The bytes; PNG, JPEG, TIFF, EMF and WMF are stored as they are, and others as a bitmap when a service can convert them.</param>
    /// <returns>The index of the picture, from 1; 0 when it cannot be written.</returns>
    internal uint Add(ReadOnlyMemory<byte> picture)
    {
        var key = BlobId.Compute(picture.Span);
        if (!_byImage.TryGetValue(key, out int index))
        {
            index = Store(Create(picture));
            _byImage.Add(key, index);
        }

        return Use(index);
    }

    private StoredBlip? Create(ReadOnlyMemory<byte> picture)
    {
        ReadOnlyMemory<byte> data = picture;
        ImageFormat format = ImageSniffer.DetectFormat(data.Span);
        if (format is not (ImageFormat.Png or ImageFormat.Jpeg or ImageFormat.Tiff or ImageFormat.Emf or ImageFormat.Wmf))
        {
            try
            {
                data = _services.ImageTranscoder?.Transcode(data, _scope.Cancellation) ?? default;
            }
            catch (PowerSharpException exception) when (exception is not ResourceLimitExceededException)
            {
                data = default;
            }

            format = ImageSniffer.DetectFormat(data.Span);
        }

        byte[] content = data.ToArray();
        Func<Stream> open = () => new MemoryStream(content, writable: false);
        switch (format)
        {
            case ImageFormat.Png:
                return CreatePng(content);
            case ImageFormat.Jpeg:
                return CreateBitmap(5, RecordType.OfficeArtBlipJPEG, 0x46A, content.Length, open);
            case ImageFormat.Tiff:
                return CreateBitmap(0x11, RecordType.OfficeArtBlipTIFF, 0x6E4, content.Length, open);
            case ImageFormat.Emf or ImageFormat.Wmf when ImageSniffer.TryIdentify(new MemoryStream(content, writable: false), out ImageInfo? info):
                return CreateMetafile(content, info!, ImageNaturalSize.FromInfo(info!) ?? default, format == ImageFormat.Wmf);
            default:
                _ = _losses.Report(
                    DiagnosticDescriptors.ContentNotConvertible,
                    ConversionLossKind.Dropped,
                    LossSeverity.DataLoss,
                    "image.fallback",
                    "omitted: nothing can convert the image",
                    stream: BlipStoreReader.PicturesName,
                    arguments: [new KeyValuePair<string, string>("kind", "image"), new KeyValuePair<string, string>("name", "fallback")]);
                return null;
        }
    }

    private int Store(StoredBlip? blip)
    {
        if (blip is null)
        {
            return 0;
        }

        PptLimits limits = PptLimits.Default;
        PptLimits.Require(_scope.Diagnostics, PptLimits.BlipEntriesId, limits.MaxBlipEntries, _entries.Count + 1L);
        PptLimits.Require(_scope.Diagnostics, RecordWriter.PersistObjectBytesId, uint.MaxValue, _position + blip.Length);
        _entries.Add(new Entry(blip, (uint)_position, 0));
        _position += blip.Length;
        return _entries.Count;
    }

    private StoredBlip? Create(PresentationImage image)
    {
        _scope.Cancellation.ThrowIfCancellationRequested();
        if (KeptPict.IsKept(image) || (image.ContentType == KeptPict.ContentType && image.Format != ImageFormat.Pict))
        {
            // The load kept the header of the metafile in front of the picture.
            byte[] id = ComputeUid(image.OpenRead);
            return new StoredBlip(4, 4, RecordType.OfficeArtBlipPICT, 0x542, id, id, image.ByteLength, image.OpenRead);
        }

        switch (image.Format)
        {
            case ImageFormat.Png:
                return CreateBitmap(6, RecordType.OfficeArtBlipPNG, 0x6E0, image.ByteLength, image.OpenRead);
            case ImageFormat.Jpeg:
                bool isInk = image.Info.ColorType == ImageColorType.Cmyk;
                return CreateBitmap(5, RecordType.OfficeArtBlipJPEG, (ushort)(isInk ? 0x6E2 : 0x46A), image.ByteLength, image.OpenRead);
            case ImageFormat.Tiff:
                return CreateBitmap(0x11, RecordType.OfficeArtBlipTIFF, 0x6E4, image.ByteLength, image.OpenRead);
            case ImageFormat.Dib:
                return CreateBitmap(7, RecordType.OfficeArtBlipDIB, 0x7A8, image.ByteLength, image.OpenRead);
            case ImageFormat.Bmp when image.ByteLength > BitmapBlip.FileHeaderSize:
                return CreateBitmap(7, RecordType.OfficeArtBlipDIB, 0x7A8, image.ByteLength - BitmapBlip.FileHeaderSize, () => Skip(image.OpenRead(), BitmapBlip.FileHeaderSize));
            case ImageFormat.Emf:
                return CreateMetafile(image.ReadAllBytes(), image.Info, image.NaturalSize ?? default, isWindows: false);
            case ImageFormat.Wmf:
                return CreateMetafile(image.ReadAllBytes(), image.Info, image.NaturalSize ?? default, isWindows: true);
            case ImageFormat.Pict:
                return CreatePict(KeptPict.TrimFile(image.ReadAllBytes()), image.NaturalSize ?? default);
            default:
                return Convert(image);
        }
    }

    private StoredBlip? Convert(PresentationImage image)
    {
        ReadOnlyMemory<byte>? converted;
        try
        {
            if (image.Format == ImageFormat.Svg)
            {
                (int width, int height) = GetPixels(image);
                converted = _services.Images?.RenderSvgFallback(image, width, height, _scope.Cancellation);
            }
            else
            {
                converted = _services.ImageTranscoder?.Transcode(image.ReadAllBytes(), _scope.Cancellation);
            }
        }
        catch (PowerSharpException exception) when (exception is not ResourceLimitExceededException)
        {
            // A picture that the service cannot read is one without a conversion.
            converted = null;
        }

        if (converted is { Length: > 0 } bytes && ImageSniffer.DetectFormat(bytes.Span) is var format and (ImageFormat.Png or ImageFormat.Jpeg))
        {
            if (!_losses.Report(
                DiagnosticDescriptors.ImageConvertedToPNG,
                ConversionLossKind.Rasterized,
                LossSeverity.Minor,
                "image",
                "written as a bitmap",
                image,
                BlipStoreReader.PicturesName,
                key: image.Ref))
            {
                return null;
            }

            byte[] content = bytes.ToArray();
            return format == ImageFormat.Png ? CreatePng(content) : CreateBitmap(5, RecordType.OfficeArtBlipJPEG, 0x46A, content.Length, () => new MemoryStream(content, writable: false));
        }

        _ = _losses.Report(
            DiagnosticDescriptors.ContentNotConvertible,
            ConversionLossKind.Dropped,
            LossSeverity.DataLoss,
            "image." + image.Format.ToString(),
            "omitted: nothing can convert the image",
            image,
            BlipStoreReader.PicturesName,
            [new KeyValuePair<string, string>("kind", "image"), new KeyValuePair<string, string>("name", MessageText.Sanitize(image.ContentType))],
            image.ContentType);
        return null;
    }

    private static (int Width, int Height) GetPixels(PresentationImage image)
    {
        double width = (image.NaturalSize?.Width.Emu ?? 0) / (double)Length.EmuPerInch;
        double height = (image.NaturalSize?.Height.Emu ?? 0) / (double)Length.EmuPerInch;
        if (!(width > 0) || !(height > 0))
        {
            return (PixelsPerInch, PixelsPerInch);
        }

        double scale = Math.Min(PixelsPerInch, MaxPixels / Math.Max(width, height));
        return (Math.Max((int)Math.Round(width * scale), 1), Math.Max((int)Math.Round(height * scale), 1));
    }

    private static StoredBlip CreatePng(byte[] content)
    {
        return CreateBitmap(6, RecordType.OfficeArtBlipPNG, 0x6E0, content.Length, () => new MemoryStream(content, writable: false));
    }

    // A bitmap has its name and a tag in front of it.
    private static StoredBlip CreateBitmap(byte type, RecordType record, ushort instance, long length, Func<Stream> open)
    {
        byte[] uid = ComputeUid(open);
        return new StoredBlip(type, type, record, instance, uid, [.. uid, Tag], length, open);
    }

    private static byte[] ComputeUid(Func<Stream> open)
    {
        using Stream content = open();
        return Md4.ComputeContentId(content);
    }

    private static Stream Skip(Stream content, int count)
    {
        Span<byte> skipped = stackalloc byte[count];
        content.ReadExactly(skipped);
        return content;
    }

    // OfficeArtMetafileHeader ([MS-ODRAW] 2.2.31): the size, the bounds in units of the metafile, the size in EMU, and how the bytes are stored.
    private StoredBlip? CreateMetafile(ReadOnlyMemory<byte> file, ImageInfo info, Size2D size, bool isWindows)
    {
        var bounds = new MetafileHeader(0, 0, 0, info.PixelWidth, info.PixelHeight, ToInt32(size.Width), ToInt32(size.Height), 0, MetafileCompression.None);
        if (isWindows && file.Length > PlaceableHeaderSize && BinaryPrimitives.ReadUInt32LittleEndian(file.Span) == PlaceableKey)
        {
            // The store has the bounds of the file header instead of the header.
            ReadOnlySpan<byte> placeable = file.Span;
            bounds = bounds with
            {
                Left = BinaryPrimitives.ReadInt16LittleEndian(placeable[6..]),
                Top = BinaryPrimitives.ReadInt16LittleEndian(placeable[8..]),
                Right = BinaryPrimitives.ReadInt16LittleEndian(placeable[10..]),
                Bottom = BinaryPrimitives.ReadInt16LittleEndian(placeable[12..]),
            };
            file = file[PlaceableHeaderSize..];
        }

        return isWindows
            ? CreateMetafile(file, bounds, 3, 4, RecordType.OfficeArtBlipWMF, 0x216)
            : CreateMetafile(file, bounds, 2, 4, RecordType.OfficeArtBlipEMF, 0x3D4);
    }

    // The bounds of a PICT are in points, of which QuickDraw has 72 in an inch.
    private StoredBlip? CreatePict(ReadOnlyMemory<byte> picture, Size2D size)
    {
        var bounds = new MetafileHeader(
            0,
            0,
            0,
            (int)Math.Clamp(Math.Ceiling(size.Width.ToPoints()), 1, short.MaxValue),
            (int)Math.Clamp(Math.Ceiling(size.Height.ToPoints()), 1, short.MaxValue),
            Math.Max(ToInt32(size.Width), 1),
            Math.Max(ToInt32(size.Height), 1),
            0,
            MetafileCompression.None);
        return CreateMetafile(picture, bounds, 4, 4, RecordType.OfficeArtBlipPICT, 0x542);
    }

    private StoredBlip? CreateMetafile(ReadOnlyMemory<byte> file, MetafileHeader bounds, byte windowsType, byte macintoshType, RecordType type, ushort instance)
    {
        if (file.IsEmpty)
        {
            return null;
        }

        byte[] uid = Md4.ComputeContentId(file.Span);
        byte[] stored = _compress ? Compress(file.Span) : file.ToArray();
        byte[] prefix = new byte[UidSize + MetafileHeader.Size];
        uid.CopyTo(prefix, 0);
        Span<byte> header = prefix.AsSpan(UidSize);
        BinaryPrimitives.WriteUInt32LittleEndian(header, (uint)file.Length);
        BinaryPrimitives.WriteInt32LittleEndian(header[4..], bounds.Left);
        BinaryPrimitives.WriteInt32LittleEndian(header[8..], bounds.Top);
        BinaryPrimitives.WriteInt32LittleEndian(header[12..], bounds.Right);
        BinaryPrimitives.WriteInt32LittleEndian(header[16..], bounds.Bottom);
        BinaryPrimitives.WriteInt32LittleEndian(header[20..], bounds.Width);
        BinaryPrimitives.WriteInt32LittleEndian(header[24..], bounds.Height);
        BinaryPrimitives.WriteUInt32LittleEndian(header[28..], (uint)stored.Length);
        header[32] = (byte)(_compress ? MetafileCompression.Deflate : MetafileCompression.None);
        header[33] = NoFilter;
        Func<Stream> open = () => new MemoryStream(stored, writable: false);
        return new StoredBlip(windowsType, macintoshType, type, instance, uid, prefix, stored.Length, open);
    }

    private static int ToInt32(Length value)
    {
        return (int)Math.Clamp(value.Emu, 0, int.MaxValue);
    }

    private static byte[] Compress(ReadOnlySpan<byte> content)
    {
        using var target = new MemoryStream();
        using (var zlib = new ZLibStream(target, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(content);
        }

        return target.ToArray();
    }

    private readonly record struct Entry(StoredBlip Blip, uint Offset, uint Uses);

    // A blip record: its header, what stands in front of the picture, and the picture, which is read again when it is written.
    private sealed record StoredBlip(byte WindowsType, byte MacintoshType, RecordType Type, ushort Instance, byte[] Uid, byte[] Prefix, long ContentLength, Func<Stream> OpenContent)
    {
        internal long Length => RecordHeader.Size + Prefix.Length + ContentLength;

        internal JoinedStream OpenRead()
        {
            byte[] head = new byte[RecordHeader.Size + Prefix.Length];
            BinaryPrimitives.WriteUInt16LittleEndian(head, (ushort)(Instance << 4));
            BinaryPrimitives.WriteUInt16LittleEndian(head.AsSpan(2), (ushort)Type);
            BinaryPrimitives.WriteUInt32LittleEndian(head.AsSpan(4), checked((uint)(Prefix.Length + ContentLength)));
            Prefix.CopyTo(head, RecordHeader.Size);
            return new JoinedStream([() => new MemoryStream(head, writable: false), OpenContent], Length);
        }
    }

    private sealed class PictureStream(Entry[] entries, long length) : IBlobSource
    {
        public long Length => length;

        public Stream OpenRead()
        {
            return new JoinedStream(Array.ConvertAll<Entry, Func<Stream>>(entries, static entry => entry.Blip.OpenRead), length);
        }
    }

    // Streams one behind the other; each is opened when it is reached.
    private sealed class JoinedStream(Func<Stream>[] parts, long length) : Stream
    {
        private Stream? _current;
        private int _next;
        private long _position;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => length;

        public override long Position
        {
            get => _position;
            set => throw new NotSupportedException();
        }

        public override int Read(Span<byte> buffer)
        {
            if (buffer.IsEmpty)
            {
                return 0;
            }

            while (true)
            {
                if (_current is not null)
                {
                    int read = _current.Read(buffer);
                    if (read > 0)
                    {
                        _position += read;
                        return read;
                    }

                    _current.Dispose();
                    _current = null;
                }

                if (_next == parts.Length)
                {
                    return 0;
                }

                _current = parts[_next++]();
            }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return Read(buffer.AsSpan(offset, count));
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _current?.Dispose();
                _current = null;
                _next = parts.Length;
            }

            base.Dispose(disposing);
        }
    }
}
