// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Serialization;

namespace PowerSharp.Rendering.Export.Requests;

/// <summary>What is on the pages of an export (spec 27 section 12.2, spec 24).</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ExportLayoutRequest
{
    /// <summary>Gets the kind of the pages. The default is one slide on each page.</summary>
    public ExportLayoutKind? Kind { get; init; }

    /// <summary>Gets the parameters of <see cref="ExportLayoutKind.Handout"/>.</summary>
    public ExportHandoutRequest? Handout { get; init; }

    /// <summary>Gets the parameters of <see cref="ExportLayoutKind.Notes"/>.</summary>
    public ExportNotesRequest? Notes { get; init; }

    /// <summary>Gets where the comments are.</summary>
    public ExportCommentsRequest? Comments { get; init; }
}

/// <summary>The parameters of pages with several slides.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ExportHandoutRequest
{
    /// <summary>Gets the number of slides on a page: 1, 2, 3, 4, 6 or 9. The default is 6.</summary>
    public int? SlidesPerPage { get; init; }

    /// <summary>Gets the order of 4, 6 or 9 slides. The default goes by rows.</summary>
    public ExportHandoutOrder? Order { get; init; }

    /// <summary>Gets a value indicating whether the slides have frames. The default is <see langword="true"/>.</summary>
    public bool? FrameSlides { get; init; }

    /// <summary>Gets a value indicating whether the slides have their numbers.</summary>
    public bool? SlideNumbers { get; init; }
}

/// <summary>The parameters of pages with a slide and its notes.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ExportNotesRequest
{
    /// <summary>Gets what is shown of the notes. The default is all of them.</summary>
    public ExportNotesPosition? Position { get; init; }
}

/// <summary>The place of the comments of a slide.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ExportCommentsRequest
{
    /// <summary>Gets the place. By default comments are not shown.</summary>
    public ExportCommentsPosition? Position { get; init; }

    /// <summary>Gets a value indicating whether comments without an author are shown too. The default is <see langword="true"/>.</summary>
    public bool? IncludeNoAuthor { get; init; }
}

/// <summary>The kinds of pages.</summary>
public enum ExportLayoutKind
{
    /// <summary>One slide on each page.</summary>
    Slides = 0,

    /// <summary>A slide and its notes on each page.</summary>
    Notes = 1,

    /// <summary>Several slides on each page.</summary>
    Handout = 2,
}

/// <summary>The orders of the slides on a page.</summary>
public enum ExportHandoutOrder
{
    /// <summary>By rows.</summary>
    Horizontal = 0,

    /// <summary>By columns.</summary>
    Vertical = 1,
}

/// <summary>What is shown of notes.</summary>
public enum ExportNotesPosition
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>All of them, on more pages when they are long.</summary>
    Full = 1,

    /// <summary>What has room on the page of the slide.</summary>
    Truncated = 2,
}

/// <summary>The places of comments.</summary>
public enum ExportCommentsPosition
{
    /// <summary>They are not shown.</summary>
    None = 0,

    /// <summary>Below the slide.</summary>
    Bottom = 1,

    /// <summary>To the right of the slide.</summary>
    Right = 2,
}
