// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp.Conversion;

/// <summary>
/// Extracts the text of a slide in document order (spec 34 section 6.5 rules 1, 2 and 5, FR-LOW-122): the model path of
/// <see cref="PresentationText"/>.
/// </summary>
/// <remarks>
/// <para>
/// Shapes are visited with <see cref="PresentationTraversal.Shapes(SlideBase, TraversalOptions?)"/>: z-order, a group before its
/// children and the children depth first. A shape contributes its paragraphs joined by LF; a shape without any character in its
/// paragraphs (no text body, only empty paragraphs, an empty placeholder) contributes nothing. The shape texts are joined by LF
/// and the slide text ends without LF.
/// </para>
/// <para>
/// The text of a paragraph is the concatenation of its runs (<see cref="Run.Text"/>), its fields (their cached text) and its line
/// breaks (LF). Formulas and preserved inline content have no text and contribute nothing, unlike in the agent text of
/// <see cref="AgentText"/>, where each is U+FFFC. The text bodies of shapes are read through <see cref="TraversalSources"/>, the one
/// seam that also feeds <see cref="PresentationTraversal"/>; until the shape kinds that hold text expose their body, a deck read
/// through the public model has no shape text.
/// </para>
/// </remarks>
internal static class DocumentOrderExtractor
{
    /// <summary>Extracts the <see cref="SlideText"/> of each slide of a presentation in slide order.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options.</param>
    /// <param name="sources">Where the text bodies of the shapes are read.</param>
    /// <returns>One record per slide, hidden slides left out when the options say so.</returns>
    internal static List<SlideText> Extract(Presentation presentation, TextExtractionOptions options, TraversalSources sources)
    {
        var slides = new List<SlideText>();
        foreach (SlideItem item in PresentationTraversal.Slides(presentation))
        {
            Slide slide = item.Slide;
            if (slide.Hidden && !options.IncludeHidden)
            {
                continue;
            }

            slides.Add(ExtractSlide(slide, item.Index, options, sources));
        }

        return slides;
    }

    /// <summary>Extracts the <see cref="SlideText"/> of one slide.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="index">The zero-based position of the slide in its presentation.</param>
    /// <param name="options">The options; they choose which auxiliary texts are extracted.</param>
    /// <param name="sources">Where the text bodies of the shapes, the notes slide and the layout are read.</param>
    /// <returns>The record.</returns>
    internal static SlideText ExtractSlide(Slide slide, int index, TextExtractionOptions options, TraversalSources sources)
    {
        string text = options.Arrangement == TextArrangement.ReadingOrder
            ? ReadingOrderExtractor.ExtractShapeText(slide, options, sources)
            : ExtractShapeText(slide, options, sources);
        AuxiliaryText auxiliary = AuxiliaryTextExtractor.Extract(slide, options, sources);
        return new SlideText(
            index,
            slide.Number,
            slide.Id,
            slide.Hidden,
            text,
            auxiliary.MasterText,
            auxiliary.LayoutText,
            auxiliary.NotesText,
            auxiliary.CommentsText,
            SlideText.ComputeContentHash(slide.Number, slide.Id, text, auxiliary.NotesText, auxiliary.CommentsText));
    }

    /// <summary>Gets the document-order text of the shapes of a page: rules 1, 2 and 5 of spec 34 section 6.5.</summary>
    /// <param name="page">The page.</param>
    /// <param name="options">Whether diagrams are included, and their hidden nodes.</param>
    /// <param name="sources">Where the text bodies of the shapes are read.</param>
    /// <param name="include">Chooses the shapes whose text is taken, or <see langword="null"/> for every shape; a shape that is not chosen is still walked, so its children are visited.</param>
    /// <returns>The text, without a trailing LF; empty when no shape has text.</returns>
    internal static string ExtractShapeText(SlideBase page, TextExtractionOptions options, TraversalSources sources, Func<Shape, bool>? include = null)
    {
        var joiner = new ShapeTextJoiner();
        foreach (ShapeItem item in PresentationTraversal.Shapes(page))
        {
            if (include is not null && !include(item.Shape))
            {
                continue;
            }

            if (GetShapeText(item.Shape, options, sources) is not { } shapeText)
            {
                continue;
            }

            joiner.Add(shapeText);
        }

        return joiner.Build();
    }

    /// <summary>Gets the text of a shape's paragraphs joined by LF, or <see langword="null"/> when no paragraph has a character.</summary>
    // The text a shape contributes, or null when it has none. A diagram gives one indented line per node, in pre-order (FR-SMA-240).
    internal static string? GetShapeText(Shape shape, TextExtractionOptions options, TraversalSources sources)
    {
        if (shape is SmartArtFrame frame)
        {
            if (!options.IncludeSmartArt)
            {
                return null;
            }

            string lines = SmartArtTextScope.GetText(frame.Diagram, options.IncludeHiddenSmartArtNodes);
            return string.IsNullOrWhiteSpace(lines) ? null : lines;
        }

        return sources.ParagraphsOf(shape) is { } paragraphs ? GetShapeText(paragraphs) : null;
    }

    internal static string? GetShapeText(IReadOnlyList<Paragraph> paragraphs)
    {
        var builder = new StringBuilder();
        bool any = false;
        for (int i = 0; i < paragraphs.Count; i++)
        {
            if (i > 0)
            {
                _ = builder.Append('\n');
            }

            int before = builder.Length;
            AppendParagraphText(builder, paragraphs[i]);
            any |= builder.Length > before;
        }

        return any ? builder.ToString() : null;
    }

    private static void AppendParagraphText(StringBuilder builder, Paragraph paragraph)
    {
        IReadOnlyList<InlineItem> items = paragraph.Items;
        for (int i = 0; i < items.Count; i++)
        {
            switch (items[i])
            {
                case Run run:
                    _ = builder.Append(run.Text);
                    break;
                case TextField field:
                    _ = builder.Append(field.CachedText);
                    break;
                case LineBreak:
                    _ = builder.Append('\n');
                    break;
                default:
                    break;
            }
        }
    }
}
