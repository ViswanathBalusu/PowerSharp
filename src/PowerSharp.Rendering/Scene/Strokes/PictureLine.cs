// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Paths;
using PowerSharp.Pictures;

namespace PowerSharp.Rendering.Scene;

/// <summary>Where the line of a picture lies (FR-SCN-099).</summary>
/// <remarks>
/// Measured in PowerPoint: the line of a picture lies wholly outside of its geometry, whatever its alignment, and hides nothing of the image. That of
/// a shape with a picture fill is centered on the edge.
/// </remarks>
internal static class PictureLine
{
    /// <summary>Gets the center of the line for a path of the geometry of an element.</summary>
    internal static Path GetCenter(ElementContext element, Path path, StrokeStyle style)
    {
        return element.Shape is PictureFrame && !style.IsHairline && !path.IsEmpty && InsetStrokeEmitter.CanClip(path) && !ThreeDEmitter.HasBevel(element)
            ? CompoundLineExpander.Outset(path, style.Width / 2)
            : path;
    }
}
