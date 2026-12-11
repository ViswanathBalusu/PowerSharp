// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging;

public sealed partial class RasterImage
{
    /// <summary>
    /// Gets the whole pixel buffer: <see cref="Height"/> rows of <see cref="Stride"/> bytes, the padding at the end of each row
    /// included. Code of this assembly that moves pixels between rows (geometry, resampling) uses it instead of one
    /// <see cref="GetRowSpan"/> call per pixel.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The image was disposed.</exception>
    internal Span<byte> GetBufferSpan()
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        return _pixels.Span;
    }
}
