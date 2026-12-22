// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Pdf.Color;

/// <summary>What the PDF writer does with a JPEG image that may be CMYK (spec 27 FR-PDF-084).</summary>
internal enum CmykJpegAction
{
    /// <summary>The JPEG does not have four components (or its header cannot be read); this policy has nothing to say and the ordinary image rules apply.</summary>
    NotCmyk,

    /// <summary>The encoded bytes are embedded unchanged as <c>/DCTDecode</c> in <see cref="CmykJpegDecision.ColorSpace"/>, with the <c>/Decode</c> array when <see cref="CmykJpegDecision.NeedsDecodeArray"/> is true.</summary>
    PassThrough,

    /// <summary>The JPEG is decoded and its pixels are written as sRGB, the way the decoder of spec 14 section 6.4.7 converts them (FR-PDF-153); see <see cref="CmykJpegDecision.Reason"/>.</summary>
    Decode,
}

/// <summary>Why a CMYK JPEG is decoded instead of passed through.</summary>
internal enum CmykJpegReason
{
    /// <summary>Not applicable: the image is passed through, or it is not a CMYK JPEG.</summary>
    None,

    /// <summary>The document conforms to PDF/A and the image has no valid embedded CMYK profile, so <c>DeviceCMYK</c> is not allowed (FR-PDF-081, FR-PDF-153).</summary>
    PdfAWithoutProfile,

    /// <summary>The Adobe APP14 marker names a transform that a four-component stream does not have (neither 0 nor 2); viewers disagree on it, so the writer does not rely on one.</summary>
    AmbiguousAdobeTransform,

    /// <summary>The frame is not an 8-bit baseline, extended sequential or progressive Huffman frame, which are the frames of <c>DCTDecode</c> (FR-PDF-142).</summary>
    UnsupportedFrame,
}

/// <summary>What the marker segments of a JPEG stream state about its color, read without decoding.</summary>
/// <param name="IsReadable">Whether the stream starts with SOI and has a frame header.</param>
/// <param name="ComponentCount">The component count of the frame; 0 when not readable.</param>
/// <param name="Precision">The sample precision in bits of the frame; 0 when not readable.</param>
/// <param name="FrameMarker">The marker code of the frame header (<c>0xC0</c> baseline, <c>0xC1</c> extended sequential, <c>0xC2</c> progressive, and so on); 0 when not readable.</param>
/// <param name="HasAdobe">Whether the stream has an Adobe APP14 segment (the first one counts).</param>
/// <param name="AdobeTransform">The transform byte of the Adobe segment: 0 (CMYK), 1 (YCbCr) or 2 (YCCK); 0 without a segment.</param>
internal readonly record struct CmykJpegInfo(bool IsReadable, int ComponentCount, int Precision, byte FrameMarker, bool HasAdobe, int AdobeTransform)
{
    /// <summary>Gets a value that tells whether the stream is readable and has four components, the CMYK and YCCK streams.</summary>
    public bool IsCmyk => IsReadable && ComponentCount == 4;

    /// <summary>
    /// Gets a value that tells whether the samples of a four-component stream are inverted ink amounts (0 is full ink): Adobe writes them
    /// inverted, and an Adobe APP14 segment is how a reader knows (spec 14 section 6.4.7).
    /// </summary>
    public bool IsInverted => IsCmyk && HasAdobe;

    /// <summary>Gets a value that tells whether the frame is one that <c>DCTDecode</c> reads: 8 bits, baseline, extended sequential or progressive, Huffman-coded.</summary>
    public bool IsDctDecodeFrame => IsReadable && Precision == 8 && FrameMarker is 0xC0 or 0xC1 or 0xC2;
}

/// <summary>The decision of <see cref="CmykJpegPolicy"/> for one image.</summary>
/// <param name="Action">What to do with the image.</param>
/// <param name="Reason">Why the image is decoded; <see cref="CmykJpegReason.None"/> otherwise.</param>
/// <param name="ColorSpace">The color space of the image dictionary for <see cref="CmykJpegAction.PassThrough"/>: <c>DeviceCMYK</c> or the <c>ICCBased</c> space of the embedded profile; <see langword="null"/> otherwise.</param>
/// <param name="IsInverted">Whether the samples are inverted ink amounts.</param>
internal readonly record struct CmykJpegDecision(CmykJpegAction Action, CmykJpegReason Reason, PdfColorSpace? ColorSpace, bool IsInverted)
{
    /// <summary>Gets a value that tells whether the image dictionary needs <c>/Decode [1 0 1 0 1 0 1 0]</c>: a passed-through stream with inverted samples.</summary>
    public bool NeedsDecodeArray => Action == CmykJpegAction.PassThrough && IsInverted;
}

