// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.Shapes;

namespace PowerSharp.Inspection;

/// <summary>
/// The detectors of the content categories of a document inspection (spec 40 FR-ENH-080, T40.12.02): comments with their authors, speaker
/// notes, hidden slides and hidden shapes. They read the document model only: no package, no media payload and no network (NFR-ENH-003).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Detect"/> runs the detectors of the categories that <see cref="InspectionOptions.Categories"/> selects and returns their findings
/// in the order of the document; <see cref="InspectionFinding"/> and <see cref="InspectionReport"/> put them in canonical order, so the result
/// does not depend on that order. Nothing is mutated and nothing is allocated for a deck without findings but the lookup sets.
/// </para>
/// <para>
/// A finding never holds personal data: the <see cref="InspectionFinding.Detail"/> of a comment finding states the number of comments and of
/// distinct authors, never a name or a text (open question 7 of spec 40).
/// </para>
/// <para>
/// The categories of the geometry detectors (off-slide content, covered shapes, tiny or transparent text) are the work of T40.12.03 and are
/// not produced here.
/// </para>
/// </remarks>
internal static class ContentDetectors
{
    /// <summary>The categories that <see cref="Detect"/> can report.</summary>
    internal static IReadOnlyList<InspectionCategory> Categories { get; } =
    [
        InspectionCategory.Comments,
        InspectionCategory.SpeakerNotes,
        InspectionCategory.HiddenSlides,
        InspectionCategory.HiddenShapes,
    ];

    /// <summary>Runs the content detectors of the categories that <paramref name="options"/> selects.</summary>
    /// <param name="presentation">The presentation to inspect.</param>
    /// <param name="options">The options; only <see cref="InspectionOptions.Categories"/> is used.</param>
    /// <returns>The findings in document order; empty when there are none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    internal static IReadOnlyList<InspectionFinding> Detect(Presentation presentation, InspectionOptions options)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        var selected = new HashSet<InspectionCategory>(options.Categories);
        var findings = new List<InspectionFinding>();
        if (selected.Contains(InspectionCategory.Comments))
        {
            findings.AddRange(DetectComments(presentation));
        }

        if (selected.Contains(InspectionCategory.SpeakerNotes))
        {
            findings.AddRange(DetectSpeakerNotes(ReadSpeakerNotes(presentation)));
        }

        if (selected.Contains(InspectionCategory.HiddenSlides))
        {
            findings.AddRange(DetectHiddenSlides(presentation));
        }

        if (selected.Contains(InspectionCategory.HiddenShapes))
        {
            findings.AddRange(DetectHiddenShapes(presentation));
        }

