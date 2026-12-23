// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.Objects;

/// <summary>
/// Follows the targets of the zooms of a presentation (spec 15 section 4.11, FR-MED-164, FR-MED-165). A zoom holds its target as an object, never as a position, so moving slides and sections, or
/// slides between sections, changes no zoom. A zoom whose target leaves the presentation keeps it and its stored image, is stale until the target comes back (by undo) or another one is set, and is
/// reported once as PS1508 to the editing diagnostics.
/// </summary>
internal static class ZoomTargetTracker
{
    /// <summary>Returns whether a target is missing: it is not part of the presentation that it was made for.</summary>
    /// <param name="target">The slide or section.</param>
    /// <returns><see langword="true"/> when the target was removed.</returns>
    internal static bool IsMissing(ModelNode target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target.Presentation is null;
    }

    /// <summary>Reports the zooms of a presentation that lead to a slide or section that is being removed or was removed.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="target">The slide or section.</param>
    /// <returns>The number of zooms and summary-zoom items that lead to it. A zoom on a removed slide does not count.</returns>
    internal static int OnTargetRemoved(Presentation presentation, ModelNode target)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(target);
        if (target is Slide { MayBeTarget: false } or Section { MayBeTarget: false })
        {
            return 0;
        }

        int count = 0;
        foreach (Slide slide in presentation.Slides)
        {
            foreach (Shape shape in slide.Shapes.Descendants())
            {
                foreach (ModelNode zoomTarget in TargetsOf(shape))
                {
                    if (ReferenceEquals(zoomTarget, target))
                    {
                        count++;
                        Report(presentation, slide, shape, target);
                    }
                }
            }
        }

        return count;
    }

    private static IEnumerable<ModelNode> TargetsOf(Shape shape)
    {
        switch (shape)
        {
            case SlideZoomFrame slide:
                yield return slide.Target;
                break;
            case SectionZoomFrame section:
                yield return section.Target;
                break;
            case SummaryZoomFrame summary:
                foreach (SummaryZoomItem item in summary.Items)
                {
                    yield return item.Target;
                }

                break;
            default:
                break;
        }
    }

    private static void Report(Presentation presentation, Slide slide, Shape shape, ModelNode target)
    {
        string key = string.Create(CultureInfo.InvariantCulture, $"zoomTargetMissing:{slide.Id}:{shape.Id}:{target.DiagnosticName}");
        presentation.EditDiagnostics?.Report(DiagnosticDescriptors.ZoomTargetMissing, deduplicationKey: key, elementRef: HyperlinkQuery.FormatRef(shape));
    }
}
