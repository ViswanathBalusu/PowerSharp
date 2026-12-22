// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Imaging.Processing.Quantization;

namespace PowerSharp.Imaging;

/// <summary>Image processing over <see cref="RasterImage"/> (spec 14 section 3.5).</summary>
public static partial class ImageProcessor
{
    /// <summary>Reduces an image to a palette of at most 256 colours (spec 14 FR-IMG-590..593).</summary>
    /// <param name="source">The image; it is not changed. Its format is not an indexed one.</param>
    /// <param name="options">The quantizer, the palette, the dithering and the alpha threshold.</param>
    /// <param name="cancellationToken">The token that stops the work, checked once per row.</param>
    /// <returns>The indexed image; the caller disposes it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A palette is given to the Wu quantizer.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="source"/> was disposed.</exception>
    public static IndexedImage Quantize(RasterImage source, QuantizeOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        ObjectDisposedException.ThrowIf(source.IsDisposed, source);
        if (options.Quantizer == QuantizerKind.Fixed)
        {
            return FixedPalette.Quantize(source, options.Palette, options.AlphaThreshold, options.Dither, null, cancellationToken);
        }

        if (options.Palette is not null)
        {
            throw new ArgumentException("A palette goes with QuantizerKind.Fixed; the Wu quantizer builds its own.", nameof(options));
        }

        return WuQuantizer.Quantize(source, options.MaxColors, options.AlphaThreshold, null, options.Dither, cancellationToken);
    }
}
