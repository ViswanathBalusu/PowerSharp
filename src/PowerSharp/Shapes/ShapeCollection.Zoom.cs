

using System;
using System.Collections.Generic;
using PowerSharp.Objects;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes;

/// <content>The factories of zoom frames (spec 15 sections 3.2 and 4.11, IR-MED-003).</content>
public sealed partial class ShapeCollection
{
#pragma warning disable RS0026

    /// <summary>Adds a zoom to a slide in front of the other shapes.</summary>
    /// <param name="target">The slide to zoom to.</param>
    /// <param name="bounds">The frame, in the coordinates of this collection.</param>
    /// <returns>The zoom.</returns>
    /// <exception cref="ArgumentException">The slide is of another presentation.</exception>
    public SlideZoomFrame AddSlideZoom(Slide target, Rect2D bounds)
    {
        ArgumentNullException.ThrowIfNull(target);
        ThrowIfForeignTarget(target.HomePresentation, nameof(target));
        var zoom = new SlideZoomFrame(target) { DeclaredTransform = CreateFrame(bounds, null, null, nameof(bounds)) };
        return InsertNew(Count, zoom, "Slide Zoom");
    }

    /// <summary>Adds a zoom to a section in front of the other shapes.</summary>
    /// <param name="target">The section to zoom to.</param>
    /// <param name="bounds">The frame, in the coordinates of this collection.</param>
    /// <returns>The zoom.</returns>
    /// <exception cref="ArgumentException">The section is of another presentation.</exception>
    public SectionZoomFrame AddSectionZoom(Section target, Rect2D bounds)
    {
        ArgumentNullException.ThrowIfNull(target);
        ThrowIfForeignTarget(target.HomePresentation, nameof(target));
        var zoom = new SectionZoomFrame(target) { DeclaredTransform = CreateFrame(bounds, null, null, nameof(bounds)) };
        return InsertNew(Count, zoom, "Section Zoom");
    }

    /// <summary>Adds a summary zoom with one item per section in front of the other shapes.</summary>
    /// <param name="sections">The sections, in order; at least one and at most 1,000, each once.</param>
    /// <param name="bounds">The frame, in the coordinates of this collection.</param>
    /// <returns>The zoom.</returns>
    /// <exception cref="ArgumentException">There is no section or more than 1,000, one is listed twice, or one is of another presentation.</exception>
    public SummaryZoomFrame AddSummaryZoom(IReadOnlyList<Section> sections, Rect2D bounds)
    {
        ArgumentNullException.ThrowIfNull(sections);
        if (sections.Count == 0)
        {
            throw new ArgumentException("A summary zoom needs at least one section.", nameof(sections));
        }

        if (sections.Count > global::PowerSharp.Media.MediaLimits.MaxSummaryZoomItems)
        {
            throw new ArgumentException("A summary zoom has at most 1,000 items.", nameof(sections));
        }

        var zoom = new SummaryZoomFrame { DeclaredTransform = CreateFrame(bounds, null, null, nameof(bounds)) };
        foreach (Section section in sections)
        {
            ArgumentNullException.ThrowIfNull(section, nameof(sections));
            ThrowIfForeignTarget(section.HomePresentation, nameof(sections));
            _ = zoom.AddItem(section);
        }

        return InsertNew(Count, zoom, "Summary Zoom");
    }

#pragma warning restore RS0026

    private void ThrowIfForeignTarget(Presentation? home, string paramName)
    {
        if (FindPresentation() is { } presentation && !ReferenceEquals(home, presentation))
        {
            throw new ArgumentException("The target is not in the presentation of the shapes.", paramName);
        }
    }
}
