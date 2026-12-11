// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using System.Text.Unicode;
using PowerSharp.Imaging.Codecs.Png;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>
/// Collects what the application and comment segments of a JPEG stream state besides the pixels (FR-IMG-260..262): the JFIF density, the
/// Adobe colour transform, the Exif orientation and resolution, the ICC profile reassembled from its APP2 segments, the first XMP packet
/// and the comments. Nothing is applied to the pixels. The first JFIF, Adobe, Exif and XMP segment counts; later ones are ignored.
/// </summary>
/// <remarks>
/// <para>
/// <b>ICC (FR-IMG-260).</b> Segments of <c>ICC_PROFILE\0</c> carry a sequence number (1 to count) and the count. The profile is built when
/// all of them have arrived, whatever their order. A count that differs between segments, a sequence number of 0 or above the count, a
/// number that appears twice, or segments missing at the end of the stream (<see cref="Complete"/>) drop the profile with PS1407; a profile
/// above <see cref="ImageLimits.MaxIccBytes"/> is dropped with PS1416 before it is assembled, so the memory in use stays below the limit.
/// The profile is not checked for ICC validity here; the colour conversion drops an invalid one with PS1407.
/// </para>
/// <para>
/// <b>Exif (FR-IMG-261).</b> An APP1 segment of <c>Exif\0\0</c> holds a TIFF stream of either byte order; the orientation and the
/// resolution of its first directory are read with <see cref="PngExif"/>, which bounds every offset and count. A malformed stream is
/// ignored with PS1404. <b>XMP:</b> the first APP1 segment of <c>http://ns.adobe.com/xap/1.0/</c> is kept as the bytes of its packet
/// (extended XMP segments are not read).
/// </para>
/// <para>
/// <b>Text.</b> Comments and the XMP packet together stay within <see cref="ImageLimits.MaxDecodedTextBytes"/> (each entry also counts
/// a fixed overhead); what does not fit is dropped and PS1416 is reported once. A comment is read as UTF-8 when it is valid UTF-8,
/// otherwise as Latin-1; trailing NUL bytes are removed and an empty comment is not kept.
/// </para>
/// </remarks>
internal sealed class JpegMetadata
{
    private const double CentimetresPerInch = 2.54;
    private const double MinDpi = 1.0;
    private const double MaxDpi = 100_000.0;
    private const int JfifDataBytes = 14;
    private const int AdobeDataBytes = 12;
    private const int IccHeaderBytes = 14;
    private const int EntryOverheadBytes = 32;

    private static ReadOnlySpan<byte> JfifSignature => "JFIF\0"u8;

    private static ReadOnlySpan<byte> AdobeSignature => "Adobe"u8;

    private static ReadOnlySpan<byte> ExifSignature => "Exif\0\0"u8;

    private static ReadOnlySpan<byte> XmpSignature => "http://ns.adobe.com/xap/1.0/\0"u8;

    private static ReadOnlySpan<byte> IccSignature => "ICC_PROFILE\0"u8;

    private readonly DecodeRequest _request;
    private readonly List<string> _comments = [];
    private byte[]? _xmp;
    private bool _exifSeen;
    private bool _exifValid;
    private PngExifInfo _exif = new(ExifOrientation.Unspecified, null, null);
    private long _textBytes;
    private bool _textLimitReported;

    private IccState _iccState;
    private byte[]?[]? _iccChunks;
    private int _iccReceived;
    private long _iccBytes;
    private byte[]? _icc;

    private enum IccState
    {
        None,
        Collecting,
        Complete,
        Dropped,
    }

    /// <summary>Initializes the collector.</summary>
    /// <param name="request">The request of the decode, whose reporter and limits apply.</param>
    internal JpegMetadata(DecodeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        _request = request;
    }

    /// <summary>Gets a value that tells whether the stream has a JFIF APP0 segment (FR-IMG-255).</summary>
    internal bool HasJfif { get; private set; }

    /// <summary>Gets the major version of the JFIF segment.</summary>
    internal int JfifMajorVersion { get; private set; }

    /// <summary>Gets the minor version of the JFIF segment.</summary>
    internal int JfifMinorVersion { get; private set; }

    /// <summary>Gets the density unit of the JFIF segment: 0 (the densities are an aspect ratio), 1 (dots per inch) or 2 (dots per centimetre); also 0 when the segment states another value.</summary>
    internal int JfifDensityUnit { get; private set; }

    /// <summary>Gets the horizontal density of the JFIF segment, in the unit of <see cref="JfifDensityUnit"/>.</summary>
    internal int JfifDensityX { get; private set; }

    /// <summary>Gets the vertical density of the JFIF segment, in the unit of <see cref="JfifDensityUnit"/>.</summary>
    internal int JfifDensityY { get; private set; }

    /// <summary>Gets a value that tells whether the stream has an Adobe APP14 segment (FR-IMG-255).</summary>
    internal bool HasAdobe { get; private set; }

