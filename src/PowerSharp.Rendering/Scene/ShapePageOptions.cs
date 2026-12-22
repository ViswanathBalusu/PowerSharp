// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering;

/// <summary>How <see cref="RenderSession.BuildShapePage"/> builds the page of one shape (FR-SCN-387, FR-SCN-388).</summary>
/// <param name="Bounds">What the page shows.</param>
/// <param name="IncludeBackground">Whether the background of the slide is drawn behind the shape.</param>
/// <param name="ApplyRotation">
/// Whether the shape is turned as on the slide. Without it the rotation of the shape itself is left out; its flips, the groups around it and the rotations of the shapes in it
/// stay.
/// </param>
public sealed record ShapePageOptions(ShapeImageBounds Bounds = ShapeImageBounds.Appearance, bool IncludeBackground = false, bool ApplyRotation = true);
