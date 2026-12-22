// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Raster;

namespace PowerSharp.Rendering;

/// <summary>How much of the slide a picture of one shape shows (FR-SCN-380, FR-SCN-381, FR-SCN-388).</summary>
public enum ShapeImageBounds
{
    /// <summary>The whole slide, with the shape at its position.</summary>
    Slide = 0,

    /// <summary>The bounds of the outline of the shape after its rotation. The line around it can reach beyond them.</summary>
    Shape = 1,

    /// <summary>The bounds of the shape with its line, arrowheads and effects. Text that overflows the shape does not count.</summary>
    Appearance = 2,

    /// <summary>The bounds of the frame of the shape, its position and size in the file, after its rotation. What the shape draws outside of them is cut off.</summary>
    Frame = 3,
}

/// <summary>How <c>Shape.RenderToImage</c> draws a shape.</summary>
/// <param name="Bounds">What the image shows.</param>
/// <param name="IncludeBackground">Whether the background of the slide is drawn behind the shape. Without it the image is transparent.</param>
/// <param name="Raster">The size, colors and backend of the image, or <see langword="null"/> for the defaults: 96 dots per inch.</param>
public sealed record ShapeImageOptions(ShapeImageBounds Bounds = ShapeImageBounds.Shape, bool IncludeBackground = false, RasterOptions? Raster = null);
