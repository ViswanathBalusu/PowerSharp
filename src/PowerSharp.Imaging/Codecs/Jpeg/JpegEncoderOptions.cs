// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging;

/// <summary>How the JPEG encoder samples the two chroma components of a colour image (spec 14 section 3.5, FR-IMG-273).</summary>
public enum ChromaSubsampling
{
    /// <summary>4:4:4: every pixel has its own chroma sample; the MCU is 8 × 8 pixels.</summary>
    Yuv444 = 0,

    /// <summary>4:2:2: one chroma sample per two pixels of a row (box filtered); the MCU is 16 × 8 pixels.</summary>
    Yuv422 = 1,

    /// <summary>4:2:0: one chroma sample per 2 × 2 pixels (box filtered); the MCU is 16 × 16 pixels.</summary>
    Yuv420 = 2,
}

/// <summary>
/// The options of the JPEG encoder (spec 14 section 3.5, FR-IMG-196, FR-IMG-270..274, NFR-IMG-010). A value that is out of range is
/// rejected when it is set, so an instance is always valid.
/// </summary>
/// <remarks>
/// <para>
/// The same pixels and options give the same bytes on every platform: the transform, the quantization and the colour conversion use integer
/// arithmetic only. <see cref="Subsampling"/> applies to colour images; an image whose pixel format is gray is written as one gray component.
/// </para>
/// <para>
/// <see cref="Background"/> and <see cref="Diagnostics"/> are additions to the signature of spec 14 section 3.5: FR-IMG-274 names the
/// background, and PS1421 needs a sink to go to.
/// </para>
/// </remarks>
/// <param name="Quality">The quality from 1 (smallest file) to 100 (best picture); it scales the quantization tables of annex K.1 (FR-IMG-271).</param>
/// <param name="Subsampling">The chroma subsampling of colour images.</param>
/// <param name="OptimizeHuffman"><see langword="true"/> to write Huffman tables that are optimal for the image (annex K.2) instead of the standard tables of annex K.3 (FR-IMG-272).</param>
/// <param name="RestartInterval">The number of MCUs between restart markers, 0 for none, at most 65,535.</param>
/// <param name="Dpi">The resolution to write in the JFIF density; <see langword="null"/> writes the resolution of the image when it is not the default of 96 and a 1:1 aspect ratio otherwise.</param>
/// <param name="EmbedProfile"><see langword="true"/> to write the ICC profile of the image (APP2) when it has one that fits the colour model of the output.</param>
/// <param name="Background">The colour that pixels with alpha are composited on; <see langword="null"/> is opaque white (FR-IMG-274).</param>
/// <param name="Diagnostics">The sink that receives the diagnostics of the encode, or <see langword="null"/> for none.</param>
public sealed record JpegEncoderOptions(
    int Quality = 90,
    ChromaSubsampling Subsampling = ChromaSubsampling.Yuv420,
    bool OptimizeHuffman = false,
    int RestartInterval = 0,
    double? Dpi = null,
    bool EmbedProfile = true,
    Rgba32? Background = null,
    IDiagnosticsSink? Diagnostics = null) : EncoderOptions
{
    private const int MinimumQuality = 1;
    private const int MaximumQuality = 100;
    private const int MaximumRestartInterval = 65_535;
    private const double MinimumDpi = 1.0;
    private const double MaximumDpi = 100_000.0;

    private readonly int _quality = CheckQuality(Quality, nameof(Quality));
    private readonly ChromaSubsampling _subsampling = RequireDefined(Subsampling, nameof(Subsampling));
    private readonly int _restartInterval = CheckRestartInterval(RestartInterval, nameof(RestartInterval));
    private readonly double? _dpi = CheckDpi(Dpi, nameof(Dpi));

    /// <summary>Gets the quality from 1 to 100. The default is 90.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside 1 to 100.</exception>
    public int Quality
    {
        get => _quality;
        init => _quality = CheckQuality(value, nameof(Quality));
    }

    /// <summary>Gets the chroma subsampling of colour images. The default is <see cref="ChromaSubsampling.Yuv420"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a defined <see cref="ChromaSubsampling"/>.</exception>
    public ChromaSubsampling Subsampling
    {
        get => _subsampling;
        init => _subsampling = RequireDefined(value, nameof(Subsampling));
    }

    /// <summary>Gets the number of MCUs between restart markers, 0 for none. The default is 0.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside 0 to 65,535.</exception>
    public int RestartInterval
    {
        get => _restartInterval;
        init => _restartInterval = CheckRestartInterval(value, nameof(RestartInterval));
    }

    /// <summary>Gets the resolution in dots per inch for the JFIF density, or <see langword="null"/> to take the one of the image.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not finite or is outside 1 to 100,000.</exception>
    public double? Dpi
    {
        get => _dpi;
        init => _dpi = CheckDpi(value, nameof(Dpi));
    }

    /// <summary>
    /// Gets a value indicating whether the file is progressive (FR-IMG-275): the image arrives in scans that sharpen it, with Huffman tables that
    /// are optimal for each scan whatever <see cref="OptimizeHuffman"/> says. The pixels are those of the sequential file with the same options. The default is
    /// <see langword="false"/>; the encoder then writes a baseline file, which every program reads.
    /// </summary>
    public bool Progressive { get; init; }

    /// <inheritdoc />
    internal override ImageFormat Format => ImageFormat.Jpeg;

    private static ChromaSubsampling RequireDefined(ChromaSubsampling value, string name)
    {
        if (!Enum.IsDefined(value))
        {
            throw new ArgumentOutOfRangeException(name, value, "The value is not a defined member of its enumeration.");
        }

        return value;
    }

    private static int CheckQuality(int value, string paramName)
    {
        if (value is < MinimumQuality or > MaximumQuality)
        {
            throw new ArgumentOutOfRangeException(paramName, value, "The quality must be from 1 to 100.");
        }

        return value;
    }

    private static int CheckRestartInterval(int value, string paramName)
    {
        if (value is < 0 or > MaximumRestartInterval)
        {
            throw new ArgumentOutOfRangeException(paramName, value, "The restart interval must be from 0 to 65,535 MCUs.");
        }

        return value;
    }

    private static double? CheckDpi(double? value, string paramName)
    {
        if (value is { } dpi && !(double.IsFinite(dpi) && dpi >= MinimumDpi && dpi <= MaximumDpi))
        {
            throw new ArgumentOutOfRangeException(paramName, value, "The resolution must be from 1 to 100,000 dots per inch.");
        }

        return value;
    }
}
