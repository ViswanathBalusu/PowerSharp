// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.Png;

/// <summary>
/// Collects what the ancillary chunks of a PNG file state besides the pixels (FR-IMG-194, FR-IMG-221, FR-IMG-222): the resolution from
/// pHYs (or, without pHYs, from eXIf), the orientation from eXIf, and the text entries of tEXt, zTXt and iTXt. Nothing is applied to the
/// pixels. The first chunk of each kind counts; a later one is ignored.
/// </summary>
/// <remarks>
/// <para>
/// Text is bounded: the bytes of all entries together (keywords and texts, after inflation) stay within
/// <see cref="ImageLimits.MaxDecodedTextBytes"/>, and a compressed text is inflated no further than what is left of that budget, so a
/// compressed bomb cannot grow past it (FR-IMG-701). An entry that does not fit is dropped and PS1416 is reported once. A chunk that is
/// malformed (wrong length, no keyword, a keyword of more than 79 bytes, an unknown compression method, a corrupt zlib stream) is ignored
/// with PS1404.
/// </para>
/// <para>
/// Keywords and the texts of tEXt and zTXt are Latin-1; iTXt is UTF-8, with the language tag in <see cref="ImageTextEntry.Language"/>
/// (the translated keyword is not kept). Resolution: pHYs unit 1 (metre) gives pixels per metre × 0.0254 dots per inch, and unit 0 leaves
/// the resolution unspecified (section 6.1); a value outside 1 to 100,000 is unspecified and reports PS1415.
/// </para>
/// </remarks>
internal sealed class PngMetadata
{
    private const double InchesPerMetre = 0.0254;
    private const int MaxKeywordBytes = 79;
    private const int PhysBytes = 9;

    private readonly DecodeRequest _request;
    private readonly List<ImageTextEntry> _text = [];
    private long _textBytes;
    private bool _textLimitReported;
    private bool _physSeen;
    private bool _exifSeen;
    private double? _physDpiX;
    private double? _physDpiY;
    private PngExifInfo _exif = new(ExifOrientation.Unspecified, null, null);

    /// <summary>Initializes the collector.</summary>
    /// <param name="request">The request of the decode, whose reporter and limits apply.</param>
    internal PngMetadata(DecodeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        _request = request;
    }

    /// <summary>Gets the orientation of the eXIf chunk; <see cref="ExifOrientation.Unspecified"/> without one.</summary>
    internal ExifOrientation Orientation => _exif.Orientation;

    /// <summary>Gets the text entries in file order.</summary>
    internal IReadOnlyList<ImageTextEntry> TextEntries => _text;

    /// <summary>Gets the horizontal resolution in dots per inch from pHYs, or from eXIf when the file has no pHYs; <see langword="null"/> when unspecified.</summary>
    internal double? DpiX => _physSeen ? _physDpiX : _exif.DpiX;

    /// <summary>Gets the vertical resolution in dots per inch from pHYs, or from eXIf when the file has no pHYs; <see langword="null"/> when unspecified.</summary>
    internal double? DpiY => _physSeen ? _physDpiY : _exif.DpiY;

    /// <summary>Reads one chunk if it is one of pHYs, eXIf, tEXt, zTXt or iTXt.</summary>
    /// <param name="type">The chunk type.</param>
    /// <param name="data">The data of the chunk.</param>
    /// <param name="offset">The byte offset of the chunk in the file, for diagnostics.</param>
    /// <returns><see langword="true"/> when the chunk is one that this class reads (whether or not it was usable).</returns>
    internal bool Read(uint type, ReadOnlySpan<byte> data, long offset)
    {
        switch (type)
        {
            case PngChunkType.Phys:
                ReadPhys(data, offset);
                return true;
            case PngChunkType.Exif:
                ReadExif(data, offset);
                return true;
            case PngChunkType.Text:
                ReadText(data, offset);
                return true;
            case PngChunkType.Ztxt:
                ReadCompressedText(data, offset);
                return true;
            case PngChunkType.Itxt:
                ReadInternationalText(data, offset);
                return true;
            default:
                return false;
        }
    }

    private static int IndexOfNul(ReadOnlySpan<byte> data)
    {
        return data.IndexOf((byte)0);
    }

    private void ReadPhys(ReadOnlySpan<byte> data, long offset)
    {
        if (_physSeen)
        {
            return;
        }

        if (data.Length != PhysBytes)
        {
            Ignore(PngChunkType.Phys, offset);
            return;
        }

        _physSeen = true;
        if (data[8] != 1)
        {
            // Unit 0 states only the aspect ratio: the resolution stays unspecified (FR-IMG-221).
            return;
        }

        _physDpiX = ToDpi(BinaryPrimitives.ReadUInt32BigEndian(data), offset);
        _physDpiY = ToDpi(BinaryPrimitives.ReadUInt32BigEndian(data[4..]), offset);
    }

    private double? ToDpi(uint pixelsPerMetre, long offset)
    {
        double dpi = pixelsPerMetre * InchesPerMetre;
        if (dpi is >= 1.0 and <= 100_000.0)
        {
            return dpi;
        }

        _request.Reporter.Report(
            DiagnosticDescriptors.PictureValueClamped,
            new DiagnosticLocation(PartName: nameof(ImageFormat.Png), ByteOffset: offset),
            deduplicationKey: "phys");
        return null;
    }

