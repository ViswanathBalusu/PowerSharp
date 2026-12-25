// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering;

/// <summary>What a page shows: one slide, a slide with its notes, or several slides on a handout (spec 24 section 3.3).</summary>
/// <remarks>The layouts are <see cref="SlidePageLayout"/>, <see cref="NotesPageLayout"/> and <see cref="HandoutPageLayout"/>.</remarks>
#pragma warning disable CS0436 // every library compiles the attribute, and this one also sees the internals of PowerSharp
[ModelHierarchy]
#pragma warning restore CS0436
public abstract record PageLayoutOptions
{
    private protected PageLayoutOptions()
    {
    }
}

/// <summary>One page for each slide.</summary>
public sealed record SlidePageLayout : PageLayoutOptions
{
    /// <summary>Gets the layout of a page that shows the slide and nothing else.</summary>
    public static SlidePageLayout Default { get; } = new();

    /// <summary>Gets where comments are shown. The default is <see cref="CommentsPlacement.None"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not a member of the enumeration.</exception>
    public CommentsPlacement Comments
    {
        get;
        init => field = PageLayoutChecks.Defined(value, nameof(Comments));
    }

    /// <summary>Gets the look of the comments area. It matters only when <see cref="Comments"/> shows one.</summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public CommentsAreaOptions CommentsArea
    {
        get;
        init => field = PageLayoutChecks.NotNull(value, nameof(CommentsArea));
    } = new();
}

/// <summary>Pages that show a slide with its notes.</summary>
public sealed record NotesPageLayout : PageLayoutOptions
{
    /// <summary>Gets what the page is made of. The default is <see cref="NotesPageSource.NotesMaster"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not a member of the enumeration.</exception>
    public NotesPageSource Source
    {
        get;
        init => field = PageLayoutChecks.Defined(value, nameof(Source));
    }

    /// <summary>Gets how notes are shown when <see cref="Source"/> is <see cref="NotesPageSource.SlideWithNotes"/>. The default is <see cref="NotesPlacement.BelowFull"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not a member of the enumeration.</exception>
    public NotesPlacement Notes
    {
        get;
        init => field = PageLayoutChecks.Defined(value, nameof(Notes));
    } = NotesPlacement.BelowFull;

    /// <summary>
    /// Gets a value that tells whether notes that are longer than their place on the page continue on further pages when <see cref="Source"/> is
    /// <see cref="NotesPageSource.NotesMaster"/>, as PowerPoint prints them. Otherwise they are cut off, which is reported (PS2411). The default is <see langword="true"/>.
    /// </summary>
    public bool ContinueLongNotes { get; init; } = true;

    /// <summary>Gets where comments are shown. The default is <see cref="CommentsPlacement.None"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not a member of the enumeration.</exception>
    public CommentsPlacement Comments
    {
        get;
        init => field = PageLayoutChecks.Defined(value, nameof(Comments));
    }

    /// <summary>Gets the look of the comments area. It matters only when <see cref="Comments"/> shows one.</summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public CommentsAreaOptions CommentsArea
    {
        get;
        init => field = PageLayoutChecks.NotNull(value, nameof(CommentsArea));
    } = new();
}

/// <summary>Pages that show several slides each.</summary>
public sealed record HandoutPageLayout : PageLayoutOptions
{
    /// <summary>Gets the number of slides on a page and their order. The default is <see cref="HandoutKind.SixHorizontal"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not a member of the enumeration.</exception>
    public HandoutKind Kind
    {
        get;
        init => field = PageLayoutChecks.Defined(value, nameof(Kind));
    } = HandoutKind.SixHorizontal;

    /// <summary>Gets a value that tells whether every slide has a thin frame. The default is <see langword="true"/>.</summary>
    public bool FrameSlides { get; init; } = true;

    /// <summary>Gets a value that tells whether the number of every slide is printed below it. The default is <see langword="false"/>.</summary>
    public bool PrintSlideNumbers { get; init; }

    /// <summary>Gets a value that tells whether pages with the comments of the slides follow. The default is <see langword="false"/>.</summary>
    public bool IncludeCommentPages { get; init; }

