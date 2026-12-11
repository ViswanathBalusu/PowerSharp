// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// A view of the editor (<c>p:viewPr@lastView</c>, <c>ST_ViewType</c> of ECMA-376 part 1 section 19.7, spec 07 section 4.13,
/// FR-DOM-240, SR-DOM-090). The eight members after <see cref="NotDefined"/> map one to one to the schema tokens. The values
/// are stable: they appear in diagnostics, in the JSON of agent views and in test expectations.
/// </summary>
public enum ViewType
{
    /// <summary>The file declares no last view; the schema default is <see cref="Slide"/>.</summary>
    NotDefined = 0,

    /// <summary>The slide view (<c>sldView</c>).</summary>
    Slide = 1,

    /// <summary>The slide master view (<c>sldMasterView</c>).</summary>
    SlideMaster = 2,

    /// <summary>The notes page view (<c>notesView</c>).</summary>
    Notes = 3,

    /// <summary>The handout master view (<c>handoutView</c>).</summary>
    Handout = 4,

    /// <summary>The notes master view (<c>notesMasterView</c>).</summary>
    NotesMaster = 5,

    /// <summary>The outline view (<c>outlineView</c>).</summary>
    Outline = 6,

    /// <summary>The slide sorter view (<c>sldSorterView</c>).</summary>
    SlideSorter = 7,

    /// <summary>The slide thumbnail view (<c>sldThumbnailView</c>).</summary>
    SlideThumbnail = 8,
}
