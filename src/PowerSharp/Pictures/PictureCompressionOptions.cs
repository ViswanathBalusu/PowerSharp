// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;

namespace PowerSharp.Pictures;

/// <summary>The resolution that pictures are compressed to, in pixels per inch of the displayed size (spec 14 section 3.3, FR-IMG-131).</summary>
public enum PictureResolution
{
    /// <summary>330 pixels per inch, for high-resolution displays.</summary>
    Ppi330 = 0,

    /// <summary>220 pixels per inch, for printing and most displays.</summary>
    Ppi220,

    /// <summary>150 pixels per inch, for web pages and projectors.</summary>
    Ppi150,

    /// <summary>96 pixels per inch, for mail.</summary>
    Ppi96,

    /// <summary>72 pixels per inch.</summary>
    Ppi72,

    /// <summary>The default of the presentation (<see cref="ImageSettings.DefaultTargetPpi"/>), 220 when it has none.</summary>
    Document,

    /// <summary>The value of <see cref="PictureCompressionOptions.CustomPpi"/>.</summary>
    Custom,
}

/// <summary>
/// How pictures are compressed (spec 14 sections 3.3 and 6.5, FR-IMG-130 to FR-IMG-136). As <c>PptxSaveOptions.PictureCompression</c> the options apply to the saved file only and leave the presentation
/// as it is (FR-IMG-132).
/// </summary>
/// <remarks>
/// Compression needs the image processing service (<see cref="IImageProcessingService"/>) of <c>SaveOptions.Layout.Images</c>; without it a save writes the pictures as they are and reports PS1420.
/// Values are checked as they are assigned (IR-IMG-005); that <see cref="PictureResolution.Custom"/> has its value is checked by <see cref="Validate"/>, which every save calls.
/// </remarks>
/// <param name="Resolution">The target resolution; the default is <see cref="PictureResolution.Ppi220"/>.</param>
/// <param name="CustomPpi">The target of <see cref="PictureResolution.Custom"/> in pixels per inch, 36 to 1200, or <see langword="null"/>.</param>
/// <param name="DeleteCroppedAreas"><see langword="true"/> (the default) to remove the parts of pictures that cropping hides.</param>
/// <param name="JpegQuality">The quality of recompressed JPEG images, 1 to 100; the default is 90.</param>
/// <param name="ConvertUncompressedToPng"><see langword="true"/> (the default) to write recompressed BMP and uncompressed TIFF images as PNG.</param>
/// <param name="ThresholdFactor">How far the resolution of an image must exceed the target before it is scaled down, as a factor of at least 1; the default is 1.</param>
/// <exception cref="ArgumentOutOfRangeException">A value is outside its range.</exception>
public sealed record PictureCompressionOptions(
    PictureResolution Resolution = PictureResolution.Ppi220,
    int? CustomPpi = null,
    bool DeleteCroppedAreas = true,
    int JpegQuality = 90,
    bool ConvertUncompressedToPng = true,
    double ThresholdFactor = 1.0)
{
    /// <summary>The target when the presentation names none (FR-IMG-131).</summary>
    internal const int DefaultPpi = 220;

    private const int MinPpi = 36;
    private const int MaxPpi = 1200;

    private readonly PictureResolution _resolution = CheckResolution(Resolution);
    private readonly int? _customPpi = CheckPpi(CustomPpi);
    private readonly int _jpegQuality = CheckQuality(JpegQuality);
    private readonly double _thresholdFactor = CheckFactor(ThresholdFactor);

    /// <summary>Gets the target resolution.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="PictureResolution"/>.</exception>
    public PictureResolution Resolution
    {
        get => _resolution;
        init => _resolution = CheckResolution(value);
    }

    /// <summary>Gets the target of <see cref="PictureResolution.Custom"/> in pixels per inch, or <see langword="null"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside 36 to 1200.</exception>
    public int? CustomPpi
    {
        get => _customPpi;
        init => _customPpi = CheckPpi(value);
    }

    /// <summary>Gets the quality of recompressed JPEG images, 1 to 100.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside 1 to 100.</exception>
    public int JpegQuality
    {
        get => _jpegQuality;
        init => _jpegQuality = CheckQuality(value);
    }

    /// <summary>Gets how far the resolution of an image must exceed the target before it is scaled down.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1 or not finite.</exception>
    public double ThresholdFactor
    {
        get => _thresholdFactor;
        init => _thresholdFactor = CheckFactor(value);
    }

    /// <summary>
    /// Gets a value indicating whether the content of an image decides its format (FR-IMG-137): an opaque photograph is encoded as JPEG and an opaque graphic, such as a screenshot, as
    /// PNG when that saves at least a tenth of the bytes, also when the image is not scaled. The default is <see langword="false"/>, which keeps the formats.
    /// </summary>
    public bool ContentAware { get; init; }

    /// <summary>Checks the options as a whole.</summary>
    /// <exception cref="ArgumentException"><see cref="Resolution"/> is <see cref="PictureResolution.Custom"/> and <see cref="CustomPpi"/> is <see langword="null"/>.</exception>
    public void Validate()
    {
        if (Resolution == PictureResolution.Custom && CustomPpi is null)
        {
            throw new ArgumentException("PictureCompressionOptions.CustomPpi must be set when Resolution is Custom.", nameof(CustomPpi));
        }
    }

    /// <summary>Gets the target in pixels per inch (FR-IMG-131).</summary>
    /// <param name="settings">The image settings of the presentation, for <see cref="PictureResolution.Document"/>.</param>
    /// <returns>The target.</returns>
    internal int GetTargetPpi(ImageSettings settings)
    {
        return Resolution switch
        {
            PictureResolution.Ppi330 => 330,
            PictureResolution.Ppi150 => 150,
            PictureResolution.Ppi96 => 96,
            PictureResolution.Ppi72 => 72,
            PictureResolution.Document => settings.DefaultTargetPpi is { } ppi and > 0 ? ppi : DefaultPpi,
            PictureResolution.Custom => CustomPpi ?? DefaultPpi,
            _ => DefaultPpi,
        };
    }

    /// <summary>Checks a JPEG quality.</summary>
    /// <param name="value">The quality.</param>
    /// <param name="name">The name of the member.</param>
    /// <returns>The quality.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside 1 to 100.</exception>
    internal static int CheckQuality(int value, [CallerArgumentExpression(nameof(value))] string? name = null)
    {
        return value is >= 1 and <= 100 ? value : throw new ArgumentOutOfRangeException(name, value, "The JPEG quality must lie between 1 and 100.");
    }

    private static PictureResolution CheckResolution(PictureResolution value, [CallerArgumentExpression(nameof(value))] string? name = null)
    {
        return Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(name, value, "The value is not a member of PictureResolution.");
    }

    private static int? CheckPpi(int? value, [CallerArgumentExpression(nameof(value))] string? name = null)
    {
        return value is null or (>= MinPpi and <= MaxPpi) ? value : throw new ArgumentOutOfRangeException(name, value, "The resolution must lie between 36 and 1200 pixels per inch.");
    }

    private static double CheckFactor(double value, [CallerArgumentExpression(nameof(value))] string? name = null)
    {
        return value >= 1.0 && double.IsFinite(value) ? value : throw new ArgumentOutOfRangeException(name, value, "The threshold factor must be a finite number of at least 1.");
    }
}
