// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>Tells which shapes are figures and which are artifacts of a tagged page (FR-SCN-404, FR-SCN-405, FR-SCN-407).</summary>
internal static class FigureTagger
{
    /// <summary>
    /// Gets the kind of artifact that a shape is on its own: decorative shapes are layout, and the placeholders for the header, the footer, the date and the
    /// slide number are pagination.
    /// </summary>
    internal static ArtifactKind? GetArtifact(Shape shape)
    {
        return shape.IsDecorative ? ArtifactKind.Layout
            : shape.Placeholder is { Type: PlaceholderType.Header or PlaceholderType.Footer or PlaceholderType.DateTime or PlaceholderType.SlideNumber } ? ArtifactKind.Pagination
            : null;
    }

    /// <summary>Tells whether a shape describes itself.</summary>
    internal static bool HasDescription(Shape shape)
    {
        return !string.IsNullOrWhiteSpace(shape.AltText) || !string.IsNullOrWhiteSpace(shape.AltTextTitle);
    }

    /// <summary>
    /// Gets the figure of a shape. A description of white space counts as none, so that checkers find the figure; an empty alternate text would say that
    /// none is needed.
    /// </summary>
    internal static StructureTag GetTag(ElementContext element, StructureRole role = StructureRole.Figure)
    {
        Shape shape = element.Shape;
        string? alternate = SlideImageEmitter.IsSlideImage(element) && element.Page.Request.Slide is { } slide ? PageStructureTagger.Describe(slide) : OrNull(shape.AltText);
        return new StructureTag(role, alternateText: alternate, title: OrNull(shape.AltTextTitle), boundingBox: GetBounds(element), readingOrder: element.ReadingIndex);
    }

    // A shape that cannot be measured is drawn, or reported, by its part.
    private static RectangleF? GetBounds(ElementContext element)
    {
        try
        {
            return element.Bounds.Visual is { IsFinite: true } bounds ? bounds : null;
        }
        catch (Exception exception) when (element.Page.IsDrawingFailure(exception))
        {
            return null;
        }
    }

    private static string? OrNull(string? text)
    {
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }
}
