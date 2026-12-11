// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs;

/// <summary>
/// The encoder of one image format (spec 14 section 4.10, FR-IMG-190, FR-IMG-196). Encoders are stateless, write forward only to a
/// stream that need not seek, and produce the same bytes for the same pixels and options on every runtime identifier.
/// </summary>
internal interface IImageEncoder
{
    /// <summary>Gets the format that the encoder writes.</summary>
    ImageFormat Format { get; }

    /// <summary>Encodes an image.</summary>
    /// <param name="image">The image to write.</param>
    /// <param name="output">The stream to write to; the encoder does not close it.</param>
    /// <param name="options">The options of the format; <see cref="EncoderOptions.Format"/> is <see cref="Format"/>.</param>
    /// <param name="cancellationToken">The token that cancels the encode.</param>
    /// <exception cref="OperationCanceledException">The caller cancelled the encode.</exception>
    void Encode(RasterImage image, Stream output, EncoderOptions options, CancellationToken cancellationToken);
}
