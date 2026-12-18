// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Formats.Pptx;

/// <summary>A section of a saved slide subset: the section of the presentation and the slides of it that the save writes.</summary>
/// <param name="Section">The section of the presentation; its name and ID are those that the save writes.</param>
/// <param name="Slides">The selected slides of the section in slide order; empty only for a section that was empty in the presentation.</param>
internal readonly record struct PlannedSection(Section Section, ImmutableArray<Slide> Slides);

/// <summary>A custom show of a saved slide subset: the show of the presentation and the slides of it that the save writes.</summary>
/// <param name="Show">The custom show of the presentation; its name and ID are those that the save writes.</param>
/// <param name="Slides">The selected slides of the show in show order, a slide once for each time the show names it; empty only for a show that was empty in the presentation.</param>
internal readonly record struct PlannedCustomShow(CustomShow Show, ImmutableArray<Slide> Slides);

/// <summary>
/// What a save writes of the slides of a presentation (spec 21 section 4.1, FR-PPTX-009): the result of <see cref="SlideSubsetPlanner.Plan"/>. It is a
/// value that is made before anything is written and that the part writers read; the presentation is not changed.
/// </summary>
/// <remarks>
/// <para>
/// <b>Slides.</b> <see cref="Slides"/> holds the selected slides in the order of the presentation, whatever the order of the list that selected them. The
/// notes slide and the comments of a slide belong to the slide, so a slide that is left out takes them along: a writer reaches them only through the slides
/// of the plan, and <see cref="CommentsOf"/> gives the comments of a selected slide and none for another.
/// </para>
/// <para>
/// <b>Sections and custom shows.</b> The slides that are left out are removed from <see cref="Sections"/> and <see cref="CustomShows"/>, which keep their order
/// and the identity of the sections and shows. A section or show that had slides and has none left is not written; one that was empty in the presentation is
/// kept, since the selection says nothing about it (FR-PPTX-009 states only that they are trimmed; <c>keepEmptiedGroups</c> of the planner switches the rule).
/// </para>
/// <para>
/// <b>Hyperlinks.</b> A link to a slide that is not written, or to a custom show that is not written, is written as no action. A writer asks
/// <see cref="Includes(Slide)"/> and <see cref="Includes(CustomShow)"/>, or takes <see cref="CreateHyperlinkBindings"/>, which the hyperlink mapper reads. The model
/// keeps its links. <see cref="ResetHyperlinks"/> lists the links of the pages that are written which that rule changes, so that a save can report them.
/// </para>
/// </remarks>
internal sealed class SlideSubsetPlan
{
    private readonly HashSet<Slide> _slides = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<CustomShow> _shows = new(ReferenceEqualityComparer.Instance);
    private readonly ImmutableArray<int> _originalIndexes;

    internal SlideSubsetPlan(
        Presentation presentation,
        bool isSubset,
        ImmutableArray<Slide> slides,
        ImmutableArray<int> originalIndexes,
        ImmutableArray<PlannedSection> sections,
        ImmutableArray<PlannedCustomShow> customShows)
    {
        Presentation = presentation;
        IsSubset = isSubset;
        Slides = slides;
        _originalIndexes = originalIndexes;
        Sections = sections;
        CustomShows = customShows;
        foreach (Slide slide in slides)
        {
            _ = _slides.Add(slide);
        }

        foreach (PlannedCustomShow show in customShows)
        {
            _ = _shows.Add(show.Show);
        }

        ResetHyperlinks = isSubset ? FindResetHyperlinks() : [];
    }

    /// <summary>Gets the presentation that the plan is for.</summary>
    public Presentation Presentation { get; }

    /// <summary>Gets a value that tells whether the save leaves out at least one slide of the presentation.</summary>
    public bool IsSubset { get; }

    /// <summary>Gets the slides to write in the order of the presentation.</summary>
    public ImmutableArray<Slide> Slides { get; }

    /// <summary>Gets the sections to write in the order of the presentation, empty when the presentation has none.</summary>
    public ImmutableArray<PlannedSection> Sections { get; }

    /// <summary>Gets the custom shows to write in the order of the presentation.</summary>
    public ImmutableArray<PlannedCustomShow> CustomShows { get; }

    /// <summary>
    /// Gets the hyperlinks of the pages that are written (the selected slides, the masters and their layouts, the notes master and the handout master) that
    /// jump to a slide or start a custom show that is not written, in the order of <see cref="Presentation.Hyperlinks"/>. The save writes each as no action; the
    /// model is not changed. Empty when the save writes every slide.
    /// </summary>
    public ImmutableArray<HyperlinkUse> ResetHyperlinks { get; }

