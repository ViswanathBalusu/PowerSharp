// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.Agents;

/// <summary>How an image of a slide is asked for (RR-AGT-003).</summary>
/// <param name="Width">The width of the box that the image has to fit into, in pixels.</param>
/// <param name="Height">The height of the box, in pixels.</param>
/// <param name="Format">The format.</param>
public sealed record SlideImageOptions(int Width, int Height, VisionImageFormat Format = VisionImageFormat.Png)
{
    /// <summary>The length of the longer edge of a thumbnail when nothing else is asked for, in pixels.</summary>
    public const int DefaultThumbnailEdge = 320;
}

/// <summary>An image of a slide, and what it shows.</summary>
/// <param name="Slide">The slide.</param>
/// <param name="Rev">The <see cref="SlideSummary.Rev"/> of the slide that the image shows.</param>
/// <param name="DeckVersion">The version of the deck.</param>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
/// <param name="Scale">How many pixels a point of the slide has.</param>
/// <param name="Format">The format.</param>
/// <param name="Data">The file.</param>
public sealed record SlideImage(ElementRef Slide, long Rev, long DeckVersion, int Width, int Height, float Scale, VisionImageFormat Format, ReadOnlyMemory<byte> Data)
{
    /// <summary>Gets the media type of <see cref="Data"/>.</summary>
    public string MediaType => Format == VisionImageFormat.Jpeg ? "image/jpeg" : "image/png";

    /// <summary>
    /// Gets the tag of the deck that the slide was drawn from, as <see cref="WorkspaceSummary.Etag"/> of the state has it, or <see langword="null"/> for a preview of a change. The
    /// part before the hyphen is another one each time the deck is loaded from the store. <see cref="Rev"/> begins again then, so only both together stand for one picture.
    /// </summary>
    public string? DeckEtag { get; init; }

    internal static SlideImage Of(VisionImage image, ElementRef slide, long rev, long deckVersion, string? deckEtag = null)
    {
        return new SlideImage(slide, rev, deckVersion, image.Width, image.Height, image.Scale, image.Format, image.Data) { DeckEtag = deckEtag };
    }
}