    /// <summary>Gets the Adobe colour transform: 0 (RGB or CMYK), 1 (YCbCr) or 2 (YCCK); other values are stored as they are. Meaningful when <see cref="HasAdobe"/>.</summary>
    internal int AdobeTransform { get; private set; }

    /// <summary>Gets the DCT code version of the Adobe segment. Meaningful when <see cref="HasAdobe"/>.</summary>
    internal int AdobeVersion { get; private set; }

    /// <summary>Gets the orientation of the Exif segment; <see cref="ExifOrientation.Unspecified"/> without a usable one.</summary>
    internal ExifOrientation Orientation => _exif.Orientation;

    /// <summary>Gets a value that tells whether the stream has a readable Exif segment.</summary>
    internal bool HasExif => _exifValid;

    /// <summary>Gets the ICC profile that the APP2 segments hold; empty without a complete, consistent profile.</summary>
    internal ReadOnlyMemory<byte> IccProfile => _icc;

    /// <summary>Gets the bytes of the XMP packet of the first XMP segment; empty without one.</summary>
    internal ReadOnlyMemory<byte> Xmp => _xmp;

    /// <summary>Gets the comments in stream order.</summary>
    internal IReadOnlyList<string> Comments => _comments;

    /// <summary>Reads one application or comment segment; others are not looked at.</summary>
    /// <param name="marker">The marker code: APP0 to APP15 or COM.</param>
    /// <param name="body">The bytes of the segment after its length field.</param>
    /// <param name="offset">The byte offset of the marker in the stream, for diagnostics.</param>
    internal void ReadSegment(byte marker, ReadOnlySpan<byte> body, long offset)
    {
        switch (marker)
        {
            case JpegMarker.App0:
                ReadJfif(body);
                break;
            case JpegMarker.App1:
                ReadApp1(body, offset);
                break;
            case JpegMarker.App2:
                ReadIcc(body, offset);
                break;
            case JpegMarker.App14:
                ReadAdobe(body);
                break;
            case JpegMarker.Com:
                ReadComment(body);
                break;
            default:
                break;
        }
    }

    /// <summary>
    /// Ends the collection, when the reader reaches the end of the stream: an ICC profile with segments missing is dropped with PS1407.
    /// </summary>
    internal void Complete()
    {
        if (_iccState == IccState.Collecting)
        {
            DropIcc(JpegIccReason.Incomplete, 0);
        }
    }

    /// <summary>
    /// Gets the resolution in dots per inch (FR-IMG-262): the JFIF density when its unit is 1 (dots per inch) or 2 (dots per centimetre,
    /// × 2.54), and for an axis it does not give, the Exif resolution. A value outside 1 to 100,000 is unspecified and reports PS1415 once.
    /// </summary>
    /// <param name="dpiX">The horizontal resolution; <see langword="null"/> when unspecified.</param>
    /// <param name="dpiY">The vertical resolution; <see langword="null"/> when unspecified.</param>
    internal void GetDpi(out double? dpiX, out double? dpiY)
    {
        double scale = JfifDensityUnit switch
        {
            1 => 1.0,
            2 => CentimetresPerInch,
            _ => 0.0,
        };

        bool clamped = false;
        dpiX = Choose(scale > 0 ? JfifDensityX * scale : null, _exif.DpiX, ref clamped);
        dpiY = Choose(scale > 0 ? JfifDensityY * scale : null, _exif.DpiY, ref clamped);
        if (clamped)
        {
            _request.Reporter.Report(
                DiagnosticDescriptors.PictureValueClamped,
                new DiagnosticLocation(PartName: nameof(ImageFormat.Jpeg)),
                deduplicationKey: "dpi");
        }
    }

    private static double? Choose(double? jfif, double? exif, ref bool clamped)
    {
        foreach (double? candidate in (ReadOnlySpan<double?>)[jfif, exif])
        {
            if (candidate is not { } value)
            {
                continue;
            }

            if (value is >= MinDpi and <= MaxDpi)
            {
                return value;
            }

            clamped = true;
        }

        return null;
    }

    private void ReadJfif(ReadOnlySpan<byte> body)
    {
        if (HasJfif || body.Length < JfifDataBytes || !body.StartsWith(JfifSignature))
        {
            return;
        }

        HasJfif = true;
        JfifMajorVersion = body[5];
        JfifMinorVersion = body[6];
        int unit = body[7];
        JfifDensityUnit = unit is 1 or 2 ? unit : 0;
        JfifDensityX = BinaryPrimitives.ReadUInt16BigEndian(body[8..]);
        JfifDensityY = BinaryPrimitives.ReadUInt16BigEndian(body[10..]);
    }

    private void ReadAdobe(ReadOnlySpan<byte> body)
    {
        if (HasAdobe || body.Length < AdobeDataBytes || !body.StartsWith(AdobeSignature))
        {
            return;
        }

        HasAdobe = true;
        AdobeVersion = BinaryPrimitives.ReadUInt16BigEndian(body[5..]);
        AdobeTransform = body[11];
    }