/// <summary>
/// Decides how a four-component (CMYK or YCCK) JPEG is embedded in a PDF (spec 27 FR-PDF-084, FR-PDF-153, SR-PDF-070).
/// </summary>
/// <remarks>
/// <para>
/// <b>Inverted samples.</b> Adobe applications store the ink amounts of CMYK and YCCK JPEGs inverted, 0 being full ink, and say so with an
/// APP14 <c>Adobe</c> segment; a stream without the segment holds plain ink amounts. <c>DCTDecode</c> returns the samples as stored (after
/// the YCCK to CMYK transform, which it takes from the same segment), so an inverted stream needs <c>/Decode [1 0 1 0 1 0 1 0]</c> in the image
/// dictionary to turn the samples into ink amounts. The same array applies to <c>DeviceCMYK</c> and to an <c>ICCBased</c> space of four
/// components. The test is the presence of the segment, the rule of the decoder of <c>PowerSharp.Imaging</c> (spec 14 section 6.4.7), so
/// the PDF shows what the library renders.
/// </para>
/// <para>
/// <b>Choice.</b> In this order: a stream that is not CMYK is not this policy's business. A frame that <c>DCTDecode</c> does not read, or an
/// Adobe transform of 1 or above 2 on four components, is decoded (the viewers disagree about the latter, since the Adobe segment overrides
/// the <c>/ColorTransform</c> of the filter). A valid embedded profile of four components, checked by <see cref="ColorSpaceRegistry"/>, gives
/// an <c>ICCBased</c> pass-through; an invalid one is dropped with <c>PS2709</c> by the registry and the image is treated as having none. Without
/// a profile the image passes through as <c>DeviceCMYK</c>, except under PDF/A, where <c>DeviceCMYK</c> is not allowed and the image is
/// decoded to sRGB. The registry is asked for the profile only when the image passes through, so no unused profile object is written.
/// </para>
/// <para>
/// The segments are read with bounds checks and the number of segments is limited; nothing is allocated.
/// </para>
/// </remarks>
internal static class CmykJpegPolicy
{
    private const int MaxSegments = 4096;
    private const int MaxPadding = 1024;
    private const int AdobeDataBytes = 12;
    private const int FrameHeaderBytes = 6;
    private const byte StartOfScan = 0xDA;
    private const byte EndOfImage = 0xD9;
    private const byte Adobe = 0xEE;

    /// <summary>
    /// Reads the marker segments of a JPEG stream up to its first scan: the frame header (component count, precision, coding process) and the
    /// first Adobe APP14 segment.
    /// </summary>
    /// <param name="jpeg">The encoded stream.</param>
    /// <returns>What the segments state; not readable when the stream has no SOI or no frame header before the first scan.</returns>
    public static CmykJpegInfo Inspect(ReadOnlySpan<byte> jpeg)
    {
        return Inspect(jpeg, out _, out _);
    }

    /// <summary>Reads the segments and also the size in pixels that the frame header states.</summary>
    public static CmykJpegInfo Inspect(ReadOnlySpan<byte> jpeg, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (jpeg.Length < 4 || jpeg[0] != 0xFF || jpeg[1] != 0xD8)
        {
            return default;
        }

        bool frameSeen = false;
        int components = 0;
        int precision = 0;
        byte frameMarker = 0;
        bool adobeSeen = false;
        int adobeTransform = 0;
        int position = 2;
        for (int segment = 0; segment < MaxSegments; segment++)
        {
            if (!TryNextMarker(jpeg, ref position, out byte marker) || marker is StartOfScan or EndOfImage)
            {
                break;
            }

            // Markers without a length: TEM, SOI and the restart markers.
            if (marker == 0x01 || marker is >= 0xD0 and <= 0xD8)
            {
                continue;
            }

            if (position + 2 > jpeg.Length)
            {
                break;
            }

            int length = BinaryPrimitives.ReadUInt16BigEndian(jpeg[position..]);
            if (length < 2 || position + length > jpeg.Length)
            {
                break;
            }

            ReadOnlySpan<byte> body = jpeg.Slice(position + 2, length - 2);
            position += length;
            if (IsStartOfFrame(marker))
            {
                if (!frameSeen && body.Length >= FrameHeaderBytes)
                {
                    frameSeen = true;
                    frameMarker = marker;
                    precision = body[0];
                    components = body[5];
                    height = BinaryPrimitives.ReadUInt16BigEndian(body[1..]);
                    width = BinaryPrimitives.ReadUInt16BigEndian(body[3..]);
                }
            }
            else if (marker == Adobe && !adobeSeen && body.Length >= AdobeDataBytes && body.StartsWith("Adobe"u8))
            {
                adobeSeen = true;
                adobeTransform = body[11];
            }
        }

        return frameSeen && components > 0
            ? new CmykJpegInfo(true, components, precision, frameMarker, adobeSeen, adobeTransform)
            : default;
    }

