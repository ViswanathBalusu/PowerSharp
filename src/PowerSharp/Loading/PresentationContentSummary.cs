// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// Counts of what a document holds, taken from its package structure without loading it (spec 07 FR-DOM-309), so that a caller can decide
/// on sanitization (spec 40) before a full load. <see cref="PresentationInfo.Content"/> reports it when
/// <see cref="InspectOptions.IncludeContentSummary"/> asks for it.
/// </summary>
/// <remarks>
/// Every count is zero or more. A count that the format inspector cannot take from the structure of its format is zero; the inspector of
/// each format documents what it counts.
/// </remarks>
public sealed record PresentationContentSummary
{
    /// <summary>Gets the number of slides, hidden ones included.</summary>
    public int SlideCount { get; init; }

    /// <summary>Gets the number of hidden slides.</summary>
    public int HiddenSlideCount { get; init; }

    /// <summary>Gets the number of notes pages: slides that have notes.</summary>
    public int NotesPageCount { get; init; }

    /// <summary>Gets the number of comments, replies included, on all slides.</summary>
    public int CommentCount { get; init; }

    /// <summary>Gets the number of custom XML parts of the package.</summary>
    public int CustomXmlPartCount { get; init; }

    /// <summary>Gets the number of relationships whose target is outside the package (linked files, hyperlinks, linked media).</summary>
    public int ExternalRelationshipCount { get; init; }

    /// <summary>Gets the number of embedded objects: OLE objects and ActiveX controls with their data in the package.</summary>
    public int EmbeddedObjectCount { get; init; }
}
