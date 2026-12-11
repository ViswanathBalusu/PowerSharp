// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Globalization;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.Png;

/// <summary>The content of a cICP chunk: the code points of ITU-T H.273 (W3C PNG Third Edition, section 11.3.2.5).</summary>
/// <param name="Primaries">The colour primaries.</param>
/// <param name="Transfer">The transfer characteristics.</param>
/// <param name="Matrix">The matrix coefficients; 0 for PNG.</param>
/// <param name="FullRange">The video full range flag; 1 for PNG.</param>
internal readonly record struct PngCicp(byte Primaries, byte Transfer, byte Matrix, byte FullRange);

/// <summary>
/// The colour chunks of a PNG file and the decision that they lead to (W3C PNG Third Edition, section 11.3.2; FR-IMG-218 to FR-IMG-220):
/// cICP, iCCP, sRGB, gAMA and cHRM, with the HDR metadata of mDCV and cLLI. <see cref="Read"/> takes the chunks as the decoder meets them
/// (the first of each kind counts); <see cref="CreateTransform"/> applies the precedence cICP over iCCP over sRGB over gAMA and cHRM.
/// </summary>
/// <remarks>
/// <para>
/// <b>What changes the pixels.</b> With <see cref="ColorConversion.None"/> nothing does. Otherwise: cICP wins when it is valid (matrix
/// coefficients 0, full range 1; anything else is ignored with PS1404). Colour primaries 1, 5, 6, 9 and 12 are known; with an SDR transfer
/// (1, 6, 13, 14 or 15, the sRGB and BT.709 family) and the sRGB primaries the pixels are sRGB already (FR-IMG-220); other known primaries
/// are converted to the sRGB primaries by a matrix; transfer 8 (linear) is encoded with the sRGB curve; PQ (16) and HLG (18) are tone
/// mapped to SDR sRGB (<see cref="PngHdrTransform"/>, <see cref="DecodeOptions.ToneMapping"/>); anything else is not supported and the
/// chunk is ignored with PS1404. Without cICP, a valid iCCP profile is next: its bytes go to <see cref="ImageMetadata.IccProfile"/>, and
/// <see cref="ColorConversion.KeepProfile"/> attaches them to the image. Converting the pixels through the profile
/// (<see cref="ColorConversion.ToSrgb"/>) needs the ICC transform of chapter 14 section 4.24, which arrives with S14.14; until then the
/// pixels are left as they are and PS1407 is reported. Next comes sRGB (the pixels are sRGB). Last, gAMA is applied when
/// <see cref="DecodeOptions.ApplyPngGamma"/> is set and the value differs from 45455 by more than 1 % (FR-IMG-219, spec 14 section 6.4.3).
/// cHRM alone is ignored (section 6.4.3).
/// </para>
/// <para>
/// <b>Bounds.</b> The iCCP profile is inflated within <see cref="ImageLimits.MaxIccBytes"/>: a bigger profile is dropped with PS1416, and
/// a profile that is not valid (no ICC header, a declared size above the data, a corrupt stream) with PS1407; in both cases the
/// next colour chunk in the order decides (FR-IMG-701).
/// </para>
/// </remarks>
internal sealed class PngColorInfo
{
    private const long SignificantGammaDeviationPercent = 1;
    private const uint SrgbGamma = 45455;
    private const int IccHeaderBytes = 128;
    private const int MaxProfileNameBytes = 79;

    private readonly DecodeRequest _request;
    private bool _gammaSeen;
    private bool _srgbSeen;
    private bool _cicpSeen;
    private bool _iccSeen;
    private bool _mdcvSeen;
    private bool _clliSeen;
    private uint _gamma;
    private PngCicp _cicp;
    private byte[]? _icc;
    private double _maxLuminance;
    private double _minLuminance;
    private double _maxContentLight;

    /// <summary>Initializes the collector.</summary>
    /// <param name="request">The request of the decode, whose options, limits and reporter apply.</param>
    internal PngColorInfo(DecodeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        _request = request;
    }

    /// <summary>Gets the inflated bytes of the iCCP profile; empty when the file has none or it is not usable.</summary>
    internal ReadOnlyMemory<byte> IccProfile => _icc ?? default;

    /// <summary>Gets a value that tells whether the file has a valid cICP chunk, which takes precedence over a profile.</summary>
    internal bool HasCicp => _cicpSeen;

