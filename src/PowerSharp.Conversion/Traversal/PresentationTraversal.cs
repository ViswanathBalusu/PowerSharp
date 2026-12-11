// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Conversion;

/// <summary>
/// Simple, lazy enumerations over the slides, masters, layouts, shapes, paragraphs and runs of a presentation, for bulk edits and
/// audits (spec 34 section 4.5, FR-LOW-080 to FR-LOW-084).
/// </summary>
/// <remarks>
/// <para>
/// <b>Order (FR-LOW-081).</b> The presentation-wide enumerations visit, in this order: every slide in presentation order, each
/// followed by its notes slide when <see cref="TraversalOptions.IncludeNotes"/> is set; then, when
/// <see cref="TraversalOptions.IncludeLayouts"/> is set, every layout in master order (the layouts of the first master in their
/// order, then those of the second, and so on); then, when <see cref="TraversalOptions.IncludeMasters"/> is set, every master in
/// order. Within a page, shapes come in z-order (the back shape first, the order of the shape tree) and, with
/// <see cref="TraversalOptions.RecurseGroups"/>, a group is followed by its children, depth first, before the next sibling of the
/// group. Paragraphs follow the order of their shape and the order of the text body, runs the order of their paragraph. The order
/// depends on the model alone, never on hash codes, clocks or the machine.
/// </para>
/// <para>
/// <b>Laziness.</b> Nothing is read before the first <c>MoveNext</c>, and each element is read when the enumeration reaches it.
/// Group nesting is walked with a small explicit stack that is allocated only when a group is met, so the depth of a deck never
/// touches the call stack. Arguments are checked when the method is called, not when the result is enumerated.
/// </para>
/// <para>
/// <b>Model parts that are reached through seams.</b> The enumerations visit only parts the document model exposes today. Two
/// parts are not public yet: the notes slide of a slide (<c>Slide.Notes</c>, T07.11.01) and the text body of a shape
/// (<c>TextBody</c> of an auto shape, E09, and of a table cell, E13). They are read through an internal seam (<c>TraversalSources</c>), which
/// reports none until those tasks land, so <see cref="TraversalOptions.IncludeNotes"/> adds nothing and <see cref="Paragraphs"/>
/// and <see cref="Runs"/> are empty on a deck whose shapes cannot hold text. Those tasks must extend
/// <c>TraversalSources.Default</c>; table cells and the notes master, the handout master and the shapes of a table need
/// their own steps in the same place. Charts, SmartArt and other graphic frames are visited as shapes; their inner text is not
/// part of this enumeration.
/// </para>
/// <para>
/// <b>Mutation.</b> The collections are read by index, so a change made by the caller while an enumeration runs never throws a
/// collection-modified exception. The exact view an enumeration sees after such a change (snapshot of each collection when it is
/// reached, removed elements skipped, FR-LOW-082) is completed by T34.05.02.
/// </para>
/// </remarks>
public static partial class PresentationTraversal
{
    private static readonly TraversalOptions s_defaultOptions = new();

    /// <summary>Enumerates the slides of a presentation in presentation order, hidden slides included.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>One item per slide, with its zero-based index in <see cref="Presentation.Slides"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static IEnumerable<SlideItem> Slides(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return EnumerateSlides(presentation);
    }

    /// <summary>Enumerates the slide masters of a presentation in the order of <see cref="Presentation.Masters"/>.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>One item per master, with its zero-based index in <see cref="Presentation.Masters"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <remarks>The notes master and the handout master are not slide masters and are not enumerated.</remarks>
    public static IEnumerable<PageItem<SlideMaster>> Masters(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return EnumerateMasters(presentation);
    }

    /// <summary>Enumerates the layouts of a presentation in master order, and within a master in the order of its layouts.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>
    /// One item per layout, with its zero-based index in the <see cref="SlideMaster.Layouts"/> of its master (not in the
    /// presentation as a whole).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static IEnumerable<PageItem<SlideLayout>> Layouts(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return EnumerateLayouts(presentation);
    }

    // Spec 34 section 3.2 fixes both Shapes overloads with an optional options parameter. Their first parameters are unrelated
    // types, so no call is ambiguous; RS0026 guards against adding optional parameters to an existing API, which does not apply.
