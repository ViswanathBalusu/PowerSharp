// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Media;
using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Draws video and audio as their poster picture, and audio without a poster as the audio icon (FR-SCN-232, FR-SCN-233). Nothing of the media is
/// decoded.
/// </summary>
internal sealed class MediaPosterEmitter : IElementPart
{
    public void Emit(ElementContext element)
    {
        if (element.Shape is AudioFrame { Fill.Blip: { Image: null, Link: null } })
        {
            AudioIcon.Emit(element);
        }
        else if (element.Shape is PictureFrame)
        {
            element.Page.Components.Picture?.Emit(element);
        }
    }
}