    /// <summary>Reads one chunk if it is one of cICP, iCCP, sRGB, gAMA, cHRM, mDCV or cLLI.</summary>
    /// <param name="type">The chunk type.</param>
    /// <param name="data">The data of the chunk.</param>
    /// <param name="offset">The byte offset of the chunk in the file, for diagnostics.</param>
    /// <returns><see langword="true"/> when the chunk is one that this class reads (whether or not it was usable).</returns>
    internal bool Read(uint type, ReadOnlySpan<byte> data, long offset)
    {
        switch (type)
        {
            case PngChunkType.Gama:
                ReadGamma(data, offset);
                return true;
            case PngChunkType.Chrm:
                // cHRM without cICP, iCCP or sRGB is ignored (spec 14 section 6.4.3), and with one of them it is superseded.
                return true;
            case PngChunkType.Srgb:
                ReadSrgb(data, offset);
                return true;
            case PngChunkType.Iccp:
                ReadProfile(data, offset);
                return true;
            case PngChunkType.Cicp:
                ReadCicp(data, offset);
                return true;
            case PngChunkType.Mdcv:
                ReadMasteringDisplay(data, offset);
                return true;
            case PngChunkType.Clli:
                ReadContentLight(data, offset);
                return true;
            default:
                return false;
        }
    }

    /// <summary>Tells whether a gAMA value differs from 45455 by more than 1 % (FR-IMG-219).</summary>
    /// <param name="gamma">The gAMA value: the file gamma times 100,000.</param>
    /// <returns><see langword="true"/> when the gamma is applied.</returns>
    internal static bool IsSignificantGamma(uint gamma)
    {
        long deviation = Math.Abs((long)gamma - SrgbGamma);
        return deviation * 100 > SrgbGamma * SignificantGammaDeviationPercent;
    }

    /// <summary>
    /// Decides which colour chunk applies and builds the change of the pixels that it asks for, or reports that the pixels are as they
    /// are.
    /// </summary>
    /// <param name="gray">Whether the image has no colour (colour types 0 and 4).</param>
    /// <returns>The transform, or <see langword="null"/> when the pixels are left as they are.</returns>
    internal PngColorTransform? CreateTransform(bool gray)
    {
        ColorConversion conversion = _request.Options.Color;
        if (conversion == ColorConversion.None)
        {
            return null;
        }

        if (_cicpSeen)
        {
            return CreateCicpTransform(gray);
        }

        if (_icc is not null)
        {
            if (conversion == ColorConversion.ToSrgb)
            {
                // The profile conversion arrives with S14.14; until then the pixels stay as stored.
                _request.Reporter.Report(DiagnosticDescriptors.IccProfileIgnored, Location(0), deduplicationKey: "iccp");
            }

            return null;
        }

        if (_srgbSeen)
        {
            return null;
        }

        if (_gammaSeen && _request.Options.ApplyPngGamma && IsSignificantGamma(_gamma))
        {
            return new PngGammaTransform(_gamma);
        }

        return null;
    }

    private PngColorTransform? CreateCicpTransform(bool gray)
    {
        if (!PngTransfer.TryGetPrimaries(_cicp.Primaries, out PngChromaticities primaries))
        {
            ReportUnsupported("cicp");
            return null;
        }

        double[] matrix = PngTransfer.ToSrgbPrimaries(primaries);
        switch (_cicp.Transfer)
        {
            case 1 or 6 or 13 or 14 or 15:
                return PngTransfer.IsIdentity(matrix) ? null : new PngSdrTransform(linearTransfer: false, matrix, gray);
            case 8:
                return new PngSdrTransform(linearTransfer: true, matrix, gray);
            case 16 or 18:
                bool hlg = _cicp.Transfer == 18;
                double peak = hlg ? 1000.0 : PngTransfer.PqPeak;
                double black = 0.0;
                if (_mdcvSeen)
                {
                    peak = _maxLuminance;
                    black = _minLuminance;
                }

                if (_clliSeen && _maxContentLight > 0.0)
                {
                    peak = _mdcvSeen ? Math.Min(peak, _maxContentLight) : _maxContentLight;
                }

                peak = Math.Max(peak, black + 1.0);
                return new PngHdrTransform(hlg, matrix, black, peak, _request.Options.ToneMapping == HdrToneMapping.Clip, gray);
            default:
                ReportUnsupported("cicp");
                return null;
        }
    }

    private void ReadGamma(ReadOnlySpan<byte> data, long offset)
    {
        if (_gammaSeen)
        {
            return;
        }

        uint value = data.Length == 4 ? BinaryPrimitives.ReadUInt32BigEndian(data) : 0;
        if (value == 0)
        {
            Ignore(PngChunkType.Gama, offset);
            return;
        }

        _gammaSeen = true;
        _gamma = value;
    }