#pragma warning disable RS0026

    /// <summary>
    /// Enumerates the shapes of a presentation in the order of FR-LOW-081: each slide's shapes (then its notes slide's shapes when
    /// included), then the shapes of the layouts, then those of the masters, as far as <paramref name="options"/> includes them.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults of <see cref="TraversalOptions"/>.</param>
    /// <returns>
    /// One item per shape, groups included, each with the page that holds it and its index in its container (the shape tree or the
    /// group).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static IEnumerable<ShapeItem> Shapes(Presentation presentation, TraversalOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return EnumerateShapes(presentation, options ?? s_defaultOptions, TraversalSources.Default);
    }

    /// <summary>Enumerates the shapes of one page in z-order, groups depth first when they are recursed.</summary>
    /// <param name="page">The page: a slide, a notes slide, a layout or a master.</param>
    /// <param name="options">
    /// The options, or <see langword="null"/> for the defaults. Only <see cref="TraversalOptions.RecurseGroups"/> applies; the other
    /// options choose what a presentation-wide enumeration adds around a page, and a page enumerates itself alone.
    /// </param>
    /// <returns>One item per shape, groups included, each with <paramref name="page"/> and its index in its container.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    public static IEnumerable<ShapeItem> Shapes(SlideBase page, TraversalOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        return EnumerateShapesOfPage(page, (options ?? s_defaultOptions).RecurseGroups);
    }