    /// <summary>Reads the marker segments of <paramref name="jpeg"/> and decides how it is embedded; see <see cref="Resolve(in CmykJpegInfo, ReadOnlySpan{byte}, bool, ColorSpaceRegistry, DiagnosticLocation?)"/>.</summary>
    /// <param name="jpeg">The encoded stream.</param>
    /// <param name="iccProfile">The embedded ICC profile of the image, or empty.</param>
    /// <param name="pdfA">Whether the document conforms to PDF/A.</param>
    /// <param name="registry">The registry that validates and writes the profile.</param>
    /// <param name="location">Where the image is, for <c>PS2709</c>, or <see langword="null"/>.</param>
    /// <returns>The decision.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The registry writes the profile while another object is open.</exception>
    public static CmykJpegDecision Resolve(ReadOnlySpan<byte> jpeg, ReadOnlySpan<byte> iccProfile, bool pdfA, ColorSpaceRegistry registry, DiagnosticLocation? location = null)
    {
        return Resolve(Inspect(jpeg), iccProfile, pdfA, registry, location);
    }

    /// <summary>Decides how a JPEG with the given header facts is embedded (FR-PDF-084, FR-PDF-153).</summary>
    /// <param name="info">The facts of <see cref="Inspect(ReadOnlySpan{byte})"/>.</param>
    /// <param name="iccProfile">The embedded ICC profile of the image, or empty.</param>
    /// <param name="pdfA">Whether the document conforms to PDF/A.</param>
    /// <param name="registry">The registry that validates and writes the profile; asked only when the image passes through.</param>
    /// <param name="location">Where the image is, for <c>PS2709</c>, or <see langword="null"/>.</param>
    /// <returns>The decision.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The registry writes the profile while another object is open.</exception>
    public static CmykJpegDecision Resolve(in CmykJpegInfo info, ReadOnlySpan<byte> iccProfile, bool pdfA, ColorSpaceRegistry registry, DiagnosticLocation? location = null)
    {
        ArgumentNullException.ThrowIfNull(registry);
        if (!info.IsCmyk)
        {
            return new CmykJpegDecision(CmykJpegAction.NotCmyk, CmykJpegReason.None, null, false);
        }

        bool inverted = info.IsInverted;
        if (!info.IsDctDecodeFrame)
        {
            return new CmykJpegDecision(CmykJpegAction.Decode, CmykJpegReason.UnsupportedFrame, null, inverted);
        }

        if (info.HasAdobe && info.AdobeTransform is not (0 or 2))
        {
            return new CmykJpegDecision(CmykJpegAction.Decode, CmykJpegReason.AmbiguousAdobeTransform, null, inverted);
        }

        if (!iccProfile.IsEmpty)
        {
            PdfColorSpace profiled = registry.GetIccBased(iccProfile, 4, location);
            if (!profiled.IsDevice)
            {
                return new CmykJpegDecision(CmykJpegAction.PassThrough, CmykJpegReason.None, profiled, inverted);
            }
        }

        return pdfA
            ? new CmykJpegDecision(CmykJpegAction.Decode, CmykJpegReason.PdfAWithoutProfile, null, inverted)
            : new CmykJpegDecision(CmykJpegAction.PassThrough, CmykJpegReason.None, PdfColorSpace.DeviceCmyk, inverted);
    }

    /// <summary>
    /// Writes the entry <c>/Decode [1 0 1 0 1 0 1 0]</c> into the image dictionary that is open on <paramref name="writer"/>; it maps each
    /// inverted sample <c>s</c> to the ink amount <c>1 - s</c>.
    /// </summary>
    /// <param name="writer">The value writer, with a dictionary open.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    public static void WriteDecodeArray(PdfValueWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteName("Decode"u8);
        writer.BeginArray();
        for (int component = 0; component < 4; component++)
        {
            writer.WriteInteger(1);
            writer.WriteInteger(0);
        }

        writer.EndArray();
    }

    // SOF0..SOF15 except DHT (C4), JPG (C8) and DAC (CC).
    private static bool IsStartOfFrame(byte marker)
    {
        return marker is >= 0xC0 and <= 0xCF && marker is not (0xC4 or 0xC8 or 0xCC);
    }

    // Moves behind the next marker code; stray bytes, fill bytes and 0xFF00 stuffing are skipped, up to a bound.
    private static bool TryNextMarker(ReadOnlySpan<byte> jpeg, ref int position, out byte marker)
    {
        marker = 0;
        int skipped = 0;
        while (position < jpeg.Length)
        {
            if (jpeg[position++] != 0xFF)
            {
                if (++skipped > MaxPadding)
                {
                    return false;
                }

                continue;
            }

            while (position < jpeg.Length && jpeg[position] == 0xFF)
            {
                position++;
                if (++skipped > MaxPadding)
                {
                    return false;
                }
            }

            if (position >= jpeg.Length)
            {
                return false;
            }

            byte next = jpeg[position++];
            if (next == 0x00)
            {
                continue;
            }

            marker = next;
            return true;
        }

        return false;
    }
}