    /// <summary>Tells whether the save writes a slide.</summary>
    /// <param name="slide">A slide of the presentation.</param>
    /// <returns><see langword="true"/> when the slide is one of <see cref="Slides"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/> is <see langword="null"/>.</exception>
    public bool Includes(Slide slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        return _slides.Contains(slide);
    }

    /// <summary>Tells whether the save writes a custom show.</summary>
    /// <param name="show">A custom show of the presentation.</param>
    /// <returns><see langword="true"/> when the show is one of <see cref="CustomShows"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="show"/> is <see langword="null"/>.</exception>
    public bool Includes(CustomShow show)
    {
        ArgumentNullException.ThrowIfNull(show);
        return _shows.Contains(show);
    }

    /// <summary>Gets the top-level comments that the save writes for a slide, in file order.</summary>
    /// <param name="slide">A slide of the presentation.</param>
    /// <returns>The comments of the slide when the save writes it, none for a slide that it leaves out.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/> is <see langword="null"/>.</exception>
    public ImmutableArray<Comment> CommentsOf(Slide slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        if (!_slides.Contains(slide) || slide.CommentsOrNull is not { Count: > 0 } comments)
        {
            return [];
        }

        return [.. comments];
    }

    /// <summary>
    /// Maps the range of a slide show to the saved slides: the numbers of a slide range count the slides that the save writes, and a range that runs a custom
    /// show that is not written, or runs slides that the save leaves out all of, becomes <see cref="SlideShowRange.All"/>.
    /// </summary>
    /// <param name="range">The range of the slide show of the presentation.</param>
    /// <returns>The range to write.</returns>
    public SlideShowRange MapShowRange(SlideShowRange range)
    {
        switch (range.Kind)
        {
            case SlideShowRangeKind.CustomShow:
                return range.Show is { } show && _shows.Contains(show) ? range : SlideShowRange.All;
            case SlideShowRangeKind.Slides:
                // The slides of the range are those at the 0-based positions Start - 1 to End - 1; the saved numbers count the written slides before them.
                int first = 0;
                int last = 0;
                foreach (int index in _originalIndexes)
                {
                    if (index < range.Start - 1)
                    {
                        first++;
                    }

                    if (index <= range.End - 1)
                    {
                        last++;
                    }
                }

                return last > first ? SlideShowRange.FromSlides(first + 1, last) : SlideShowRange.All;
            default:
                return range;
        }
    }

    /// <summary>Creates the hyperlink bindings of a part so that a link to a slide or a custom show that the save leaves out is written as no action.</summary>
    /// <param name="partOfSlide">Gives the name of the part that the save writes a selected slide to.</param>
    /// <returns>The bindings; the members that read parts are not set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="partOfSlide"/> is <see langword="null"/>.</exception>
    public HyperlinkPartBindings CreateHyperlinkBindings(Func<Slide, PartName> partOfSlide)
    {
        ArgumentNullException.ThrowIfNull(partOfSlide);
        return new HyperlinkPartBindings
        {
            PartOfSlide = slide => Includes(slide) ? partOfSlide(slide) : null,
            IsCustomShowWritten = Includes,
        };
    }

    private ImmutableArray<HyperlinkUse> FindResetHyperlinks()
    {
        ImmutableArray<HyperlinkUse>.Builder found = ImmutableArray.CreateBuilder<HyperlinkUse>();
        foreach (Slide slide in Slides)
        {
            Collect(slide, found);
        }

        foreach (SlideMaster master in Presentation.Masters)
        {
            Collect(master, found);
            foreach (SlideLayout layout in master.Layouts)
            {
                Collect(layout, found);
            }
        }

        if (Presentation.NotesMaster is { } notesMaster)
        {
            Collect(notesMaster, found);
        }

        if (Presentation.HandoutMaster is { } handoutMaster)
        {
            Collect(handoutMaster, found);
        }

        return found.ToImmutable();
    }

    private void Collect(SlideBase page, ImmutableArray<HyperlinkUse>.Builder found)
    {
        foreach (HyperlinkUse use in HyperlinkQuery.OfPage(page, null))
        {
            Hyperlink link = use.Value;
            if ((link.TargetSlide is { } slide && !_slides.Contains(slide))
                || (link.CustomShowTarget is CustomShow show && !_shows.Contains(show)))
            {
                found.Add(use);
            }
        }
    }
}

