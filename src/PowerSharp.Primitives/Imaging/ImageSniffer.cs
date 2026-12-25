// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using PowerSharp.Primitives.Imaging.Sniffers;

namespace PowerSharp.Primitives.Imaging;

/// <summary>
/// Identifies encoded images from their leading bytes and reads their size, resolution and other header facts, without
/// decoding (spec 14 section 6.6, FR-IMG-170 to FR-IMG-176).
/// </summary>
/// <remarks>
/// The methods never throw for malformed, truncated or hostile input (they return <see langword="false"/> or
/// <see cref="ImageFormat.Unknown"/>) and, for span input, allocate only the returned <see cref="ImageInfo"/>.
/// </remarks>
public static class ImageSniffer
{
    // The most bytes the signatures of the binary formats need (FR-IMG-170); SVG and SVGZ read up to 64 KiB.
    private const int SignatureBytes = 64;

    // PICT puts a 4-byte version opcode (00 11 02 FF) after the 10-byte size and frame header, and files add a
    // 512-byte application header in front. The chapter names offset 512; Apple's layout puts the opcode at 522.
    private const int PictHeaderlessOffset = 10;
    private const int PictSpecOffset = 512;
    private const int PictFileOffset = 522;

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static ReadOnlySpan<byte> JxlContainerSignature => [0x00, 0x00, 0x00, 0x0C, 0x4A, 0x58, 0x4C, 0x20, 0x0D, 0x0A, 0x87, 0x0A];

    private static ReadOnlySpan<byte> PictVersion2 => [0x00, 0x11, 0x02, 0xFF];

    private static ReadOnlySpan<byte> EmfSignature => " EMF"u8;

    /// <summary>
    /// Identifies the format of an image from its first bytes. Binary formats are decided by at most the first 64
    /// bytes; SVG and SVGZ by the first 64 KiB.
    /// </summary>
    /// <param name="head">The first bytes of the image; more than needed are ignored.</param>
    /// <returns>
    /// The format, or <see cref="ImageFormat.Unknown"/> when no signature matches. <see cref="ImageFormat.Dib"/> is
    /// never returned because a headerless bitmap has no signature. SVGZ is reported as <see cref="ImageFormat.Svg"/>.
    /// A PICT of a binary Office file is recognized with its <c>OfficeArtMetafileHeader</c> in front, compressed or not.
    /// </returns>
    public static ImageFormat DetectFormat(ReadOnlySpan<byte> head)
    {
        if (head.Length < 2)
        {
            return ImageFormat.Unknown;
        }

        if (PictBlipHeader.TryRead(head, out _))
        {
            return ImageFormat.Pict;
        }

        ReadOnlySpan<byte> signature = head.Length > SignatureBytes ? head.Slice(0, SignatureBytes) : head;
        ImageFormat format = DetectBinary(signature);
        if (format != ImageFormat.Unknown)
        {
            return format;
        }

        if (head.Length > PictFileOffset && IsPictAt(head, PictFileOffset))
        {
            return ImageFormat.Pict;
        }

        if (head.Length > PictSpecOffset && IsPictAt(head, PictSpecOffset))
        {
            return ImageFormat.Pict;
        }

        if (signature[0] == 0x1F && signature[1] == 0x8B)
        {
            return IsSvgz(head) ? ImageFormat.Svg : ImageFormat.Unknown;
        }

        return SvgRootScanner.TryFindRoot(head, out _, out _) ? ImageFormat.Svg : ImageFormat.Unknown;
    }

    /// <summary>
    /// Identifies an image held in memory and reads what its header states: pixel size, resolution, bit depth, colour
    /// type, alpha, frames, interlacing, orientation, ICC profile, HDR and vector size (FR-IMG-171).
    /// </summary>
    /// <param name="data">The encoded image, or its first bytes; only the leading bytes that the format needs are read.</param>
    /// <param name="info">The header facts when the call returns <see langword="true"/>.</param>
    /// <returns>
    /// <see langword="true"/> when the format is recognized and its header is readable enough to name a size (a standard
    /// WMF without a window extent and a JPEG XR without a size tag excepted: see <see cref="ImageInfo"/>);
    /// <see langword="false"/> for unknown formats and for truncated or malformed headers.
    /// </returns>
    public static bool TryIdentify(ReadOnlySpan<byte> data, [NotNullWhen(true)] out ImageInfo? info)
    {
        return TryIdentifyWithOptions(data, out info, null);
    }

    // The span path with explicit limits; public callers pass limits through the stream overload.
    internal static bool TryIdentifyWithOptions(ReadOnlySpan<byte> data, [NotNullWhen(true)] out ImageInfo? info, SniffOptions? options)
    {
        SniffOptions limits = options ?? SniffOptions.Default;
        SniffReader reader = new(data, limits.MaxScanBytes);
        return Identify(ref reader, DetectFormat(data), limits, out info);
    }

