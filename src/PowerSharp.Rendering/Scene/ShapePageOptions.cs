// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering;

/// <summary>How <see cref="RenderSession.BuildShapePage"/> builds the page of one shape (FR-SCN-387, FR-SCN-388).</summary>
/// <param name="Bounds">What the page shows.</param>
/// <param name="IncludeBackground">Whether the background of the slide is drawn behind the shape.</param>
/// <param name="ApplyRotation">
/// Whether the shape is turned as on the slide. Without it the rotation of the shape itself is left out; its flips, the groups around it and the rotations of the shapes in it
/// stay.
/// </param>
public sealed record ShapePageOptions(ShapeImageBounds Bounds = ShapeImageBounds.Appearance, bool IncludeBackground = false, bool ApplyRotation = true)
{
    /// <summary>Gets the rectangle in the space of the shape's own frame, in points, that the page shows; the shape is then drawn without its place, rotation and flips and those of its groups. <see langword="null"/> goes by the other options.</summary>
    internal RectangleF? OwnArea { get; init; }
}