/// <summary>
/// Plans a save of a subset of the slides of a presentation (spec 21 section 4.1, FR-PPTX-009): <c>SaveOptions.Slides</c> selects the slides that are written,
/// and the plan says what else follows from that. It is a pure function of the presentation and the selection; nothing is changed.
/// </summary>
/// <remarks>
/// The planner does not write a part. The writers of the presentation part, the sections and the hyperlinks read the plan, so that the rules live in one place.
/// </remarks>
internal static class SlideSubsetPlanner
{
    /// <summary>Plans what a save writes of the slides of a presentation.</summary>
    /// <param name="presentation">The presentation to save.</param>
    /// <param name="selected">The slides to save in any order, or <see langword="null"/> for every slide; <c>SaveOptions.Slides</c>. The list is read once.</param>
    /// <param name="keepEmptiedGroups">
    /// <see langword="true"/> to write a section or custom show that had slides and has none left, like the removal of a slide from the model does for a
    /// section (spec 07 section 6.6); <see langword="false"/>, the default, to leave it out.
    /// </param>
    /// <returns>The plan.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="selected"/> holds <see langword="null"/>, a slide twice, or a slide that is not a slide of <paramref name="presentation"/>.</exception>
    public static SlideSubsetPlan Plan(Presentation presentation, IReadOnlyList<Slide>? selected, bool keepEmptiedGroups = false)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        SlideCollection all = presentation.Slides;
        var selectedSet = new HashSet<Slide>(ReferenceEqualityComparer.Instance);
        if (selected is not null)
        {
            var positions = new HashSet<Slide>(ReferenceEqualityComparer.Instance);
            foreach (Slide slide in all)
            {
                _ = positions.Add(slide);
            }

            for (int i = 0; i < selected.Count; i++)
            {
                Slide? slide = selected[i];
                if (slide is null)
                {
                    throw new ArgumentException("The slides to save have no slide at position " + i.ToString(CultureInfo.InvariantCulture) + ".", nameof(selected));
                }

                if (!positions.Contains(slide))
                {
                    throw new ArgumentException("The slide at position " + i.ToString(CultureInfo.InvariantCulture) + " is not a slide of the presentation to save.", nameof(selected));
                }

                if (!selectedSet.Add(slide))
                {
                    throw new ArgumentException("The slides to save name the slide at position " + i.ToString(CultureInfo.InvariantCulture) + " twice.", nameof(selected));
                }
            }
        }

        ImmutableArray<Slide>.Builder slides = ImmutableArray.CreateBuilder<Slide>();
        ImmutableArray<int>.Builder indexes = ImmutableArray.CreateBuilder<int>();
        int index = 0;
        foreach (Slide slide in all)
        {
            if (selected is null || selectedSet.Contains(slide))
            {
                slides.Add(slide);
                indexes.Add(index);
            }

            index++;
        }

        bool isSubset = slides.Count != all.Count;
        var kept = new HashSet<Slide>(slides, ReferenceEqualityComparer.Instance);

        ImmutableArray<PlannedSection>.Builder sections = ImmutableArray.CreateBuilder<PlannedSection>();
        if (presentation.SectionsOrNull is { } sectionCollection)
        {
            foreach (Section section in sectionCollection)
            {
                ImmutableArray<Slide> trimmed = Trim(section.Slides, kept, out bool emptied);
                if (!emptied || keepEmptiedGroups)
                {
                    sections.Add(new PlannedSection(section, trimmed));
                }
            }
        }

        ImmutableArray<PlannedCustomShow>.Builder shows = ImmutableArray.CreateBuilder<PlannedCustomShow>();
        foreach (CustomShow show in presentation.CustomShows)
        {
            ImmutableArray<Slide> trimmed = Trim(show.Slides, kept, out bool emptied);
            if (!emptied || keepEmptiedGroups)
            {
                shows.Add(new PlannedCustomShow(show, trimmed));
            }
        }

        return new SlideSubsetPlan(presentation, isSubset, slides.ToImmutable(), indexes.ToImmutable(), sections.ToImmutable(), shows.ToImmutable());
    }

    // The slides of a section or show that the save writes; emptied tells that it had slides and has none left.
    private static ImmutableArray<Slide> Trim(IReadOnlyList<Slide> slides, HashSet<Slide> kept, out bool emptied)
    {
        ImmutableArray<Slide>.Builder result = ImmutableArray.CreateBuilder<Slide>();
        for (int i = 0; i < slides.Count; i++)
        {
            if (kept.Contains(slides[i]))
            {
                result.Add(slides[i]);
            }
        }

        emptied = slides.Count > 0 && result.Count == 0;
        return result.ToImmutable();
    }
}
