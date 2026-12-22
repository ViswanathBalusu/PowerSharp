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
/// <b>Laziness.</b> Nothing is read before the first <c>MoveNext</c>, and each collection is read when the enumeration reaches it (see Mutation below).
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
/// <b>Mutation (FR-LOW-082).</b> The caller may add, remove, move and edit anything while an enumeration runs, and nothing the
/// caller does makes the enumeration throw. An enumeration copies each collection when it reaches it: the slides (or masters) when
/// the first element is requested, the shapes of a page when the page is reached, the children of a group when the enumeration
/// descends into it, the paragraphs of a shape when the shape is reached, and the inline items of a paragraph when the paragraph is
/// reached. It then visits the copy in order and, just before each element, checks that the element is still in its collection:
/// an element that was removed (or moved to another collection) before it is reached is skipped, an element that was inserted after
/// the copy was taken is not visited, and the children of a group, the shapes of a page and the text of a shape that left the
/// presentation (or its page) are skipped with it. A page that is enumerated on its own stays enumerable when it is detached. The
/// <c>Index</c> of an item is the position of the element in its container at the moment the enumeration reaches it, so
/// <c>container[item.Index]</c> is the element even after earlier elements were removed or inserted; the model's own collection
/// enumerators, which throw when their collection changes, are never used. A change to the properties of an element is seen as it
/// is when the element is reached. The enumerations are not thread-safe against concurrent mutation (spec 01 section 8).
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
        return EnumerateShapesOfPage(page, (options ?? s_defaultOptions).RecurseGroups, PageAnchor.None);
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
        Slide[] snapshot = TraversalSnapshot.Take(slides);
        int hint = 0;
        foreach (Slide slide in snapshot)
        {
            int index = TraversalSnapshot.Locate(slides, slide, hint);
            if (index < 0)
            {
                continue;
            }

            hint = index;
            yield return new SlideItem(slide, index);
        }
    }

    private static IEnumerable<PageItem<SlideMaster>> EnumerateMasters(Presentation presentation)
    {
        MasterCollection masters = presentation.Masters;
        SlideMaster[] snapshot = TraversalSnapshot.Take(masters);
        int hint = 0;
        foreach (SlideMaster master in snapshot)
        {
            int index = TraversalSnapshot.Locate(masters, master, hint);
            if (index < 0)
            {
                continue;
            }

            hint = index;
            yield return new PageItem<SlideMaster>(master, index);
        }
    }

    private static IEnumerable<PageItem<SlideLayout>> EnumerateLayouts(Presentation presentation)
    {
        foreach (PageItem<SlideMaster> masterItem in EnumerateMasters(presentation))
        {
            SlideMaster master = masterItem.Page;
            LayoutCollection layouts = master.Layouts;
            SlideLayout[] snapshot = TraversalSnapshot.Take(layouts);
            int hint = 0;
            foreach (SlideLayout layout in snapshot)
            {
                // The master can be removed while its layouts are visited; its layouts then leave the presentation with it.
                if (!ReferenceEquals(master.Presentation, presentation))
                {
                    break;
                }

                int index = TraversalSnapshot.Locate(layouts, layout, hint);
                if (index < 0)
                {
                    continue;
                }

                hint = index;
                yield return new PageItem<SlideLayout>(layout, index);
            }
        }
    }

    // The pages of a presentation-wide enumeration in the order of FR-LOW-081, each with the anchor that tells whether it is still
    // part of the presentation. A notes slide is anchored to its slide, a layout or a master to itself.
    private static IEnumerable<PageVisit> EnumeratePages(Presentation presentation, TraversalOptions options, TraversalSources sources)
    {
        foreach (SlideItem item in EnumerateSlides(presentation))
        {
            Slide slide = item.Slide;
            if (slide.Hidden && !options.IncludeHiddenSlides)
            {
                continue;
            }

            var anchor = new PageAnchor(presentation, slide);
            yield return new PageVisit(slide, anchor);

            if (options.IncludeNotes && anchor.IsPresent && sources.NotesOf(slide) is { } notes)
            {
                yield return new PageVisit(notes, anchor);
            }
        }

        if (options.IncludeLayouts)
        {
            foreach (PageItem<SlideLayout> layout in EnumerateLayouts(presentation))
            {
                yield return new PageVisit(layout.Page, new PageAnchor(presentation, layout.Page));
            }
        }

        if (options.IncludeMasters)
        {
            foreach (PageItem<SlideMaster> master in EnumerateMasters(presentation))
            {
                yield return new PageVisit(master.Page, new PageAnchor(presentation, master.Page));
            }
        }
    }

    private static IEnumerable<ShapeItem> EnumerateShapes(Presentation presentation, TraversalOptions options, TraversalSources sources)
    {
        bool recurse = options.RecurseGroups;
        foreach (PageVisit visit in EnumeratePages(presentation, options, sources))
        {
            foreach (ShapeItem item in EnumerateShapesOfPage(visit.Page, recurse, visit.Anchor))
            {
                yield return item;
            }
        }
    }

    // Pre-order, depth first, without recursion: a group is yielded, then its children, then the siblings after it. The stack of
    // suspended parents exists only once a group was entered. Each shape collection is copied when it is reached; a shape is
    // visited only if it is still in its collection and under the page, and the enumeration of the page stops when the page
    // itself left the presentation.
    private static IEnumerable<ShapeItem> EnumerateShapesOfPage(SlideBase page, bool recurseGroups, PageAnchor anchor)
    {
        ShapeCollection current = page.Shapes.Shapes;
        Shape[] items = TraversalSnapshot.Take(current);
        int next = 0;
        int hint = 0;
        Stack<(ShapeCollection Shapes, Shape[] Items, int Next, int Hint)>? suspended = null;
        while (true)
        {
            if (next < items.Length)
            {
                Shape shape = items[next++];
                if (!anchor.IsPresent)
                {
                    yield break;
                }

                int index = TraversalSnapshot.Locate(current, shape, hint);
                if (index < 0 || !TraversalSnapshot.IsUnder(shape, page))
                {
                    continue;
                }

                hint = index;
                yield return new ShapeItem(shape, page, index);

                // The caller has handled the group by now; it may have removed or moved it, and then its children are not visited.
                if (recurseGroups && shape is GroupShape group)
                {
                    int groupIndex = TraversalSnapshot.Locate(current, group, hint);
                    if (groupIndex >= 0 && TraversalSnapshot.IsUnder(group, page) && anchor.IsPresent)
                    {
                        (suspended ??= new Stack<(ShapeCollection, Shape[], int, int)>()).Push((current, items, next, groupIndex));
                        current = group.Shapes;
                        items = TraversalSnapshot.Take(current);
                        next = 0;
                        hint = 0;
                    }
                }
            }
            else if (suspended is { Count: > 0 })
            {
                (current, items, next, hint) = suspended.Pop();
            }
            else
            {
                yield break;
            }
        }
    }

    private static IEnumerable<ParagraphVisit> EnumerateParagraphVisits(
        Presentation presentation,
        TraversalOptions options,
        TraversalSources sources)
    {
        bool recurse = options.RecurseGroups;
        foreach (PageVisit visit in EnumeratePages(presentation, options, sources))
        {
            foreach (ShapeItem shape in EnumerateShapesOfPage(visit.Page, recurse, visit.Anchor))
            {
                if (sources.ParagraphsOf(shape.Shape) is not { } paragraphs)
                {
                    continue;
                }

                // The paragraphs of the text body are copied when the enumeration reaches the shape. Before each one, the shape
                // must still be on its page and the paragraph still in the text body, which is read again for the purpose.
                Paragraph[] snapshot = TraversalSnapshot.Take(paragraphs);
                int hint = 0;
                foreach (Paragraph paragraph in snapshot)
                {
                    if (!visit.Anchor.IsPresent || !TraversalSnapshot.IsUnder(shape.Shape, shape.Page))
                    {
                        break;
                    }

                    if (sources.ParagraphsOf(shape.Shape) is not { } live)
                    {
                        break;
                    }

                    int index = TraversalSnapshot.Locate(live, paragraph, hint);
                    if (index < 0)
                    {
                        continue;
                    }

                    hint = index;
                    yield return new ParagraphVisit(new ParagraphItem(paragraph, shape.Shape, shape.Page, index), visit.Anchor);
                }
            }
        }
    }

    private static IEnumerable<ParagraphItem> EnumerateParagraphs(Presentation presentation, TraversalOptions options, TraversalSources sources)
    {
        foreach (ParagraphVisit visit in EnumerateParagraphVisits(presentation, options, sources))
        {
            yield return visit.Item;
        }
    }

    private static IEnumerable<RunItem> EnumerateRuns(Presentation presentation, TraversalOptions options, TraversalSources sources)
    {
        foreach (ParagraphVisit visit in EnumerateParagraphVisits(presentation, options, sources))
        {
            ParagraphItem owner = visit.Item;
            IReadOnlyList<InlineItem> items = owner.Paragraph.Items;
            InlineItem[] snapshot = TraversalSnapshot.Take(items);
            int hint = 0;
            foreach (InlineItem inline in snapshot)
            {
                if (inline is not Run run)
                {
                    continue;
                }

                if (!IsParagraphPresent(visit, sources))
                {
                    break;
                }

                int index = TraversalSnapshot.Locate(items, inline, hint);
                if (index < 0)
                {
                    continue;
                }

                hint = index;
                yield return new RunItem(run, owner.Paragraph, owner.Shape, owner.Page, index);
            }
        }
    }

    // A paragraph is present while its page is in the presentation, its shape is under the page and the text body of the shape still
    // lists it.
    private static bool IsParagraphPresent(ParagraphVisit visit, TraversalSources sources)
    {
        ParagraphItem item = visit.Item;
        return visit.Anchor.IsPresent
            && TraversalSnapshot.IsUnder(item.Shape, item.Page)
            && sources.ParagraphsOf(item.Shape) is { } live
            && TraversalSnapshot.Locate(live, item.Paragraph, item.Index) >= 0;
    }
}