    /// <summary>Gets the size of the pages, or <see langword="null"/> (the default) for the notes size of the presentation.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A side of the value set is not positive.</exception>
    public Size2D? PageSize
    {
        get;
        init
        {
            if (value is { } size && (size.Width.Emu <= 0 || size.Height.Emu <= 0))
            {
                throw new ArgumentOutOfRangeException(nameof(PageSize), value, "Both sides of the page must be positive.");
            }

            field = value;
        }
    }
}

/// <summary>The look of the area that shows the comments of a slide next to it.</summary>
/// <param name="Width">The extent of the area, or <see langword="null"/> for 2.5 inches at the right or 30% of the slide height at the bottom.</param>
/// <param name="Background">The color behind the comments, or <see langword="null"/> for #F2F2F2.</param>
/// <param name="ShowCommentsWithoutAuthor">Whether comments that name no author are shown. The default is <see langword="true"/>.</param>
/// <param name="IncludeReplies">Whether replies are shown. The default is <see langword="true"/>.</param>
/// <param name="MarkersOnSlide">Whether the slide shows a numbered marker where each comment is anchored. The default is <see langword="true"/>.</param>
public sealed record CommentsAreaOptions(
    Length? Width = null,
    ColorSpec? Background = null,
    bool ShowCommentsWithoutAuthor = true,
    bool IncludeReplies = true,
    bool MarkersOnSlide = true)
{
    /// <summary>Gets the extent of the area, or <see langword="null"/> for 2.5 inches at the right or 30% of the slide height at the bottom.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not positive.</exception>
    public Length? Width
    {
        get;
        init => field = PageLayoutChecks.PositiveOrNull(value, nameof(Width));
    } = PageLayoutChecks.PositiveOrNull(Width, nameof(Width));
}

/// <summary>How the notes of a slide are shown below it.</summary>
public enum NotesPlacement
{
    /// <summary>Notes are not shown.</summary>
    None = 0,

    /// <summary>All notes are shown; long ones continue on further pages.</summary>
    BelowFull = 1,

    /// <summary>Notes are cut at the end of the page.</summary>
    BelowTruncated = 2,
}

/// <summary>Where the comments of a slide are shown.</summary>
public enum CommentsPlacement
{
    /// <summary>Comments are not shown.</summary>
    None = 0,

    /// <summary>Below the slide.</summary>
    Bottom = 1,

    /// <summary>To the right of the slide.</summary>
    Right = 2,
}

/// <summary>The number of slides on a handout page and the direction they are placed in.</summary>
public enum HandoutKind
{
    /// <summary>One slide.</summary>
    One = 0,

    /// <summary>Two slides, one above the other or, on a landscape page, side by side.</summary>
    Two = 1,

    /// <summary>Three slides, one above the other with lines for writing beside them or, on a landscape page, side by side with the lines below them.</summary>
    Three = 2,

    /// <summary>Four slides, row by row.</summary>
    FourHorizontal = 3,

    /// <summary>Four slides, column by column.</summary>
    FourVertical = 4,

    /// <summary>Six slides, row by row.</summary>
    SixHorizontal = 5,

    /// <summary>Six slides, column by column.</summary>
    SixVertical = 6,

    /// <summary>Nine slides, row by row.</summary>
    NineHorizontal = 7,

    /// <summary>Nine slides, column by column.</summary>
    NineVertical = 8,
}

/// <summary>What a notes page is made of.</summary>
public enum NotesPageSource
{
    /// <summary>The notes page of the slide, with the content of the notes master.</summary>
    NotesMaster = 0,

    /// <summary>The slide at the top of the page with its notes as text below it.</summary>
    SlideWithNotes = 1,
}

internal static class PageLayoutChecks
{
    internal static T Defined<T>(T value, string name)
        where T : struct, Enum
    {
        return Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(name, value, "The value is not a member of the enumeration.");
    }

    internal static T NotNull<T>(T value, string name)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(value, name);
        return value;
    }

    internal static Length? PositiveOrNull(Length? value, string name)
    {
        return value is { Emu: <= 0 } ? throw new ArgumentOutOfRangeException(name, value, "The length must be positive.") : value;
    }
}