#pragma warning restore RS0026

    /// <summary>
    /// Enumerates the paragraphs of the text bodies of the shapes that <see cref="Shapes(Presentation, TraversalOptions?)"/> visits,
    /// in the same order, and within a shape in the order of its text body.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults of <see cref="TraversalOptions"/>.</param>
    /// <returns>One item per paragraph, with its shape, its page and its index in its text body.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <remarks>Shapes without a text body contribute nothing. See the remarks of the class for the shapes that can hold text today.</remarks>
    public static IEnumerable<ParagraphItem> Paragraphs(Presentation presentation, TraversalOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return EnumerateParagraphs(presentation, options ?? s_defaultOptions, TraversalSources.Default);
    }

    /// <summary>
    /// Enumerates the runs of the paragraphs that <see cref="Paragraphs(Presentation, TraversalOptions?)"/> visits, in the same order,
    /// and within a paragraph in the order of its inline items.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults of <see cref="TraversalOptions"/>.</param>
    /// <returns>
    /// One item per run, with its paragraph, shape and page and its index in the inline items of the paragraph. Line breaks, fields,
    /// formulas and preserved inline content are skipped.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static IEnumerable<RunItem> Runs(Presentation presentation, TraversalOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return EnumerateRuns(presentation, options ?? s_defaultOptions, TraversalSources.Default);
    }

    // The overloads that take sources are the seam that tests and the later tasks use; the public methods pass the defaults.
    internal static IEnumerable<ShapeItem> ShapesWith(Presentation presentation, TraversalOptions options, TraversalSources sources)
    {
        return EnumerateShapes(presentation, options, sources);
    }

    internal static IEnumerable<ParagraphItem> ParagraphsWith(Presentation presentation, TraversalOptions options, TraversalSources sources)
    {
        return EnumerateParagraphs(presentation, options, sources);
    }

    internal static IEnumerable<RunItem> RunsWith(Presentation presentation, TraversalOptions options, TraversalSources sources)
    {
        return EnumerateRuns(presentation, options, sources);
    }

    private static IEnumerable<SlideItem> EnumerateSlides(Presentation presentation)
    {
        SlideCollection slides = presentation.Slides;
        for (int index = 0; index < slides.Count; index++)
        {
            yield return new SlideItem(slides[index], index);
        }
    }

    private static IEnumerable<PageItem<SlideMaster>> EnumerateMasters(Presentation presentation)
    {
        MasterCollection masters = presentation.Masters;
        for (int index = 0; index < masters.Count; index++)
        {
            yield return new PageItem<SlideMaster>(masters[index], index);
        }
    }

    private static IEnumerable<PageItem<SlideLayout>> EnumerateLayouts(Presentation presentation)
    {
        MasterCollection masters = presentation.Masters;
        for (int masterIndex = 0; masterIndex < masters.Count; masterIndex++)
        {
            LayoutCollection layouts = masters[masterIndex].Layouts;
            for (int index = 0; index < layouts.Count; index++)
            {
                yield return new PageItem<SlideLayout>(layouts[index], index);
            }
        }
    }

    private static IEnumerable<ShapeItem> EnumerateShapes(Presentation presentation, TraversalOptions options, TraversalSources sources)
    {
        bool recurse = options.RecurseGroups;

        SlideCollection slides = presentation.Slides;
        for (int slideIndex = 0; slideIndex < slides.Count; slideIndex++)
        {
            Slide slide = slides[slideIndex];
            if (slide.Hidden && !options.IncludeHiddenSlides)
            {
                continue;
            }

            foreach (ShapeItem item in EnumerateShapesOfPage(slide, recurse))
            {
                yield return item;
            }

            if (options.IncludeNotes && sources.NotesOf(slide) is { } notes)
            {
                foreach (ShapeItem item in EnumerateShapesOfPage(notes, recurse))
                {
                    yield return item;
                }
            }
        }

        if (options.IncludeLayouts)
        {
            foreach (PageItem<SlideLayout> layout in EnumerateLayouts(presentation))
            {
                foreach (ShapeItem item in EnumerateShapesOfPage(layout.Page, recurse))
                {
                    yield return item;
                }
            }
        }

        if (options.IncludeMasters)
        {
            foreach (PageItem<SlideMaster> master in EnumerateMasters(presentation))
            {
                foreach (ShapeItem item in EnumerateShapesOfPage(master.Page, recurse))
                {
                    yield return item;
                }
            }
        }
    }

    // Pre-order, depth first, without recursion: a group is yielded, then its children, then the siblings after it. The stack of
    // suspended parents exists only once a group was entered.
    private static IEnumerable<ShapeItem> EnumerateShapesOfPage(SlideBase page, bool recurseGroups)
    {
        ShapeCollection current = page.Shapes.Shapes;
        int next = 0;
        Stack<(ShapeCollection Shapes, int Next)>? suspended = null;
        while (true)
        {
            if (next < current.Count)
            {
                int index = next++;
                Shape shape = current[index];
                yield return new ShapeItem(shape, page, index);
                if (recurseGroups && shape is GroupShape group)
                {
                    (suspended ??= new Stack<(ShapeCollection, int)>()).Push((current, next));
                    current = group.Shapes;
                    next = 0;
                }
            }
            else if (suspended is { Count: > 0 })
            {
                (current, next) = suspended.Pop();
            }
            else
            {
                yield break;
            }
        }
    }

    private static IEnumerable<ParagraphItem> EnumerateParagraphs(Presentation presentation, TraversalOptions options, TraversalSources sources)
    {
        foreach (ShapeItem shape in EnumerateShapes(presentation, options, sources))
        {
            if (sources.ParagraphsOf(shape.Shape) is not { } paragraphs)
            {
                continue;
            }

            for (int index = 0; index < paragraphs.Count; index++)
            {
                yield return new ParagraphItem(paragraphs[index], shape.Shape, shape.Page, index);
            }
        }
    }

    private static IEnumerable<RunItem> EnumerateRuns(Presentation presentation, TraversalOptions options, TraversalSources sources)
    {
        foreach (ParagraphItem paragraph in EnumerateParagraphs(presentation, options, sources))
        {
            IReadOnlyList<InlineItem> items = paragraph.Paragraph.Items;
            for (int index = 0; index < items.Count; index++)
            {
                if (items[index] is Run run)
                {
                    yield return new RunItem(run, paragraph.Paragraph, paragraph.Shape, paragraph.Page, index);
                }
            }
        }
    }
}

/// <summary>
/// Reads the two parts of the model that the traversal visits but that the document model does not expose publicly yet: the notes
/// slide of a slide and the paragraphs of a shape's text body. It is the one place that must grow when those parts arrive.
/// </summary>
/// <param name="NotesOf">Gets the notes slide of a slide, or <see langword="null"/> when the slide has none.</param>
/// <param name="ParagraphsOf">Gets the paragraphs of the text body of a shape, or <see langword="null"/> when the shape has no text body.</param>
internal sealed record TraversalSources(Func<Slide, NotesSlide?> NotesOf, Func<Shape, IReadOnlyList<Paragraph>?> ParagraphsOf)
{
    /// <summary>
    /// Gets the sources over the public model. Until <c>Slide.Notes</c> (T07.11.01) and the text body members of the shapes
    /// (E09, E13) exist they report no notes slide and no text body. Each of those tasks changes exactly one lambda here.
    /// </summary>
    internal static TraversalSources Default { get; } = new(static _ => null, static _ => null);
}
