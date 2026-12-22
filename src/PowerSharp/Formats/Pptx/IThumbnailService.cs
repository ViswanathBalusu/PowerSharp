// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// The service that renders the slide thumbnail a PPTX save stores as <c>docProps/thumbnail.jpeg</c> (spec 01 section 3.2, spec 21 IR-PPTX-005, IR-ARC-008).
/// </summary>
/// <remarks>
/// The rendering package implements it, and a caller supplies it through <c>SaveOptions.Layout.Thumbnail</c>. It is optional: without it the writer keeps the thumbnail it
/// already has. <see cref="PptxSaveOptions.Thumbnail"/> says when it is called.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public interface IThumbnailService
{
    /// <summary>Renders a slide as a small picture.</summary>
    /// <param name="slide">The slide: the first one of the save that is not hidden. The service does not change it or its presentation.</param>
    /// <param name="request">The size and the quality.</param>
    /// <param name="cancellationToken">A token that cancels the rendering.</param>
    /// <returns>
    /// A task that completes with a baseline JPEG in sRGB without metadata (FR-PPTX-211). A result that is not a JPEG is rejected with <c>PS2122</c>, and the save keeps the thumbnail it has.
    /// </returns>
    ValueTask<ReadOnlyMemory<byte>> RenderThumbnailAsync(Slide slide, ThumbnailRequest request, CancellationToken cancellationToken);
}

/// <summary>What a save asks of the <see cref="IThumbnailService"/>.</summary>
/// <param name="MaxLongEdge">The most pixels that the longer edge of the picture has.</param>
/// <param name="JpegQuality">The quality of the JPEG, from 1 to 100.</param>
public sealed record ThumbnailRequest(int MaxLongEdge = 256, int JpegQuality = 85);
