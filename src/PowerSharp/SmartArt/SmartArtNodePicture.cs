// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Pictures;

namespace PowerSharp.SmartArt;

/// <summary>The picture that a picture layout shows for a node (spec 18 section 3.4, FR-SMA-030).</summary>
public sealed class SmartArtNodePicture
{
    internal SmartArtNodePicture(SmartArtPoint point, PictureFill fill)
    {
        PresentationName = point.PropertySet?.PresentationName;
        Fill = fill;
    }

    /// <summary>Gets the name of the layout node that shows the picture (<c>presName</c>), or <see langword="null"/> when the file has none.</summary>
    public string? PresentationName { get; }

    /// <summary>Gets the picture fill, with the crop and the effects of the picture.</summary>
    public PictureFill Fill { get; }

    /// <summary>Gets the image, or <see langword="null"/> when the picture is linked or its image is missing.</summary>
    public ImageReference? Image => Fill.Blip.Image;
}
