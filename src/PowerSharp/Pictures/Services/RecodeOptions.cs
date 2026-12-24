// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Pictures;

/// <summary>
/// How <see cref="IImageProcessingService"/> encodes an image that it changed (spec 14 section 6.5.3, FR-IMG-135): the format is kept, JPEG at <paramref name="JpegQuality"/> and PNG without loss,
/// and an image whose alpha is not opaque never becomes JPEG.
/// </summary>
/// <param name="JpegQuality">The quality of JPEG results, 1 to 100; the default is 90.</param>
/// <param name="ConvertUncompressedToPng"><see langword="true"/> (the default) to encode the result of a BMP or an uncompressed TIFF image as PNG.</param>
/// <exception cref="ArgumentOutOfRangeException"><paramref name="JpegQuality"/> is outside 1 to 100.</exception>
public sealed record RecodeOptions(int JpegQuality = 90, bool ConvertUncompressedToPng = true)
{
    private readonly int _jpegQuality = PictureCompressionOptions.CheckQuality(JpegQuality);

    /// <summary>Gets the quality of JPEG results, 1 to 100.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside 1 to 100.</exception>
    public int JpegQuality
    {
        get => _jpegQuality;
        init => _jpegQuality = PictureCompressionOptions.CheckQuality(value);
    }

    /// <summary>
    /// Gets a value indicating whether an opaque photograph becomes JPEG and an opaque graphic PNG when that takes at least a tenth less bytes than the format of the image (spec 14
    /// section 6.5.4, FR-IMG-137). The default is <see langword="false"/>.
    /// </summary>
    public bool ContentAware { get; init; }
}
