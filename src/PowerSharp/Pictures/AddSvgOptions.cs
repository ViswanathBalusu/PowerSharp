// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Pictures;

/// <summary>Where the raster fallback of an SVG image comes from when the caller gives none (spec 14 section 3.3, FR-IMG-091, FR-IMG-093).</summary>
public enum SvgFallbackPolicy
{
    /// <summary>The image processing service renders it when one is given; otherwise it is the placeholder.</summary>
    GenerateIfServiceAvailable = 0,

    /// <summary>It is the placeholder, a transparent image of one pixel.</summary>
    Placeholder,
}

/// <summary>An SVG image and the raster image that applications without SVG support show for it (spec 14 section 3.3).</summary>
/// <param name="Svg">The SVG image, for <c>Blip.SvgImage</c>.</param>
/// <param name="Fallback">The raster fallback, for <c>Blip.Image</c>.</param>
public sealed record SvgImagePair(PresentationImage Svg, PresentationImage Fallback);

/// <summary>How <see cref="ImageCollection.AddSvg"/> gets the raster fallback of an SVG image (spec 14 section 3.3, FR-IMG-091 to FR-IMG-093).</summary>
/// <param name="Fallback">The fallback as an encoded raster image, for example PNG, or <see langword="null"/> to get one as <paramref name="Policy"/> says.</param>
/// <param name="Policy">Where the fallback comes from when <paramref name="Fallback"/> is <see langword="null"/>.</param>
/// <param name="FallbackScale">The pixels of a rendered fallback for each pixel of the SVG image at 96 DPI, 0.25 to 8; the default is 2.</param>
/// <param name="Service">
/// The image processing service that renders the fallback, the one that <c>SaveOptions.Layout.Images</c> takes, or <see langword="null"/> when there is none (IR-IMG-007): the fallback is then the
/// placeholder.
/// </param>
/// <param name="Diagnostics">Where PS1413 is reported when the fallback is the placeholder, or <see langword="null"/> for <see cref="DiagnosticsOptions.Default"/>.</param>
/// <exception cref="ArgumentOutOfRangeException"><paramref name="Policy"/> is not a member of <see cref="SvgFallbackPolicy"/>, or <paramref name="FallbackScale"/> is outside 0.25 to 8.</exception>
public sealed record AddSvgOptions(
    ReadOnlyMemory<byte>? Fallback = null,
    SvgFallbackPolicy Policy = SvgFallbackPolicy.GenerateIfServiceAvailable,
    double FallbackScale = 2.0,
    IImageProcessingService? Service = null,
    DiagnosticsOptions? Diagnostics = null)
{
    private const double MinScale = 0.25;
    private const double MaxScale = 8.0;

    private readonly SvgFallbackPolicy _policy = CheckPolicy(Policy);
    private readonly double _fallbackScale = CheckScale(FallbackScale);

    /// <summary>Gets where the fallback comes from when <see cref="Fallback"/> is <see langword="null"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="SvgFallbackPolicy"/>.</exception>
    public SvgFallbackPolicy Policy
    {
        get => _policy;
        init => _policy = CheckPolicy(value);
    }

    /// <summary>Gets the pixels of a rendered fallback for each pixel of the SVG image at 96 DPI.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside 0.25 to 8.</exception>
    public double FallbackScale
    {
        get => _fallbackScale;
        init => _fallbackScale = CheckScale(value);
    }

    /// <summary>Gets the options that a call without options uses.</summary>
    internal static AddSvgOptions Default { get; } = new();

    private static SvgFallbackPolicy CheckPolicy(SvgFallbackPolicy value, [CallerArgumentExpression(nameof(value))] string? name = null)
    {
        return Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(name, value, "The value is not a member of SvgFallbackPolicy.");
    }

    private static double CheckScale(double value, [CallerArgumentExpression(nameof(value))] string? name = null)
    {
        return value is >= MinScale and <= MaxScale ? value : throw new ArgumentOutOfRangeException(name, value, "The scale of the fallback must lie between 0.25 and 8.");
    }
}
