// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Imaging.Codecs.Jpeg;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Imaging;

/// <summary>
/// The options of <see cref="RasterImage.Decode(System.ReadOnlySpan{byte}, DecodeOptions?, System.Threading.CancellationToken)"/> (spec 14
/// section 3.5, FR-IMG-191, IR-IMG-005). A value that is out of range is rejected when it is set, so an instance is always valid.
/// </summary>
/// <remarks>
/// Decoders read the metadata of a file without applying it unless an option asks for it (FR-IMG-194): <see cref="ApplyOrientation"/>
/// and <see cref="Color"/> are the switches.
/// </remarks>
public sealed record DecodeOptions
{
    private readonly int _frameIndex;
    private readonly Size2I? _targetSize;
    private readonly ColorConversion _color = ColorConversion.ToSrgb;
    private readonly HdrToneMapping _toneMapping = HdrToneMapping.Bt2390;
    private readonly PixelFormat? _preferredFormat;
    private readonly ImageLimits _limits = ImageLimits.Default;

    /// <summary>
    /// Gets the frame to decode: the GIF frame, the TIFF page or the ICO entry, counted from 0; −1 chooses the best one (the largest
    /// icon entry; frame 0 for the other formats). The default is 0.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is below −1.</exception>
    public int FrameIndex
    {
        get => _frameIndex;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, -1);
            _frameIndex = value;
        }
    }

    /// <summary>
    /// Gets a hint for the size that the caller will draw the image at: JPEG decoders may scale in the DCT domain, and icon decoders
    /// choose the entry. The decoded image is at least this large when the source is. <see langword="null"/> (the default) means the
    /// full size.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The width or the height is zero or negative.</exception>
    public Size2I? TargetSize
    {
        get => _targetSize;
        init
        {
            if (value is { } size && size.IsEmpty)
            {
                throw new ArgumentOutOfRangeException(nameof(TargetSize), size, "The target size must have a positive width and height.");
            }

            _targetSize = value;
        }
    }

    /// <summary>Gets a value that tells whether the EXIF or TIFF orientation is applied to the pixels. The default is <see langword="false"/>.</summary>
    public bool ApplyOrientation { get; init; }

    /// <summary>Gets what happens to the colour space of the pixels. The default is <see cref="ColorConversion.ToSrgb"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a defined <see cref="ColorConversion"/>.</exception>
    public ColorConversion Color
    {
        get => _color;
        init
        {
            RequireDefined(value, nameof(Color));
            _color = value;
        }
    }

    /// <summary>Gets a value that tells whether a PNG <c>gAMA</c> chunk is applied. The default is <see langword="true"/>.</summary>
    public bool ApplyPngGamma { get; init; } = true;

    /// <summary>Gets how HDR sources are mapped to SDR sRGB. The default is <see cref="HdrToneMapping.Bt2390"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a defined <see cref="HdrToneMapping"/>.</exception>
    public HdrToneMapping ToneMapping
    {
        get => _toneMapping;
        init
        {
            RequireDefined(value, nameof(ToneMapping));
            _toneMapping = value;
        }
    }

    /// <summary>
    /// Gets the pixel format to produce instead of the one nearest the source (FR-IMG-192); <see langword="null"/> (the default) keeps
    /// the nearest one.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a defined <see cref="PixelFormat"/>.</exception>
    public PixelFormat? PreferredFormat
    {
        get => _preferredFormat;
        init
        {
            if (value is { } format)
            {
                RequireDefined(format, nameof(PreferredFormat));
            }

            _preferredFormat = value;
        }
    }

    /// <summary>Gets the limits that a decode enforces before it allocates. The default is <see cref="ImageLimits.Default"/>.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public ImageLimits Limits
    {
        get => _limits;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _limits = value;
        }
    }

    /// <summary>Gets the sink that receives the diagnostics of a decode (PS14xx and the limit diagnostics), or <see langword="null"/> to discard them.</summary>
    public IDiagnosticsSink? Diagnostics { get; init; }

    /// <summary>
    /// Gets the request for the samples of the PDF <c>DCTDecode</c> filter (spec 31 FR-IMP-067), or <see langword="null"/> (the default) for pixels.
    /// Only the JPEG decoder reads it.
    /// </summary>
    internal JpegSampleRequest? JpegSamples { get; init; }

    private static void RequireDefined<TEnum>(TEnum value, string name)
        where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            throw new ArgumentOutOfRangeException(name, value, "The value is not a defined member of its enumeration.");
        }
    }
}
