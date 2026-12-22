// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.Threading;

namespace PowerSharp.Pictures;

/// <summary>
/// Encodes an image anew when it is inserted (spec 14 FR-IMG-383 and section 6.4.9). The document core only defines the contract;
/// <c>PowerSharp.Rendering</c> implements it and supplies it as <c>LayoutServices.ImageTranscoder</c>.
/// </summary>
/// <remarks>Both methods give <see langword="null"/> when the data cannot be decoded, and then the caller keeps the original bytes.</remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public interface IImageTranscoder
{
    /// <summary>Encodes an image of a format that PowerPoint may not display as PNG (alpha or lossless source) or JPEG (opaque lossy source).</summary>
    /// <param name="data">The encoded image.</param>
    /// <param name="cancellationToken">The token that cancels the work.</param>
    /// <returns>The PNG or JPEG image, or <see langword="null"/> when there is no decoder for the data.</returns>
    ReadOnlyMemory<byte>? Transcode(ReadOnlyMemory<byte> data, CancellationToken cancellationToken);

    /// <summary>Turns the pixels of an image as its orientation asks and encodes them in the same format without an orientation.</summary>
    /// <param name="data">The encoded image.</param>
    /// <param name="cancellationToken">The token that cancels the work.</param>
    /// <returns>The upright image, or <see langword="null"/> when the data cannot be decoded.</returns>
    ReadOnlyMemory<byte>? Reorient(ReadOnlyMemory<byte> data, CancellationToken cancellationToken);
}