    /// <summary>
    /// Identifies an image in a stream with bounded reads (FR-IMG-172): the first 64 bytes (64 KiB for SVG and unknown
    /// leads), then only the bytes the format's header needs, at most 64 KiB in total. JPEG segment bodies are skipped by
    /// seeking when the stream can seek, else read and dropped, up to <see cref="SniffOptions.MaxScanBytes"/>.
    /// </summary>
    /// <param name="data">The stream, positioned at the first byte of the image.</param>
    /// <param name="info">The header facts when the call returns <see langword="true"/>.</param>
    /// <param name="options">The limits; <see langword="null"/> for <see cref="SniffOptions.Default"/>.</param>
    /// <returns><see langword="true"/> when the format is recognized and its header is readable.</returns>
    /// <remarks>
    /// A stream that can seek is left at the position it had on entry. A stream that cannot seek has consumed the bytes
    /// that were read; it also cannot reach header fields behind more than 64 KiB of skipped data (a TIFF directory at the
    /// end of the file), for which the call returns <see langword="false"/> or a partial result.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="data"/> cannot be read.</exception>
    public static bool TryIdentify(Stream data, [NotNullWhen(true)] out ImageInfo? info, SniffOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (!data.CanRead)
        {
            throw new ArgumentException("The stream cannot be read.", nameof(data));
        }

        SniffOptions limits = options ?? SniffOptions.Default;
        bool seekable = data.CanSeek;
        long origin = seekable ? data.Position : 0;
        byte[] buffer = ArrayPool<byte>.Shared.Rent(SniffReader.WindowCapacity);
        try
        {
            SniffReader reader = new(data, buffer, origin, seekable, limits.MaxScanBytes, SniffReader.DefaultBudget);
            ImageFormat format = DetectFormat(reader.ReadAvailable(0, SignatureBytes));
            if (format == ImageFormat.Unknown)
            {
                // SVG, SVGZ and the PICT variants need more than the first 64 bytes.
                format = DetectFormat(reader.ReadAvailable(0, SvgRootScanner.MaxBytes));
            }

            if (format == ImageFormat.Jpeg)
            {
                reader.SetBudget(limits.MaxScanBytes);
            }

            return Identify(ref reader, format, limits, out info);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
            if (seekable && data.CanSeek)
            {
                data.Position = origin;
            }
        }
    }

    /// <summary>Gets the media type of an image format (FR-IMG-175).</summary>
    /// <param name="format">The format.</param>
    /// <returns>For example <c>image/png</c>; <c>application/octet-stream</c> for <see cref="ImageFormat.Unknown"/> and values outside the enum.</returns>
    public static string GetContentType(ImageFormat format)
    {
        return ImageContentTypes.GetContentType(format);
    }

    /// <summary>Gets the file-name extension of an image format (FR-IMG-175).</summary>
    /// <param name="format">The format.</param>
    /// <returns>The lower-case extension without a dot, for example <c>png</c>; <c>bin</c> for <see cref="ImageFormat.Unknown"/> and values outside the enum.</returns>
    public static string GetFileExtension(ImageFormat format)
    {
        return ImageContentTypes.GetFileExtension(format);
    }

    // Hands the reader to the header reader of the format. Each reader returns false for a malformed header and never throws.
    private static bool Identify(ref SniffReader reader, ImageFormat format, SniffOptions options, [NotNullWhen(true)] out ImageInfo? info)
    {
        info = null;
        SniffedImage image = new(format);
        bool read;
        switch (format)
        {
            case ImageFormat.Png:
                read = PngSniffer.TryRead(ref reader, options, ref image);
                break;
            case ImageFormat.Jpeg:
                read = JpegSniffer.TryRead(ref reader, options, ref image);
                break;
            case ImageFormat.Gif:
                read = GifSniffer.TryRead(ref reader, options, ref image);
                break;
            case ImageFormat.Bmp:
                read = BmpSniffer.TryRead(ref reader, ref image);
                break;
            case ImageFormat.Tiff:
                // The first directory of a TIFF often follows the image data, so offsets are not bounded.
                reader.PositionLimit = long.MaxValue;
                read = TiffSniffer.TryRead(ref reader, options, ref image);
                break;
            case ImageFormat.Icon:
            case ImageFormat.Cursor:
                read = IconSniffer.TryRead(ref reader, options, format == ImageFormat.Cursor, ref image);
                break;
            case ImageFormat.Emf:
                read = EmfSniffer.TryRead(ref reader, ref image);
                break;
            case ImageFormat.Wmf:
                read = WmfSniffer.TryRead(ref reader, ref image);
                break;
            case ImageFormat.Svg:
                read = SvgSniffer.TryRead(ref reader, ref image);
                break;
            case ImageFormat.WebP:
                read = WebPSniffer.TryRead(ref reader, options, ref image);
                break;
            case ImageFormat.Avif:
            case ImageFormat.Heic:
                read = IsoBmffSniffer.TryRead(ref reader, ref image);
                break;
            case ImageFormat.JpegXl:
                read = JpegXlSniffer.TryRead(ref reader, ref image);
                break;
            case ImageFormat.JpegXr:
                read = JpegXrSniffer.TryRead(ref reader, options, ref image);
                break;
            case ImageFormat.Pict:
                read = PictSniffer.TryRead(ref reader, ref image);
                break;
            default:
                read = false;
                break;
        }

        if (!read)
        {
            return false;
        }

        info = image.ToImageInfo(options);
        return true;
    }