        return findings;
    }

    /// <summary>
    /// Reports the comments, replies included, of every slide that has some: one finding per slide with the number of comments as its count
    /// and <c>12 comments by 3 authors</c> as its detail. A deck that has comment authors but no comment at all gets one finding on the deck
    /// that counts the authors, because the list of authors is personal data that stays behind when the comments are deleted.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The findings.</returns>
    internal static IEnumerable<InspectionFinding> DetectComments(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        long deckComments = 0;
        foreach (Slide slide in presentation.Slides)
        {
            SlideCommentCollection? comments = slide.CommentsOrNull;
            if (comments is null || comments.Count == 0)
            {
                continue;
            }

            long total = 0;
            var authors = new HashSet<CommentAuthor>(ReferenceEqualityComparer.Instance);
            foreach (Comment comment in comments.EnumerateDepthFirst())
            {
                total++;
                authors.Add(comment.Author);
            }

            deckComments += total;
            yield return new InspectionFinding(
                InspectionCategory.Comments,
                total,
                refs: [PageRef(slide)],
                detail: Quantity(total, "comment") + " by " + Quantity(authors.Count, "author"));
        }

        int authorCount = presentation.CommentAuthors.Count;
        if (deckComments == 0 && authorCount > 0)
        {
            yield return new InspectionFinding(
                InspectionCategory.Comments,
                authorCount,
                refs: [ElementRef.Deck],
                detail: Quantity(authorCount, "comment author") + " without comments");
        }
    }

    /// <summary>
    /// Reports the speaker notes: one finding per slide whose notes have words, with a count of 1 (the notes page) and the number of words in
    /// the detail (<c>42 words</c>).
    /// </summary>
    /// <param name="notes">The slides with the plain text of their notes; a slide with notes that are empty or only whitespace is skipped.</param>
    /// <returns>The findings.</returns>
    internal static IEnumerable<InspectionFinding> DetectSpeakerNotes(IEnumerable<(Slide Slide, string Text)> notes)
    {
        ArgumentNullException.ThrowIfNull(notes);
        foreach ((Slide slide, string text) in notes)
        {
            long words = CountWords(text);
            if (words == 0)
            {
                continue;
            }

            yield return new InspectionFinding(InspectionCategory.SpeakerNotes, 1, refs: [PageRef(slide)], detail: Quantity(words, "word"));
        }
    }

    /// <summary>Reports the slides that are hidden from the show as one finding: the number of hidden slides, with the ref of each.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The finding, or nothing when no slide is hidden.</returns>
    internal static IEnumerable<InspectionFinding> DetectHiddenSlides(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        var refs = new List<ElementRef>();
        foreach (Slide slide in presentation.Slides)
        {
            if (slide.Hidden)
            {
                refs.Add(PageRef(slide));
            }
        }

        if (refs.Count > 0)
        {
            yield return new InspectionFinding(InspectionCategory.HiddenSlides, refs.Count, refs, detail: Quantity(refs.Count, "hidden slide"));
        }
    }

    /// <summary>
    /// Reports the shapes whose <see cref="Shape.IsHidden"/> flag is set: one finding per page (slide, layout or master) with the number of
    /// hidden shapes and the ref of each. The shapes inside a hidden group are not counted unless they are hidden themselves; the group is the
    /// finding.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The findings.</returns>
    internal static IEnumerable<InspectionFinding> DetectHiddenShapes(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        foreach (SlideBase page in Pages(presentation))
        {
            var refs = new List<ElementRef>();
            foreach (Shape shape in page.Shapes.Descendants())
            {
                if (shape.IsHidden)
                {
                    refs.Add(ElementRef.TryOf(shape, out ElementRef? reference) ? reference : PageRef(page));
                }
            }

            if (refs.Count > 0)
            {
                yield return new InspectionFinding(InspectionCategory.HiddenShapes, refs.Count, refs, detail: Quantity(refs.Count, "hidden shape"));
            }
        }
    }

    /// <summary>
    /// Counts the words of a text: the runs of characters that are not white space (Unicode white space, culture-invariant).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The number of words; 0 for an empty text or one that is only white space.</returns>
    internal static long CountWords(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        long words = 0;
        bool inWord = false;
        foreach (char c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                inWord = false;
            }
            else if (!inWord)
            {
                inWord = true;
                words++;
            }
        }

        return words;
    }

    // The speaker notes of every slide as plain text. The model does not link a notes slide to its slide yet (T07.11.01), so no slide has notes to
    // read; DetectSpeakerNotes is ready for the day it does and is covered with the text given directly.
    private static IEnumerable<(Slide Slide, string Text)> ReadSpeakerNotes(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return [];
    }

    // The slides in order, then each master followed by its layouts: every page whose shape tree can hold a hidden shape.
    private static IEnumerable<SlideBase> Pages(Presentation presentation)
    {
        foreach (Slide slide in presentation.Slides)
        {
            yield return slide;
        }

        foreach (SlideMaster master in presentation.Masters)
        {
            yield return master;
            foreach (SlideLayout layout in master.Layouts)
            {
                yield return layout;
            }
        }
    }

    // The canonical ref of a page that is part of its presentation; the deck when the page has none.
    private static ElementRef PageRef(SlideBase page)
    {
        return ElementRef.TryOf(page, out ElementRef? reference) ? reference : ElementRef.Deck;
    }

    private static string Quantity(long count, string noun)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{count} {noun}{(count == 1 ? string.Empty : "s")}");
    }
}