    private void ReadSrgb(ReadOnlySpan<byte> data, long offset)
    {
        if (_srgbSeen)
        {
            return;
        }

        if (data.Length != 1 || data[0] > 3)
        {
            Ignore(PngChunkType.Srgb, offset);
            return;
        }

        _srgbSeen = true;
    }

    private void ReadCicp(ReadOnlySpan<byte> data, long offset)
    {
        if (_cicpSeen)
        {
            return;
        }

        // PNG fixes the matrix coefficients to 0 (RGB) and the full range flag to 1; a chunk that says otherwise is not valid.
        if (data.Length != 4 || data[2] != 0 || data[3] != 1)
        {
            Ignore(PngChunkType.Cicp, offset);
            return;
        }

        _cicpSeen = true;
        _cicp = new PngCicp(data[0], data[1], data[2], data[3]);
    }

    private void ReadMasteringDisplay(ReadOnlySpan<byte> data, long offset)
    {
        if (_mdcvSeen)
        {
            return;
        }

        if (data.Length != 24)
        {
            Ignore(PngChunkType.Mdcv, offset);
            return;
        }

        // Six 16-bit chromaticities (not needed), then the maximum and minimum luminance in units of 0.0001 cd/m².
        _mdcvSeen = true;
        _maxLuminance = BinaryPrimitives.ReadUInt32BigEndian(data[16..]) / 10_000.0;
        _minLuminance = BinaryPrimitives.ReadUInt32BigEndian(data[20..]) / 10_000.0;
    }

    private void ReadContentLight(ReadOnlySpan<byte> data, long offset)
    {
        if (_clliSeen)
        {
            return;
        }

        if (data.Length != 8)
        {
            Ignore(PngChunkType.Clli, offset);
            return;
        }

        // The maximum content light level, then the maximum frame-average light level (not needed), in units of 0.0001 cd/m².
        _clliSeen = true;
        _maxContentLight = BinaryPrimitives.ReadUInt32BigEndian(data) / 10_000.0;
    }

    // iCCP: profile name (1 to 79 bytes), NUL, compression method 0, the zlib stream of the profile (PNG section 11.3.2.3).
    private void ReadProfile(ReadOnlySpan<byte> data, long offset)
    {
        if (_iccSeen)
        {
            return;
        }

        _iccSeen = true;
        int separator = data.IndexOf((byte)0);
        if (separator is < 1 or > MaxProfileNameBytes || separator + 2 > data.Length || data[separator + 1] != 0)
        {
            Ignore(PngChunkType.Iccp, offset);
            return;
        }

        switch (PngInflate.TryInflate(data[(separator + 2)..], _request.Limits.MaxIccBytes, out byte[] profile))
        {
            case PngInflateStatus.TooLarge:
                _request.Reporter.Report(DiagnosticDescriptors.ImageLimitReached, Location(offset), deduplicationKey: "iccp");
                return;
            case PngInflateStatus.Ok when IsProfile(profile):
                _icc = profile;
                return;
            default:
                _request.Reporter.Report(DiagnosticDescriptors.IccProfileIgnored, Location(offset), deduplicationKey: "iccp:invalid");
                return;
        }
    }

    // A profile has the 128-byte header with its size in the first four bytes and the signature "acsp" at offset 36 (ICC.1 section 7.2).
    private static bool IsProfile(byte[] profile)
    {
        if (profile.Length < IccHeaderBytes)
        {
            return false;
        }

        uint declared = BinaryPrimitives.ReadUInt32BigEndian(profile);
        return declared >= IccHeaderBytes && declared <= profile.Length && profile[36] == (byte)'a' && profile[37] == (byte)'c'
            && profile[38] == (byte)'s' && profile[39] == (byte)'p';
    }

    private static DiagnosticLocation Location(long offset)
    {
        return new DiagnosticLocation(PartName: nameof(ImageFormat.Png), ByteOffset: offset);
    }

    private void Ignore(uint type, long offset)
    {
        _request.Reporter.Report(
            DiagnosticDescriptors.ImageFeatureUnsupported,
            Location(offset),
            deduplicationKey: string.Create(CultureInfo.InvariantCulture, $"ignored:{PngChunkType.ToText(type)}"));
    }

    private void ReportUnsupported(string key)
    {
        _request.Reporter.Report(DiagnosticDescriptors.ImageFeatureUnsupported, Location(0), deduplicationKey: key);
    }
}