    private static ImageFormat DetectBinary(ReadOnlySpan<byte> head)
    {
        if (head.StartsWith(PngSignature))
        {
            return ImageFormat.Png;
        }

        if (head.Length >= 3 && head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF)
        {
            return ImageFormat.Jpeg;
        }

        if (head.Length >= 6 && head[0] == (byte)'G' && head[1] == (byte)'I' && head[2] == (byte)'F' && head[3] == (byte)'8'
            && (head[4] == (byte)'7' || head[4] == (byte)'9') && head[5] == (byte)'a')
        {
            return ImageFormat.Gif;
        }

        if (head[0] == (byte)'B' && head[1] == (byte)'M')
        {
            return IsBmp(head) ? ImageFormat.Bmp : ImageFormat.Unknown;
        }

        if (IsTiff(head))
        {
            return ImageFormat.Tiff;
        }

        if (head[0] == 0 && head[1] == 0)
        {
            // An icon directory, the JPEG XL container or an ISO BMFF box (whose size starts with two zero bytes).
            ImageFormat format = DetectIconOrContainer(head);
            if (format != ImageFormat.Unknown)
            {
                return format;
            }
        }

        if (head[0] == 0xFF && head[1] == 0x0A)
        {
            return ImageFormat.JpegXl;
        }

        if (head.Length >= 3 && head[0] == 0x49 && head[1] == 0x49 && head[2] == 0xBC)
        {
            return ImageFormat.JpegXr;
        }

        if (IsEmf(head))
        {
            return ImageFormat.Emf;
        }

        if (IsWmf(head))
        {
            return ImageFormat.Wmf;
        }

        if (IsWebP(head))
        {
            return ImageFormat.WebP;
        }

        if (head.Length >= 12 && head[4] == (byte)'f' && head[5] == (byte)'t' && head[6] == (byte)'y' && head[7] == (byte)'p')
        {
            return DetectIsoBmff(head);
        }

        if (IsPictAt(head, PictHeaderlessOffset))
        {
            return ImageFormat.Pict;
        }

        return ImageFormat.Unknown;
    }

    // 'BM' followed by a file header of 14 bytes and a DIB header whose size names a known variant.
    private static bool IsBmp(ReadOnlySpan<byte> head)
    {
        if (head.Length < 18)
        {
            return false;
        }

        uint headerSize = BinaryPrimitives.ReadUInt32LittleEndian(head.Slice(14));
        return headerSize is 12 or 16 or 40 or 52 or 56 or 64 or 108 or 124;
    }

    // Classic (42) and BigTIFF (43) in both byte orders.
    private static bool IsTiff(ReadOnlySpan<byte> head)
    {
        if (head.Length < 4)
        {
            return false;
        }

        if (head[0] == 0x49 && head[1] == 0x49)
        {
            return (head[2] == 0x2A || head[2] == 0x2B) && head[3] == 0x00;
        }

        if (head[0] == 0x4D && head[1] == 0x4D)
        {
            return head[2] == 0x00 && (head[3] == 0x2A || head[3] == 0x2B);
        }

        return false;
    }

    // Starts with two zero bytes: an icon or cursor directory, or the JPEG XL container.
    private static ImageFormat DetectIconOrContainer(ReadOnlySpan<byte> head)
    {
        if (head.StartsWith(JxlContainerSignature))
        {
            return ImageFormat.JpegXl;
        }

        if (head.Length < 22 || head[3] != 0 || (head[2] != 1 && head[2] != 2))
        {
            return ImageFormat.Unknown;
        }

        bool isCursor = head[2] == 2;
        int count = BinaryPrimitives.ReadUInt16LittleEndian(head.Slice(4));
        if (count == 0)
        {
            return ImageFormat.Unknown;
        }

        // Entries are 16 bytes each after the 6-byte directory header; check the ones inside the window.
        long directoryEnd = 6 + (16L * count);
        int entries = Math.Min(count, (head.Length - 6) / 16);
        for (int i = 0; i < entries; i++)
        {
            ReadOnlySpan<byte> entry = head.Slice(6 + (16 * i), 16);
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(entry.Slice(8));
            uint offset = BinaryPrimitives.ReadUInt32LittleEndian(entry.Slice(12));
            if (size == 0 || offset < directoryEnd)
            {
                return ImageFormat.Unknown;
            }

            if (!isCursor
                && (BinaryPrimitives.ReadUInt16LittleEndian(entry.Slice(4)) > 1 || BinaryPrimitives.ReadUInt16LittleEndian(entry.Slice(6)) > 32))
            {
                return ImageFormat.Unknown;
            }
        }

        return isCursor ? ImageFormat.Cursor : ImageFormat.Icon;
    }