    private void ReadApp1(ReadOnlySpan<byte> body, long offset)
    {
        if (body.StartsWith(ExifSignature))
        {
            ReadExif(body[ExifSignature.Length..], offset);
        }
        else if (body.StartsWith(XmpSignature))
        {
            ReadXmp(body[XmpSignature.Length..]);
        }
    }

    private void ReadExif(ReadOnlySpan<byte> tiff, long offset)
    {
        if (_exifSeen)
        {
            return;
        }

        _exifSeen = true;
        if (!PngExif.Read(tiff, _request.Limits.MaxIfdEntries, out PngExifInfo info))
        {
            _request.Reporter.Report(
                DiagnosticDescriptors.ImageFeatureUnsupported,
                new DiagnosticLocation(PartName: nameof(ImageFormat.Jpeg), ByteOffset: offset),
                deduplicationKey: "ignored:Exif");
            return;
        }

        _exif = info;
        _exifValid = true;
    }

    private void ReadXmp(ReadOnlySpan<byte> packet)
    {
        if (_xmp is not null || packet.IsEmpty || !Fits(packet.Length))
        {
            return;
        }

        _xmp = packet.ToArray();
        _textBytes += packet.Length + EntryOverheadBytes;
    }

    private void ReadComment(ReadOnlySpan<byte> body)
    {
        ReadOnlySpan<byte> text = body.TrimEnd((byte)0);
        if (text.IsEmpty || !Fits(text.Length))
        {
            return;
        }

        _comments.Add(Utf8.IsValid(text) ? Encoding.UTF8.GetString(text) : Encoding.Latin1.GetString(text));
        _textBytes += text.Length + EntryOverheadBytes;
    }

    private bool Fits(int bytes)
    {
        if (_textBytes + bytes + EntryOverheadBytes <= _request.Limits.MaxDecodedTextBytes)
        {
            return true;
        }

        if (!_textLimitReported)
        {
            _textLimitReported = true;
            _request.Reporter.Report(
                DiagnosticDescriptors.ImageLimitReached,
                new DiagnosticLocation(PartName: nameof(ImageFormat.Jpeg)),
                deduplicationKey: "text");
        }

        return false;
    }

    // APP2: "ICC_PROFILE\0", the sequence number (1 to count), the count, then a part of the profile.
    private void ReadIcc(ReadOnlySpan<byte> body, long offset)
    {
        if (!body.StartsWith(IccSignature) || _iccState is IccState.Complete or IccState.Dropped)
        {
            return;
        }

        if (body.Length < IccHeaderBytes)
        {
            DropIcc(JpegIccReason.Inconsistent, offset);
            return;
        }

        int sequence = body[IccSignature.Length];
        int count = body[IccSignature.Length + 1];
        ReadOnlySpan<byte> part = body[IccHeaderBytes..];
        if (count == 0 || sequence == 0 || sequence > count)
        {
            DropIcc(JpegIccReason.Inconsistent, offset);
            return;
        }

        if (_iccChunks is null)
        {
            _iccChunks = new byte[count][];
            _iccState = IccState.Collecting;
        }
        else if (_iccChunks.Length != count || _iccChunks[sequence - 1] is not null)
        {
            // The counts of two segments differ, or a sequence number appears twice.
            DropIcc(JpegIccReason.Inconsistent, offset);
            return;
        }

        _iccBytes += part.Length;
        if (_iccBytes > _request.Limits.MaxIccBytes)
        {
            DropIcc(JpegIccReason.TooLarge, offset);
            return;
        }

        _iccChunks[sequence - 1] = part.ToArray();
        _iccReceived++;
        if (_iccReceived == count)
        {
            Assemble();
        }
    }

    private void Assemble()
    {
        byte[]?[] chunks = _iccChunks!;
        byte[] profile = new byte[(int)_iccBytes];
        int position = 0;
        foreach (byte[]? chunk in chunks)
        {
            chunk!.CopyTo(profile, position);
            position += chunk.Length;
        }

        _icc = profile.Length == 0 ? null : profile;
        _iccChunks = null;
        _iccState = _icc is null ? IccState.Dropped : IccState.Complete;
    }

    private void DropIcc(JpegIccReason reason, long offset)
    {
        _iccState = IccState.Dropped;
        _iccChunks = null;
        _icc = null;
        _request.Reporter.Report(
            reason == JpegIccReason.TooLarge ? DiagnosticDescriptors.ImageLimitReached : DiagnosticDescriptors.IccProfileIgnored,
            new DiagnosticLocation(PartName: nameof(ImageFormat.Jpeg), ByteOffset: offset),
            deduplicationKey: "icc");
    }

    private enum JpegIccReason
    {
        Inconsistent,
        Incomplete,
        TooLarge,
    }
}
