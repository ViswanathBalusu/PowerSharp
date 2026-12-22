// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;

namespace PowerSharp.Pictures.Compression;

/// <summary>
/// A service that cuts and scales an image in one step, so that a lossy format is encoded once. The service of <c>PowerSharp.Rendering</c> implements it; with another
/// service a cropped picture is not scaled.
/// </summary>
internal interface ICroppingDownsampler
{
    /// <summary>Cuts a region out of an image, scales it down and encodes it.</summary>
    /// <param name="image">The image.</param>
    /// <param name="visible">The region in pixels of the image.</param>
    /// <param name="pixelWidth">The width of the result.</param>
    /// <param name="pixelHeight">The height of the result.</param>
    /// <param name="options">How the result is encoded.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The encoded result.</returns>
    ReadOnlyMemory<byte> CropAndDownsample(PresentationImage image, ImagePixelRect visible, int pixelWidth, int pixelHeight, RecodeOptions options, CancellationToken cancellationToken);
}
