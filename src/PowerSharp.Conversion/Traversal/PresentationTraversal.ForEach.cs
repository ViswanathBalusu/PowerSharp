// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Conversion;

// The ForEach methods of spec 34 section 3.2 and FR-LOW-083. Each is the loop over the matching enumeration, so the order, the
// options and the mutation rule (FR-LOW-082) are those of the enumeration, and the index is the one the item carries. The action
// is called on the thread of the caller; an exception that it throws ends the loop and reaches the caller unchanged, which is also
// how a caller stops early (the spec defines no other way to stop and no cancellation token for these methods).
public static partial class PresentationTraversal
{
    /// <summary>Calls <paramref name="action"/> for every slide in presentation order, hidden slides included.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="action">Receives the slide and its zero-based index in <see cref="Presentation.Slides"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="action"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// The action may change the presentation (FR-LOW-082): a slide that it removes before the loop reaches it is skipped, a slide
    /// that it inserts is not visited. See <see cref="Slides(Presentation)"/>.
    /// </remarks>
    public static void ForEachSlide(Presentation presentation, Action<Slide, int> action)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(action);
        foreach (SlideItem item in EnumerateSlides(presentation))
        {
            action(item.Slide, item.Index);
        }
    }

    /// <summary>Calls <paramref name="action"/> for every slide master in the order of <see cref="Presentation.Masters"/>.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="action">Receives the master and its zero-based index in <see cref="Presentation.Masters"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="action"/> is <see langword="null"/>.</exception>
    /// <remarks>See <see cref="Masters(Presentation)"/>.</remarks>
    public static void ForEachMaster(Presentation presentation, Action<SlideMaster, int> action)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(action);
        foreach (PageItem<SlideMaster> item in EnumerateMasters(presentation))
        {
            action(item.Page, item.Index);
        }
    }

    /// <summary>Calls <paramref name="action"/> for every layout of the presentation, in master order and then layout order.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="action">
    /// Receives the layout and its zero-based index in the <see cref="SlideMaster.Layouts"/> of its master (not in the presentation
    /// as a whole).
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="action"/> is <see langword="null"/>.</exception>
    /// <remarks>See <see cref="Layouts(Presentation)"/>.</remarks>
    public static void ForEachLayout(Presentation presentation, Action<SlideLayout, int> action)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(action);
        foreach (PageItem<SlideLayout> item in EnumerateLayouts(presentation))
        {
            action(item.Page, item.Index);
        }
    }

    /// <summary>
    /// Calls <paramref name="action"/> for every shape that <see cref="Shapes(Presentation, TraversalOptions?)"/> visits, in the same
    /// order.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="action">
    /// Receives the shape item: the shape, its page and its zero-based index in its container (the shape tree of the page, or the
    /// group that holds it).
    /// </param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults of <see cref="TraversalOptions"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="action"/> is <see langword="null"/>.</exception>
    public static void ForEachShape(Presentation presentation, Action<ShapeItem> action, TraversalOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(action);
        foreach (ShapeItem item in EnumerateShapes(presentation, options ?? s_defaultOptions, TraversalSources.Default))
        {
            action(item);
        }
    }

    /// <summary>
    /// Calls <paramref name="action"/> for every paragraph that <see cref="Paragraphs(Presentation, TraversalOptions?)"/> visits, in
    /// the same order.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="action">Receives the paragraph item: the paragraph, its shape and page, and its zero-based index in its text body.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults of <see cref="TraversalOptions"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="action"/> is <see langword="null"/>.</exception>
    public static void ForEachParagraph(Presentation presentation, Action<ParagraphItem> action, TraversalOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(action);
        foreach (ParagraphItem item in EnumerateParagraphs(presentation, options ?? s_defaultOptions, TraversalSources.Default))
        {
            action(item);
        }
    }

    /// <summary>
    /// Calls <paramref name="action"/> for every run that <see cref="Runs(Presentation, TraversalOptions?)"/> visits, in the same
    /// order.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="action">
    /// Receives the run item: the run, its paragraph, shape and page, and its zero-based index in the <see cref="RichText.Paragraph.Items"/>
    /// of the paragraph.
    /// </param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults of <see cref="TraversalOptions"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="action"/> is <see langword="null"/>.</exception>
    public static void ForEachRun(Presentation presentation, Action<RunItem> action, TraversalOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(action);
        foreach (RunItem item in EnumerateRuns(presentation, options ?? s_defaultOptions, TraversalSources.Default))
        {
            action(item);
        }
    }

    // The overloads that take sources are the seam that the tests use until the model exposes notes slides and text bodies.
    internal static void ForEachShapeWith(Presentation presentation, Action<ShapeItem> action, TraversalOptions options, TraversalSources sources)
    {
        foreach (ShapeItem item in EnumerateShapes(presentation, options, sources))
        {
            action(item);
        }
    }

    internal static void ForEachParagraphWith(Presentation presentation, Action<ParagraphItem> action, TraversalOptions options, TraversalSources sources)
    {
        foreach (ParagraphItem item in EnumerateParagraphs(presentation, options, sources))
        {
            action(item);
        }
    }

    internal static void ForEachRunWith(Presentation presentation, Action<RunItem> action, TraversalOptions options, TraversalSources sources)
    {
        foreach (RunItem item in EnumerateRuns(presentation, options, sources))
        {
            action(item);
        }
    }
}
