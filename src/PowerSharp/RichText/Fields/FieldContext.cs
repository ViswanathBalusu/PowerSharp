// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.RichText;

/// <summary>
/// What a field is evaluated with: the position of its page, the clock, the header and footer texts and the language (FR-TXT-172). Use
/// <see cref="For"/> for the context of a page, or set the members to evaluate fields for a page that does not exist.
/// </summary>
public sealed record FieldContext
{
    /// <summary>
    /// Gets the number that slide-number fields show: the first slide number of the presentation plus the position of the slide, hidden slides
    /// counted. <see langword="null"/>, the default, stands for a page without a number, such as a master or a layout, whose fields show <c>‹#›</c>.
    /// </summary>
    public int? SlideNumber { get; init; }

    /// <summary>Gets the number of slides of the presentation, hidden ones included.</summary>
    public int SlideCount { get; init; }

    /// <summary>Gets the clock that date and time fields take the current time and the local time zone from. The default is <see cref="System.TimeProvider.System"/>.</summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>Gets the text of header fields, or <see langword="null"/> or an empty string when none is set; the fields then show their cached text.</summary>
    public string? HeaderText { get; init; }

    /// <summary>Gets the text of footer fields, or <see langword="null"/> or an empty string when none is set; the fields then show their cached text.</summary>
    public string? FooterText { get; init; }

    /// <summary>
    /// Gets the BCP 47 tag of the language that date and time fields are written in, or <see langword="null"/>, the default, for the effective language of each field.
    /// </summary>
    public string? Language { get; init; }

    // Set by a renderer that shows the stored text of every field (spec 11 RR-TXT-010).
    internal bool UseCachedText { get; init; }

    /// <summary>
    /// Creates the context of a page: the number of a slide, or of the slide that a notes slide belongs to, no number for the other pages, and the header
    /// and footer texts that the page shows.
    /// </summary>
    /// <param name="page">The page that holds the fields.</param>
    /// <param name="timeProvider">The clock, or <see langword="null"/> for the clock that the presentation was created or loaded with.</param>
    /// <returns>The context, a snapshot that later changes of the presentation do not change.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    public static FieldContext For(SlideBase page, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        Slide? slide = page as Slide ?? page.Parent as Slide;
        SlideHeaderFooter? items = page switch
        {
            Slide own => own.HeaderFooter,
            NotesSlide notes => notes.HeaderFooter,
            _ => null,
        };
        return new FieldContext
        {
            SlideNumber = slide is { Number: >= 0 and var number } ? number : null,
            SlideCount = page.HomePresentation.Slides.Count,
            TimeProvider = timeProvider ?? page.HomePresentation.TimeProvider,
            HeaderText = page is NotesSlide ? items?.HeaderText : null,
            FooterText = items?.FooterText,
        };
    }
}