/// <summary>
/// Reads the two parts of the model that the traversal visits but that the document model does not expose publicly yet: the notes
/// slide of a slide and the paragraphs of a shape's text body. It is the one place that must grow when those parts arrive.
/// </summary>
/// <param name="NotesOf">Gets the notes slide of a slide, or <see langword="null"/> when the slide has none.</param>
/// <param name="ParagraphsOf">Gets the paragraphs of the text body of a shape, or <see langword="null"/> when the shape has no text body.</param>
/// <remarks>
/// <see cref="LayoutOf"/> is a third seam that only the text extraction reads (T34.07.03): the layout a slide is bound to
/// (<c>Slide.Layout</c>, T07.09.01, does not exist yet). It is an initializer so that the constructor of the first two seams stays
/// as it was; <c>Default</c> reports no layout until that task lands and changes exactly one lambda.
/// </remarks>
internal sealed record TraversalSources(Func<Slide, NotesSlide?> NotesOf, Func<Shape, IReadOnlyList<Paragraph>?> ParagraphsOf)
{
    /// <summary>Gets the layout a slide is bound to, or <see langword="null"/> when it is not bound to one. Not used by the traversals.</summary>
    internal Func<Slide, SlideLayout?> LayoutOf { get; init; } = static _ => null;

    /// <summary>
    /// Gets the sources over the public model: the text body of an auto shape and the layout of a slide. Until
    /// <c>Slide.Notes</c> (T07.11.01) exists they report no notes slide; table cells are not reported as paragraphs of their table.
    /// </summary>
    internal static TraversalSources Default { get; } = new(static _ => null, static shape => (shape as AutoShape)?.TextBody?.Paragraphs)
    {
        LayoutOf = static slide => slide.Layout,
    };
}
