// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web;

/// <summary>What the Markdown writer needs to know about a deck: the title and the slides that are written, in slide order.</summary>
/// <param name="Title">The title of the deck (FR-WEB-232): never empty.</param>
/// <param name="Slides">The slides that are written, in slide order; hidden slides only when the options include them.</param>
/// <param name="Header">What follows the title as Markdown, or the empty string.</param>
internal sealed record MarkdownDeck(string Title, IReadOnlyList<MarkdownSlide> Slides, string Header = "");

/// <summary>What the Markdown writer needs to know about one slide.</summary>
/// <param name="Number">The number of the slide (<see cref="Slide.Number"/>), which counts hidden slides.</param>
/// <param name="Hidden">Whether the slide is hidden.</param>
/// <param name="Title">The text of the slide's title, or <see langword="null"/> when it has none.</param>
/// <param name="Body">The shapes of the slide other than the title, in reading order, or <see langword="null"/> when the slide has none.</param>
/// <param name="Image">The picture of the whole slide that the <see cref="MarkdownExportType.Visual"/> export writes after the heading, or <see langword="null"/>.</param>
internal sealed record MarkdownSlide(int Number, bool Hidden, string? Title, IReadOnlyList<MarkdownShape>? Body = null, MarkdownPicture? Image = null)
{
    /// <summary>Gets the text of the heading, or <see langword="null"/> for the title, else the number.</summary>
    public string? Heading { get; init; }

    /// <summary>Gets the comment with the ref of the slide, or <see langword="null"/> for none.</summary>
    public string? Ref { get; init; }

    /// <summary>Gets the line with the number of the slide as inline Markdown, or <see langword="null"/> for none.</summary>
    public string? NumberLine { get; init; }

    /// <summary>Gets the paragraphs of the notes.</summary>
    public IReadOnlyList<MarkdownParagraph>? Notes { get; init; }

    /// <summary>Gets the threads of comments that are written.</summary>
    public IReadOnlyList<IReadOnlyList<MarkdownComment>>? Comments { get; init; }
}

/// <summary>Reads the <see cref="MarkdownDeck"/> of a presentation.</summary>
/// <remarks>
/// The title text of a slide comes through a function because the text bodies of shapes are not part of the public model yet (chapter
/// 11 and E09): <see cref="MarkdownExport"/> passes <see langword="null"/> until they are, which gives every slide the fallback heading
/// and no text, and tests pass functions of their own for the title and for the other shapes. The same holds for the picture of the
/// whole slide of the <see cref="MarkdownExportType.Visual"/> export (it needs the slide renderer of chapter 29). Nothing else in this
/// class changes when the model exposes the content. The export type decides what of it is kept (<see cref="MarkdownExportTypes"/>).
/// </remarks>
internal static class MarkdownDeckReader
{
    /// <summary>The title of a deck that has no title property and whose first slide has no title.</summary>
    internal const string FallbackDeckTitle = "Presentation";

    /// <summary>Reads the deck.</summary>
    /// <param name="presentation">The presentation. It is not changed.</param>
    /// <param name="options">The options (validated).</param>
    /// <param name="titleOf">Gives the title text of a slide, or <see langword="null"/> when slide titles cannot be read.</param>
    /// <param name="ct">The token that cancels the read.</param>
    /// <param name="bodyOf">Gives the shapes of a slide other than its title, in reading order, or <see langword="null"/> when they cannot be read.</param>
    /// <param name="imageOf">Gives the picture of a whole slide for the <see cref="MarkdownExportType.Visual"/> export, or <see langword="null"/> when slides cannot be rendered.</param>
    /// <param name="content">What reads the notes and comments and writes the slide number, or <see langword="null"/>.</param>
    /// <returns>The deck.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal static MarkdownDeck Read(Presentation presentation, MarkdownExportOptions options, Func<Slide, string?>? titleOf, CancellationToken ct, Func<Slide, IReadOnlyList<MarkdownShape>?>? bodyOf = null, Func<Slide, MarkdownPicture?>? imageOf = null, MarkdownDeckContent? content = null)
    {
        ExportPageSelection pages = options.IncludeHiddenSlides ? options.Pages with { IncludeHidden = true } : options.Pages;
        IReadOnlyList<int> positions = pages.Resolve(presentation);
        var slides = new List<MarkdownSlide>(positions.Count);
        foreach (int position in positions)
        {
            ct.ThrowIfCancellationRequested();
            Slide slide = presentation.Slides[position - 1];
            IReadOnlyList<MarkdownShape>? body = MarkdownExportTypes.Select(options.ExportType, bodyOf?.Invoke(slide));
            MarkdownPicture? image = MarkdownExportTypes.HasSlideImage(options.ExportType) ? imageOf?.Invoke(slide) : null;
            string? title = titleOf?.Invoke(slide);
            slides.Add(new MarkdownSlide(slide.Number, slide.Hidden, title, body, image)
            {
                Heading = options.Profile == MarkdownProfile.LlmFriendly ? LlmMarkdownProfile.HeadingOf(slide, title) : null,
                Ref = content?.RefOf(slide),
                NumberLine = content?.NumberLineOf(slide),
                Notes = content?.NotesOf(slide),
                Comments = content?.CommentsOf(slide),
            });
        }

        return new MarkdownDeck(ChooseTitle(presentation.Properties.Core.Title, slides), slides);
    }

    /// <summary>Chooses the deck title: the title property, else the title of the first slide that is written, else <see cref="FallbackDeckTitle"/> (FR-WEB-232).</summary>
    private static string ChooseTitle(string? property, List<MarkdownSlide> slides)
    {
        if (MarkdownWriter.HasText(property))
        {
            return property!;
        }

        if (slides.Count > 0 && MarkdownWriter.HasText(slides[0].Title))
        {
            return slides[0].Title!;
        }

        return FallbackDeckTitle;
    }
}
