// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp;

/// <summary>
/// The slides that are based on each layout (spec 07 FR-DOM-048), kept on the layouts as slides are added, removed and rebound, so that <see cref="SlideLayout.DependentSlides"/> and
/// <see cref="SlideMaster.DependentSlides"/> never scan the slides of the presentation.
/// </summary>
/// <remarks>
/// A layout keeps candidates, and reading takes those that are still attached and still bound to it. That makes the undo of a journal safe: it writes the layout of a slide back without
/// calling its setter, so a rebind leaves the slide among the candidates of the old layout. Removing a slide takes it out of the candidates of its current layout, and undoing the removal
/// attaches it again, which adds it back.
/// </remarks>
internal static class DependentsIndex
{
    /// <summary>Records a slide that is attached and bound to a layout.</summary>
    internal static void Add(Slide slide, SlideLayout? layout)
    {
        if (layout is not null)
        {
            _ = (layout.DependentCandidates ??= new HashSet<Slide>(ReferenceEqualityComparer.Instance)).Add(slide);
        }
    }

    /// <summary>Forgets a slide that left the presentation.</summary>
    internal static void Remove(Slide slide)
    {
        _ = slide.Layout?.DependentCandidates?.Remove(slide);
    }

    /// <summary>Returns the attached slides of a layout, in the order of their IDs.</summary>
    internal static IReadOnlyList<Slide> Of(SlideLayout layout)
    {
        var slides = new List<Slide>();
        Collect(layout, slides);
        return Sort(slides);
    }

    /// <summary>Returns the attached slides of the layouts of a master, in the order of their IDs.</summary>
    internal static IReadOnlyList<Slide> Of(SlideMaster master)
    {
        var slides = new List<Slide>();
        foreach (SlideLayout layout in master.Layouts)
        {
            Collect(layout, slides);
        }

        return Sort(slides);
    }

    private static void Collect(SlideLayout layout, List<Slide> slides)
    {
        if (layout.DependentCandidates is not { } candidates)
        {
            return;
        }

        foreach (Slide slide in candidates)
        {
            if (slide.Positions is not null && ReferenceEquals(slide.Layout, layout))
            {
                slides.Add(slide);
            }
        }
    }

    private static System.Collections.ObjectModel.ReadOnlyCollection<Slide> Sort(List<Slide> slides)
    {
        slides.Sort(static (a, b) => a.Id.CompareTo(b.Id));
        return slides.AsReadOnly();
    }
}
