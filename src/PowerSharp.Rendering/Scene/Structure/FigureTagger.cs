// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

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
        string? title = OrNull(shape.AltTextTitle);
        if (shape is ChartFrame frame && ChartTagging.NeedsAltText(frame, element.Page.Options.Charts))
        {
            (alternate, title) = Describe(element, frame, title);
        }

        // A diagram without a description of its own gets the one of its summary (D-045).
        if (alternate is null && shape is SmartArtFrame diagram)
        {
            alternate = Candidate(diagram);
        }

        return new StructureTag(role, alternateText: alternate, title: title, boundingBox: GetBounds(element), readingOrder: element.ReadingIndex);
    }

    // A damaged chart is drawn, or reported, by its part.
    private static (string? AltText, string? Title) Describe(ElementContext element, ChartFrame frame, string? title)
    {
        try
        {
            return (OrNull(frame.Chart.CreateSummary().AltText), title ?? OrNull(frame.Chart.GetEffectiveTitle()));
        }
        catch (Exception exception) when (element.Page.IsDrawingFailure(exception))
        {
            return (null, title);
        }
    }

    /// <summary>Gets the alternative text that the nodes of a diagram give, or <see langword="null"/> when it shows none.</summary>
    internal static string? Candidate(SmartArtFrame frame)
    {
        SmartArtAccessibleSummary summary = frame.Diagram.GetAccessibleSummary();
        return summary.VisibleNodeCount > 0 ? summary.AltTextCandidate : null;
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
