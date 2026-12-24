// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp;

/// <summary>
/// Keeps the slide and custom-show targets of hyperlinks inside their presentation (spec 07 section 3.4, FR-DOM-024,
/// FR-DOM-225, FR-DOM-263, INV-DOM-7).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="OnSlideRemoved"/> runs for every slide that leaves the slide collection and <see cref="OnCustomShowRemoved"/> for
/// every custom show that leaves its collection. Each resets the links that jump to the removed node to <see cref="Hyperlink.None"/>
/// and reports one <c>PS0703</c> per link to the editing diagnostics of the presentation, with the reference of the container.
/// The links are found by looking at every shape and text run of the presentation's pages: no index is kept, so a link is never
/// out of date, and the scan costs one visit of each shape per removed slide.
/// </para>
/// <para>
/// <see cref="ThrowIfForeignTarget"/> is the other half of FR-DOM-225: a shape that carries a link to a node of another presentation
/// cannot be inserted into a presentation.
/// </para>
/// </remarks>
internal static class HyperlinkTargetTracker
{
    /// <summary>
    /// Resets the hyperlinks that jump to <paramref name="slide"/>, which was removed from <paramref name="presentation"/>
    /// (FR-DOM-024): each becomes <see cref="Hyperlink.None"/>, with one <c>PS0703</c>. The removed slide's own links are not
    /// looked at: it is no longer part of the presentation.
    /// </summary>
    /// <param name="presentation">The presentation the slide was removed from.</param>
    /// <param name="slide">The removed slide, now detached.</param>
    /// <returns>The uses that were reset, in the order of <see cref="HyperlinkQuery"/>, with the link they held before; empty when there was none.</returns>
    internal static IReadOnlyList<HyperlinkUse> OnSlideRemoved(Presentation presentation, Slide slide)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(slide);
        return slide.MayBeTarget ? ResetTargeting(presentation, slide) : [];
    }

    /// <summary>
    /// Resets the hyperlinks that start <paramref name="show"/>, which was removed from the custom shows of
    /// <paramref name="presentation"/> (FR-DOM-263): each becomes <see cref="Hyperlink.None"/>, with one <c>PS0703</c>.
    /// </summary>
    /// <param name="presentation">The presentation the show was removed from.</param>
    /// <param name="show">The removed show, now detached.</param>
    /// <returns>The number of links that were reset; 0 when there was none.</returns>
    internal static int OnCustomShowRemoved(Presentation presentation, CustomShow show)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(show);
        return ResetTargeting(presentation, show).Count;
    }

    /// <summary>
    /// Checks that the links of <paramref name="shape"/>, of the shapes below it and of their text jump only to slides and custom
    /// shows of <paramref name="presentation"/> (FR-DOM-225). The shape collections call it before they take a shape, so that a
    /// refused shape changes nothing.
    /// </summary>
    /// <param name="shape">The shape that is about to be inserted, with its subtree.</param>
    /// <param name="presentation">The presentation the shape is inserted into, or <see langword="null"/> when it is not part of one, which accepts every target.</param>
    /// <exception cref="ArgumentException">A link jumps to a node that does not belong to <paramref name="presentation"/>.</exception>
    internal static void ThrowIfForeignTarget(Shape shape, Presentation? presentation)
    {
        // Most shapes have no link and no text: skip the enumerators for them, because every shape that is attached passes here. An
        // auto shape or text box hosts a body, but most of them have none, and a shape without a body holds no run to look at.
        if (presentation is null
            || (shape is not (GroupShape or Table or ITextBodyOwner { TextBody: not null }) && shape.ClickAction is null && shape.HoverAction is null))
        {
            return;
        }

        if (shape is not (GroupShape or Table) && shape.ClickAction is null && shape.HoverAction is null
            && shape is ITextBodyOwner { TextBody: { } body } && !HyperlinkQuery.HasLink(body))
        {
            return;
        }

        foreach (HyperlinkUse use in HyperlinkQuery.OfSubtree(shape, null))
        {
            ModelNode? target = (ModelNode?)use.Value.TargetSlide ?? use.Value.CustomShowTarget;
            if (target is not null && !ReferenceEquals(target.Presentation, presentation) && !(target is Slide slide && presentation.IsBeingImported(slide)))
            {
                throw new ArgumentException(
                    "The link of " + use.Container.DiagnosticName + " jumps to " + target.DiagnosticName
                    + ", which does not belong to the presentation that the shape is inserted into. Link to a slide or custom show of the same presentation (FR-DOM-225).",
                    nameof(shape));
            }
        }
    }

    private static List<HyperlinkUse> ResetTargeting(Presentation presentation, ModelNode target)
    {
        // Find first and reset afterwards: the scan walks collections of the model while the resets change its nodes.
        var found = new List<HyperlinkUse>();
        foreach (HyperlinkUse use in HyperlinkQuery.OfPresentation(presentation, null))
        {
            if (ReferenceEquals((ModelNode?)use.Value.TargetSlide ?? use.Value.CustomShowTarget, target))
            {
                found.Add(use);
            }
        }

        DiagnosticsReporter? reporter = presentation.EditDiagnostics;
        foreach (HyperlinkUse use in found)
        {
            HyperlinkQuery.SetSlot(use.Container, use.Trigger, Hyperlink.None);
            if (reporter is not null)
            {
                string? elementRef = use.ContainerRef;
                reporter.Report(
                    DiagnosticDescriptors.HyperlinkTargetRemoved,
                    deduplicationKey: elementRef is null ? null : "hyperlinkTargetRemoved:" + use.Trigger + ":" + elementRef,
                    elementRef: elementRef);
            }
        }

        return found;
    }
}
