// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp;

/// <summary>
/// The content that the embedder resolved for one link and hands to the model area that owns the link: the blob that holds the bytes
/// in the blob store of the presentation, and what the resolver declared about them (spec 05 FR-DIA-243).
/// </summary>
/// <param name="Blob">The blob of the presentation's blob store that holds the content.</param>
/// <param name="Length">The length of the content in bytes.</param>
/// <param name="MediaType">The media type that the resolver declared, or <see langword="null"/> when it declared none.</param>
internal readonly record struct EmbeddedResourceContent(BlobId Blob, long Length, string? MediaType);

/// <summary>
/// An <see cref="IExternalResourceSource"/> whose model area can also turn a link into embedded content: the second half of
/// <c>LinkedResourceSavePolicy.EmbedResolved</c> (spec 05 section 3.5, FR-DIA-243). <see cref="LinkedResourceEmbedder"/> lists the
/// links of the source, resolves the content, and asks the source to switch each link it owns; a source that cannot embed implements
/// <see cref="IExternalResourceSource"/> only, and its links stay as they are.
/// </summary>
/// <remarks>
/// The source of the model implements it for pictures with linked images (chapter 14) and media with linked audio and
/// video (chapter 15). The embedder only offers images and media (<c>Image</c>, <c>SvgImage</c>, <c>Audio</c>, <c>Video</c>); linked OLE
/// objects and external chart workbooks are never offered.
/// </remarks>
internal interface IEmbeddableResourceSource : IExternalResourceSource
{
    /// <summary>
    /// Switches the link that <paramref name="item"/> describes from external to embedded content: the element keeps the content of
    /// <paramref name="content"/> as a part of the package that is written, the external relationship goes away, and the element's
    /// state (what <see cref="Presentation.GetExternalResources"/> lists) no longer names the target.
    /// </summary>
    /// <param name="presentation">The presentation that is being saved.</param>
    /// <param name="item">The link, as <see cref="IExternalResourceSource.GetExternalResources"/> listed it.</param>
    /// <param name="content">The resolved content, in the blob store of <paramref name="presentation"/>.</param>
    /// <returns>
    /// <see langword="true"/> when the link now holds embedded content; <see langword="false"/> when the area declines (the element
    /// is gone, the content is not a picture or media file it can hold), in which case the link stays and the area reports why
    /// itself, as it knows the reason.
    /// </returns>
    bool TryEmbed(Presentation presentation, ExternalResourceInfo item, EmbeddedResourceContent content);

    /// <summary>Gets what embeds the links of one save, in place of a <see cref="TryEmbed"/> for each: a source that has to search for the owner of a link searches once.</summary>
    /// <param name="presentation">The presentation that is being saved.</param>
    /// <returns>A function with the meaning of <see cref="TryEmbed"/>.</returns>
    Func<ExternalResourceInfo, EmbeddedResourceContent, bool> BeginEmbedding(Presentation presentation)
    {
        return (item, content) => TryEmbed(presentation, item, content);
    }
}