    // EMR_HEADER (record type 1) with the " EMF" signature at offset 40.
    private static bool IsEmf(ReadOnlySpan<byte> head)
    {
        return head.Length >= 44
            && BinaryPrimitives.ReadUInt32LittleEndian(head) == 1
            && head.Slice(40, 4).SequenceEqual(EmfSignature);
    }

    // Placeable key, or a standard header: type 1 or 2, header size 9 words, version 0x0100 or 0x0300.
    private static bool IsWmf(ReadOnlySpan<byte> head)
    {
        if (head.Length >= 4 && head[0] == 0xD7 && head[1] == 0xCD && head[2] == 0xC6 && head[3] == 0x9A)
        {
            return true;
        }

        if (head.Length < 6)
        {
            return false;
        }

        ushort type = BinaryPrimitives.ReadUInt16LittleEndian(head);
        ushort headerSize = BinaryPrimitives.ReadUInt16LittleEndian(head.Slice(2));
        ushort version = BinaryPrimitives.ReadUInt16LittleEndian(head.Slice(4));
        return type is 1 or 2 && headerSize == 9 && version is 0x0100 or 0x0300;
    }

    private static bool IsWebP(ReadOnlySpan<byte> head)
    {
        return head.Length >= 12
            && head[0] == (byte)'R' && head[1] == (byte)'I' && head[2] == (byte)'F' && head[3] == (byte)'F'
            && head[8] == (byte)'W' && head[9] == (byte)'E' && head[10] == (byte)'B' && head[11] == (byte)'P';
    }

    // An ISO BMFF file type box: size, 'ftyp', major brand, minor version, then compatible brands. AVIF wins over
    // HEIC when the major brand names it or, failing a decisive major brand, when a compatible brand does.
    private static ImageFormat DetectIsoBmff(ReadOnlySpan<byte> head)
    {
        uint size = BinaryPrimitives.ReadUInt32BigEndian(head);
        if (size != 0 && size < 16)
        {
            return ImageFormat.Unknown;
        }

        int end = size == 0 || size > head.Length ? head.Length : (int)size;
        uint major = BinaryPrimitives.ReadUInt32BigEndian(head.Slice(8));
        if (major is Brand.Avif or Brand.Avis)
        {
            return ImageFormat.Avif;
        }

        if (major is Brand.Heic or Brand.Heix)
        {
            return ImageFormat.Heic;
        }

        bool heic = major == Brand.Mif1;
        for (int offset = 16; offset + 4 <= end; offset += 4)
        {
            uint brand = BinaryPrimitives.ReadUInt32BigEndian(head.Slice(offset));
            if (brand is Brand.Avif or Brand.Avis)
            {
                return ImageFormat.Avif;
            }

            heic |= brand is Brand.Heic or Brand.Heix or Brand.Mif1;
        }

        return heic ? ImageFormat.Heic : ImageFormat.Unknown;
    }

    private static bool IsPictAt(ReadOnlySpan<byte> head, int offset)
    {
        return head.Length >= offset + 4 && head.Slice(offset, 4).SequenceEqual(PictVersion2);
    }

    // gzip data whose first 64 KiB, inflated, hold an svg root element (FR-IMG-174). The buffer is pooled, so a
    // call allocates nothing once the pool is warm.
    private static bool IsSvgz(ReadOnlySpan<byte> head)
    {
        ReadOnlySpan<byte> compressed = head.Length > SvgRootScanner.MaxBytes ? head.Slice(0, SvgRootScanner.MaxBytes) : head;
        byte[] buffer = ArrayPool<byte>.Shared.Rent(SvgRootScanner.MaxBytes);
        try
        {
            int written = GzipPrefix.Inflate(compressed, buffer.AsSpan(0, SvgRootScanner.MaxBytes));
            return written > 0 && SvgRootScanner.TryFindRoot(buffer.AsSpan(0, written), out _, out _);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    // Big-endian four-character codes of the brands that matter.
    private static class Brand
    {
        public const uint Avif = 0x61766966; // avif
        public const uint Avis = 0x61766973; // avis
        public const uint Heic = 0x68656963; // heic
        public const uint Heix = 0x68656978; // heix
        public const uint Mif1 = 0x6D696631; // mif1
    }
}