    private void ReadExif(ReadOnlySpan<byte> data, long offset)
    {
        if (_exifSeen)
        {
            return;
        }

        _exifSeen = true;
        if (!PngExif.Read(data, _request.Limits.MaxIfdEntries, out PngExifInfo info))
        {
            Ignore(PngChunkType.Exif, offset);
            return;
        }

        _exif = info;
    }

    // tEXt: keyword, NUL, text (Latin-1).
    private void ReadText(ReadOnlySpan<byte> data, long offset)
    {
        int separator = IndexOfNul(data);
        if (!IsKeyword(separator))
        {
            Ignore(PngChunkType.Text, offset);
            return;
        }

        ReadOnlySpan<byte> text = data[(separator + 1)..];
        if (!Fits(separator + (long)text.Length))
        {
            return;
        }

        Add(new ImageTextEntry(Encoding.Latin1.GetString(data[..separator]), Encoding.Latin1.GetString(text)), separator + (long)text.Length);
    }

    // zTXt: keyword, NUL, compression method (0), zlib stream (Latin-1 text).
    private void ReadCompressedText(ReadOnlySpan<byte> data, long offset)
    {
        int separator = IndexOfNul(data);
        if (!IsKeyword(separator) || separator + 2 > data.Length || data[separator + 1] != 0)
        {
            Ignore(PngChunkType.Ztxt, offset);
            return;
        }

        if (!TryInflateText(data[(separator + 2)..], separator, PngChunkType.Ztxt, offset, out byte[] text))
        {
            return;
        }

        Add(new ImageTextEntry(Encoding.Latin1.GetString(data[..separator]), Encoding.Latin1.GetString(text)), separator + (long)text.Length);
    }

    // iTXt: keyword, NUL, compression flag, compression method, language tag, NUL, translated keyword, NUL, text (UTF-8).
    private void ReadInternationalText(ReadOnlySpan<byte> data, long offset)
    {
        int separator = IndexOfNul(data);
        if (!IsKeyword(separator) || separator + 3 > data.Length)
        {
            Ignore(PngChunkType.Itxt, offset);
            return;
        }

        byte flag = data[separator + 1];
        byte method = data[separator + 2];
        ReadOnlySpan<byte> rest = data[(separator + 3)..];
        int languageEnd = IndexOfNul(rest);
        if (flag > 1 || (flag == 1 && method != 0) || languageEnd < 0)
        {
            Ignore(PngChunkType.Itxt, offset);
            return;
        }

        ReadOnlySpan<byte> afterLanguage = rest[(languageEnd + 1)..];
        int translatedEnd = IndexOfNul(afterLanguage);
        if (translatedEnd < 0)
        {
            Ignore(PngChunkType.Itxt, offset);
            return;
        }

        ReadOnlySpan<byte> content = afterLanguage[(translatedEnd + 1)..];
        byte[] text;
        if (flag == 1)
        {
            if (!TryInflateText(content, separator, PngChunkType.Itxt, offset, out text))
            {
                return;
            }
        }
        else
        {
            if (!Fits(separator + (long)content.Length))
            {
                return;
            }

            text = content.ToArray();
        }

        string? language = languageEnd == 0 ? null : Encoding.ASCII.GetString(rest[..languageEnd]);
        Add(
            new ImageTextEntry(Encoding.Latin1.GetString(data[..separator]), Encoding.UTF8.GetString(text), language),
            separator + (long)text.Length);
    }

    // A keyword is 1 to 79 bytes (PNG section 11.3.4.2); separator is the position of its terminating NUL, or -1.
    private static bool IsKeyword(int separator)
    {
        return separator is >= 1 and <= MaxKeywordBytes;
    }

    private bool TryInflateText(ReadOnlySpan<byte> compressed, int keywordBytes, uint type, long offset, out byte[] text)
    {
        long left = _request.Limits.MaxDecodedTextBytes - _textBytes - keywordBytes;
        if (left < 0)
        {
            ReportTextLimit();
            text = [];
            return false;
        }

        switch (PngInflate.TryInflate(compressed, left, out text))
        {
            case PngInflateStatus.Ok:
                return true;
            case PngInflateStatus.TooLarge:
                ReportTextLimit();
                return false;
            default:
                Ignore(type, offset);
                return false;
        }
    }

    private bool Fits(long bytes)
    {
        if (_textBytes + bytes <= _request.Limits.MaxDecodedTextBytes)
        {
            return true;
        }

        ReportTextLimit();
        return false;
    }

    private void Add(ImageTextEntry entry, long bytes)
    {
        _text.Add(entry);
        _textBytes += bytes;
    }

    private void ReportTextLimit()
    {
        if (_textLimitReported)
        {
            return;
        }

        _textLimitReported = true;
        _request.Reporter.Report(DiagnosticDescriptors.ImageLimitReached, new DiagnosticLocation(PartName: nameof(ImageFormat.Png)), deduplicationKey: "text");
    }

    private void Ignore(uint type, long offset)
    {
        _request.Reporter.Report(
            DiagnosticDescriptors.ImageFeatureUnsupported,
            new DiagnosticLocation(PartName: nameof(ImageFormat.Png), ByteOffset: offset),
            deduplicationKey: string.Create(CultureInfo.InvariantCulture, $"ignored:{PngChunkType.ToText(type)}"));
    }
}
