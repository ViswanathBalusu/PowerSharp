// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Media;

public abstract partial class MediaFrame
{
    /// <summary>
    /// Gets a value indicating whether the frame has no poster or icon of its own, so that the placeholder of the library is what renders (FR-MED-082): the frame shows no image, or the one that was
    /// put in for a video without a poster or a sound without an icon.
    /// </summary>
    /// <remarks>Maps to <c>p:pic/p:blipFill</c> (ECMA-376 Part 1, PresentationML).</remarks>
    public bool RendersPlaceholder => Image is not { } image || image.Id == ShapeCollection.PlaceholderBlob(MediaKind);

    /// <summary>Gives the frame a poster (video) or icon (sound). The library takes no frame out of a video, so the image comes from the caller (FR-MED-083).</summary>
    /// <param name="image">An image of the presentation of the frame.</param>
    /// <exception cref="ArgumentException">The image is not one of the presentation.</exception>
    /// <remarks>Maps to <c>p:pic/p:blipFill</c> (ECMA-376 Part 1, PresentationML).</remarks>
    public void SetPoster(ImageReference image)
    {
        if (image.IsDefault || (Presentation ?? (Tree?.Parent as SlideBase)?.HomePresentation) is not { } presentation || presentation.Images.FindForUse(image) is null)
        {
            throw new ArgumentException("The picture is not an image of the presentation. Add it to Presentation.Images first.", nameof(image));
        }

        Fill = new PictureFill(new Blip { Image = image }, mode: new StretchMode(RelativeRect.None));
    }
}
