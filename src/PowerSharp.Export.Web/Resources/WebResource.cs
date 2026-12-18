// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Export.Web;

/// <summary>
/// A file that a web page refers to (spec 30 sections 3.1 and 3.3): what <c>HtmlResourcePolicy</c> decides about and what <c>ResourceUrl</c> maps to a URL. A
/// resource is identified within one export by its <see cref="Id"/>; two uses of the same content are one resource (FR-WEB-014).
/// </summary>
/// <param name="Id">The sequential number of the resource within the export, from 1, in the order in which the resources were first used (FR-WEB-111).</param>
/// <param name="Kind">What the resource is.</param>
/// <param name="MediaType">The media type of the content, lowercase and without parameters, for example <c>image/png</c>.</param>
/// <param name="SuggestedPath">The deterministic relative path of the file below the export root, with forward slashes (FR-WEB-013).</param>
/// <param name="SemanticName">The name of the picture or shape, the font family or the media, or <see langword="null"/> when the document has none (FR-WEB-111).</param>
/// <param name="Content">The identity (SHA-256) of the content, or <see langword="null"/> when the content is not available.</param>
/// <param name="Source">The element of the deck that the resource came from, or <see langword="null"/> when it came from no element.</param>
public sealed record WebResource(
    int Id,
    WebResourceKind Kind,
    string MediaType,
    string SuggestedPath,
    string? SemanticName,
    BlobId? Content,
    ElementRef? Source);

/// <summary>The kinds of resource of a web export (spec 30 section 3.3).</summary>
public enum WebResourceKind
{
    /// <summary>The vector image of a slide: <c>slides/slide-&lt;n&gt;.svg</c>.</summary>
    SlideSvg,

    /// <summary>The bitmap image of a slide: <c>slides/slide-&lt;n&gt;.png</c> or another raster extension.</summary>
    SlideImage,

    /// <summary>A picture of the deck: <c>images/&lt;sha256-12&gt;.&lt;ext&gt;</c>.</summary>
    Picture,

    /// <summary>A font file: <c>fonts/&lt;family-hash&gt;.&lt;ext&gt;</c>.</summary>
    Font,

    /// <summary>A video: <c>media/&lt;sha256-12&gt;.&lt;ext&gt;</c>.</summary>
    Video,

    /// <summary>An audio file: <c>media/&lt;sha256-12&gt;.&lt;ext&gt;</c>.</summary>
    Audio,

    /// <summary>A caption track: <c>captions/&lt;sha256-12&gt;.vtt</c>.</summary>
    CaptionTrack,

    /// <summary>The poster picture of a video: <c>images/&lt;sha256-12&gt;.&lt;ext&gt;</c>.</summary>
    Poster,

    /// <summary>The PowerSharp stylesheet: <c>assets/powersharp-&lt;version&gt;.css</c>.</summary>
    Stylesheet,

    /// <summary>The PowerSharp player script: <c>assets/powersharp-&lt;version&gt;.js</c>.</summary>
    Script,
}
