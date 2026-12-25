// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats;

namespace PowerSharp.Import.Html;

/// <summary>What happens with content that is too much for a slide (FR-IMP-384).</summary>
public enum HtmlOverflow
{
    /// <summary>It goes on on a new slide with the same layout and the same title, marked "(cont.)".</summary>
    Split = 0,

    /// <summary>The text shrinks to fit.</summary>
    Shrink = 1,

    /// <summary>It runs over its area.</summary>
    None = 2,
}

/// <summary>How an HTML document becomes slides (spec 31 section 3.6).</summary>
public sealed record HtmlSlideImportOptions
{
    /// <summary>Gets the default options.</summary>
    public static HtmlSlideImportOptions Default { get; } = new();

    /// <summary>Gets how the content is read and formatted. Its insert position is not used.</summary>
    public HtmlImportOptions Content { get; init; } = new();

    /// <summary>Gets the index of the first new slide, or <see langword="null"/> to append the slides. With <see cref="StartSlide"/> they stand after that slide.</summary>
    public int? InsertAt { get; init; }

    /// <summary>Gets a slide of the presentation that takes the first content, or <see langword="null"/> to start with a new slide (FR-IMP-383).</summary>
    public Slide? StartSlide { get; init; }

    /// <summary>
    /// Gets the layout of the new slides, or <see langword="null"/> for the first one with a title and a body placeholder, else the first one with a body placeholder, else a blank one whose text goes
    /// into a text box (FR-IMP-382).
    /// </summary>
    public SlideLayout? Layout { get; init; }

    /// <summary>Gets the lowest level of the headings that start a slide and become its title, from 0 to 6: 1 for <c>h1</c>, 2 for <c>h1</c> and <c>h2</c>. 0 never starts a slide.</summary>
    public int SplitAtHeadingLevel { get; init; } = 1;

    /// <summary>Gets what happens with content that is too much for a slide.</summary>
    public HtmlOverflow Overflow { get; init; } = HtmlOverflow.Split;

    /// <summary>Gets a value that tells whether tables become table shapes (FR-IMP-385). Otherwise each row is a paragraph.</summary>
    public bool TablesAsShapes { get; init; } = true;

    /// <summary>
    /// Gets the service that measures text, <c>RenderingLayoutServices.Default.TextFit</c> of <c>PowerSharp.Rendering</c>, or <see langword="null"/> to estimate it: a character is half as wide as its
    /// size and a line 1.2 times as high.
    /// </summary>
    public ITextFitService? TextFit { get; init; }

    /// <summary>Checks the options.</summary>
    /// <param name="target">The presentation.</param>
    /// <exception cref="ArgumentException">A value cannot be used with the presentation.</exception>
    internal void Validate(Presentation target)
    {
        if (Content is null)
        {
            throw HtmlImportOptions.Invalid("Content is null.", nameof(HtmlSlideImportOptions));
        }

        Content.Validate();
        if (!Enum.IsDefined(Overflow))
        {
            throw HtmlImportOptions.Invalid("Overflow is no HtmlOverflow.", nameof(HtmlSlideImportOptions));
        }

        if (SplitAtHeadingLevel is < 0 or > 6)
        {
            throw HtmlImportOptions.Invalid("SplitAtHeadingLevel is not from 0 to 6.", nameof(HtmlSlideImportOptions));
        }

        if (InsertAt is { } index && (index < 0 || index > target.Slides.Count))
        {
            throw OutOfRange(nameof(InsertAt), index, "The index is not from 0 to the number of slides.");
        }

        if (StartSlide is not null && !ReferenceEquals(StartSlide.Presentation, target))
        {
            throw HtmlImportOptions.Invalid("StartSlide is in another presentation or in none.", nameof(HtmlSlideImportOptions));
        }

        if (Layout is not null && !ReferenceEquals(Layout.Presentation, target))
        {
            throw HtmlImportOptions.Invalid("Layout is in another presentation or in none.", nameof(HtmlSlideImportOptions));
        }
    }

    private static ArgumentOutOfRangeException OutOfRange(string paramName, int value, string message)
    {
        return new ArgumentOutOfRangeException(paramName, value, message);
    }
}

/// <summary>What an import into slides made.</summary>
/// <param name="Slides">The slides with content of the document in their order; <see cref="HtmlSlideImportOptions.StartSlide"/> is the first one when it was given and there was content.</param>
/// <param name="Report">The report, with one unit for each slide.</param>
public sealed record HtmlSlidesImportResult(IReadOnlyList<Slide> Slides, ImportReport Report);
