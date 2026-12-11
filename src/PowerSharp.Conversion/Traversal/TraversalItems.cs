// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Conversion;

/// <summary>
/// Chooses what <see cref="PresentationTraversal"/> visits besides the slides themselves (spec 34 section 4.5, FR-LOW-080).
/// </summary>
/// <remarks>
/// The options only apply to the presentation-wide enumerations. The enumeration of a single page
/// (<see cref="PresentationTraversal.Shapes(SlideBase, TraversalOptions?)"/>) honours <see cref="RecurseGroups"/> alone: it visits
/// that page and nothing else.
/// </remarks>
/// <param name="IncludeNotes">
/// Also visit the notes slide of every visited slide, directly after the slide itself (FR-LOW-081). The default is
/// <see langword="false"/>. A slide without a notes slide contributes nothing.
/// </param>
/// <param name="IncludeLayouts">
/// Also visit every layout of the presentation, after all slides, in master order and within a master in the order of its layouts
/// (FR-LOW-081). The default is <see langword="false"/>.
/// </param>
/// <param name="IncludeMasters">
/// Also visit every slide master, after all slides and layouts, in the order of the presentation's masters (FR-LOW-081). The
/// default is <see langword="false"/>.
/// </param>
/// <param name="RecurseGroups">
/// Visit the children of group shapes, depth first, right after their group (FR-LOW-081). With <see langword="false"/> only the
/// shapes of the top level of each page are visited, groups included. The default is <see langword="true"/>.
/// </param>
/// <param name="IncludeHiddenSlides">
/// Visit hidden slides (<see cref="Slide.Hidden"/>), and their notes slides when those are included. With <see langword="false"/> a
/// hidden slide and everything that belongs to it is skipped. The default is <see langword="true"/>.
/// </param>
public sealed record TraversalOptions(
    bool IncludeNotes = false,
    bool IncludeLayouts = false,
    bool IncludeMasters = false,
    bool RecurseGroups = true,
    bool IncludeHiddenSlides = true);

/// <summary>A slide of a presentation and its position (FR-LOW-080, FR-LOW-083, FR-LOW-084).</summary>
/// <param name="Slide">The slide. It is the page of the item.</param>
/// <param name="Index">The zero-based index of the slide in <see cref="Presentation.Slides"/>.</param>
public readonly record struct SlideItem(Slide Slide, int Index);

/// <summary>A slide master or a slide layout and its position (FR-LOW-080, FR-LOW-083, FR-LOW-084).</summary>
/// <typeparam name="TPage">The kind of page: <see cref="SlideMaster"/> or <see cref="SlideLayout"/>.</typeparam>
/// <param name="Page">The page.</param>
/// <param name="Index">
/// The zero-based index of the page in its container: in <see cref="Presentation.Masters"/> for a master, in the
/// <see cref="SlideMaster.Layouts"/> of its master for a layout. The index of a layout is therefore not unique across the
/// presentation; <see cref="SlideLayout.Master"/> names the master it counts in.
/// </param>
public readonly record struct PageItem<TPage>(TPage Page, int Index)
    where TPage : SlideBase;

/// <summary>A shape together with the page that holds it and its position (FR-LOW-080, FR-LOW-083, FR-LOW-084).</summary>
/// <param name="Shape">The shape. A group is an item like any other shape.</param>
/// <param name="Page">
/// The page whose shape tree holds the shape, directly or through groups: a slide, a notes slide, a layout or a master. It is not
/// the group that holds the shape.
/// </param>
/// <param name="Index">The zero-based index of the shape in its container: the shape tree of the page, or the group that holds it.</param>
public readonly record struct ShapeItem(Shape Shape, SlideBase Page, int Index);

/// <summary>A paragraph together with the shape and the page that hold it and its position (FR-LOW-080, FR-LOW-083, FR-LOW-084).</summary>
/// <param name="Paragraph">The paragraph.</param>
/// <param name="Shape">The shape whose text body holds the paragraph.</param>
/// <param name="Page">The page that holds <paramref name="Shape"/>, as in <see cref="ShapeItem.Page"/>.</param>
/// <param name="Index">The zero-based index of the paragraph in its text body.</param>
public readonly record struct ParagraphItem(Paragraph Paragraph, Shape Shape, SlideBase Page, int Index);

/// <summary>A text run together with the paragraph, shape and page that hold it and its position (FR-LOW-080, FR-LOW-083, FR-LOW-084).</summary>
/// <param name="Run">The run. Line breaks, fields, formulas and preserved inline content are not runs and are not items.</param>
/// <param name="Paragraph">The paragraph that holds the run.</param>
/// <param name="Shape">The shape whose text body holds the paragraph.</param>
/// <param name="Page">The page that holds <paramref name="Shape"/>, as in <see cref="ShapeItem.Page"/>.</param>
/// <param name="Index">
/// The zero-based index of the run in its container, the <see cref="Paragraph.Items"/> of the paragraph, which count every kind of
/// inline item. <c>Paragraph.Items[Index]</c> is therefore the run.
/// </param>
public readonly record struct RunItem(Run Run, Paragraph Paragraph, Shape Shape, SlideBase Page, int Index);
