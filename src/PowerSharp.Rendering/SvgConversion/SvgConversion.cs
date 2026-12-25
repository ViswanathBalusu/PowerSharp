// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.SvgConversion;

/// <summary>How <see cref="SvgConversion.ToShapes"/> converts an SVG image.</summary>
public sealed record SvgToShapesOptions
{
    /// <summary>Gets the pixels per pixel of 96 DPI of the pictures made of content that shapes cannot express, 0.5 to 8.</summary>
    public double RasterScale { get; init; } = 2;

    /// <summary>Gets a value that tells whether text becomes outlines instead of text boxes.</summary>
    public bool TextAsShapes { get; init; }

    /// <summary>Gets the fonts of the text, or <see langword="null"/> for those of the system.</summary>
    public IFontProvider? Fonts { get; init; }
}

/// <summary>Converts SVG images to editable shapes (spec 14 section 6.10, FR-IMG-570, FR-IMG-571).</summary>
public static class SvgConversion
{
    /// <summary>
    /// Adds a group of shapes that looks like the image: custom geometry with solid and gradient fills and outlines, nested groups, text boxes or
    /// outlined text, and pictures of the content that shapes cannot express.
    /// </summary>
    /// <remarks>
    /// A line of text is one text box with a run for each style. Shapes in a translucent group take its opacity one by one when they do not cover each
    /// other; else the group becomes a picture. The <c>image</c> elements of the SVG are not drawn, as in <see cref="PowerSharp.Imaging.Svg.SvgDocument.Interpret"/>.
    /// </remarks>
    /// <param name="svg">The image. Its external references are not loaded.</param>
    /// <param name="shapes">The shapes of a page or a group of a presentation; the group is added to them.</param>
    /// <param name="bounds">Where the viewport of the image lies.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">The token that cancels the conversion.</param>
    /// <returns>The new group.</returns>
    public static GroupShape ToShapes(SvgImage svg, ShapeCollection shapes, Rect2D bounds, SvgToShapesOptions? options = null, CancellationToken cancellationToken = default)
    {
        return SvgToShapes.Convert(svg, shapes, bounds, options ?? new SvgToShapesOptions(), cancellationToken);
    }
}
