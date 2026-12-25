// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Inspection;
using PowerSharp.Objects;
using PowerSharp.Spreadsheet;
using PowerSharp.Tables;

namespace PowerSharp.Privacy;

/// <summary>Where a text of a presentation stands.</summary>
public enum PiiPlace
{
    /// <summary>The text of the shapes of a slide.</summary>
    SlideText = 0,

    /// <summary>The cells of a table.</summary>
    Table,

    /// <summary>The notes of a slide.</summary>
    Notes,

    /// <summary>The text of a layout, of a master, or of the notes or handout master.</summary>
    MasterText,

    /// <summary>A comment, its rich text, its title or the person it is assigned to.</summary>
    Comment,

    /// <summary>The name, the initials or the account of a comment author.</summary>
    CommentAuthor,

    /// <summary>The alternative text or the title of a shape.</summary>
    AltText,

    /// <summary>The name of a shape, page, section, custom show, theme, table style or drawing guide.</summary>
    Name,

    /// <summary>The target, the tooltip or the frame of a hyperlink.</summary>
    Hyperlink,

    /// <summary>The nodes of a SmartArt diagram and its cached drawing.</summary>
    SmartArt,

    /// <summary>The titles, labels and names of a chart.</summary>
    ChartText,

    /// <summary>The cached categories and values of a chart.</summary>
    ChartData,

    /// <summary>The embedded workbook of a chart.</summary>
    ChartWorkbook,

    /// <summary>The built-in document properties.</summary>
    DocumentProperties,

    /// <summary>The custom document properties.</summary>
    CustomProperties,

    /// <summary>The tags of the presentation, a page or a shape.</summary>
    Tags,

    /// <summary>The custom XML parts.</summary>
    CustomXml,

    /// <summary>An embedded or linked object: its names and its content.</summary>
    EmbeddedObject,

    /// <summary>The captions of a video.</summary>
    Captions,

    /// <summary>An ActiveX control.</summary>
    ActiveXControl,

    /// <summary>Content without a model that is kept for the round trip: inside a modelled part, or a part of its own.</summary>
    PreservedContent,

    /// <summary>A part of the saved package.</summary>
    PackagePart,

    /// <summary>A picture, the thumbnail and the preview of an object included.</summary>
    Image,

    /// <summary>A sound, a video or a 3D model.</summary>
    Media,

    /// <summary>An embedded font.</summary>
    Font,

    /// <summary>A VBA project.</summary>
    Macro,

    /// <summary>Handwriting.</summary>
    Ink,

    /// <summary>The operation log, in memory or in the package: old texts and the names of the actors.</summary>
    OperationLog,
}

/// <summary>Why a place is listed as not covered.</summary>
public enum PiiNotCoveredReason
{
    /// <summary>The content is no text that the detectors can read, so nothing is known about it.</summary>
    NotExamined = 0,

    /// <summary>A match is a number, or part of one, and a number cannot hold a mask.</summary>
    Number,

    /// <summary>There is a match, and the text cannot be changed in place.</summary>
    NotWritable,

    /// <summary>The saved file still holds a match.</summary>
    StillInSavedFile,

    /// <summary>The check of the saved file was turned off or did not succeed, so the file can hold more than the report says.</summary>
    NotVerified,
}

/// <summary>What was found of one category in one kind of place: how often and where, never what (FR-ENH-901).</summary>
public sealed class PiiFindingSummary
{
    private readonly string[] _matched;

    internal PiiFindingSummary(string category, PiiPlace place, int count, IEnumerable<ElementRef> refs, IEnumerable<string> partNames, string[] matched)
    {
        Category = category;
        Place = place;
        Count = count;
        Refs = Array.AsReadOnly(InspectionOrder.SortDistinct([.. refs], static reference => reference.ToString()));
        PartNames = Array.AsReadOnly(InspectionOrder.SortDistinct([.. partNames], static name => name));
        _matched = matched;
    }

    /// <summary>Gets the category: a name of <see cref="PiiCategories"/>, of a pattern, or of a detector.</summary>
    public string Category { get; }

    /// <summary>Gets the kind of place.</summary>
    public PiiPlace Place { get; }

    /// <summary>Gets the number of matches.</summary>
    public int Count { get; }

    /// <summary>Gets the refs of the objects that hold them, sorted. It can be empty for a place that has no ref.</summary>
    public IReadOnlyList<ElementRef> Refs { get; }

    /// <summary>Gets the names of the parts that hold them, for content that is known by its part only.</summary>
    public IReadOnlyList<string> PartNames { get; }

    /// <summary>
    /// Gets the matched texts of a search with <see cref="Redactor.Find"/>, for a program that lets a person review them. A tool must not return, log or store them. After a redaction the list is empty: the report does not keep what was removed.
    /// </summary>
    /// <returns>The texts in the order in which they were found.</returns>
    public IReadOnlyList<string> GetMatchedText()
    {
        return Array.AsReadOnly(_matched);
    }

    /// <summary>Gives the category, the place and the count.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Category} in {Place}: {Count}");
    }
}

/// <summary>A place that the redaction does not cover.</summary>
public sealed class PiiNotCovered
{
    internal PiiNotCovered(PiiPlace place, PiiNotCoveredReason reason, int count, IEnumerable<ElementRef> refs, IEnumerable<string> partNames)
    {
        Place = place;
        Reason = reason;
        Count = count;
        Refs = Array.AsReadOnly(InspectionOrder.SortDistinct([.. refs], static reference => reference.ToString()));
        PartNames = Array.AsReadOnly(InspectionOrder.SortDistinct([.. partNames], static name => name));
    }

    /// <summary>Gets the kind of place.</summary>
    public PiiPlace Place { get; }

    /// <summary>Gets the reason.</summary>
    public PiiNotCoveredReason Reason { get; }

    /// <summary>Gets the number of matches, or for <see cref="PiiNotCoveredReason.NotExamined"/> the number of parts or objects.</summary>
    public int Count { get; }

    /// <summary>Gets the refs of the objects, sorted.</summary>
    public IReadOnlyList<ElementRef> Refs { get; }

    /// <summary>Gets the names of the parts. A name that itself holds a match is left out.</summary>
    public IReadOnlyList<string> PartNames { get; }

    /// <summary>Gives the place, the reason and the count.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Place}: {Reason} ({Count})");
    }
}

/// <summary>The result of <see cref="Redactor"/>.</summary>
public sealed class PiiReport
{
    internal PiiReport(IReadOnlyList<PiiFindingSummary> findings, IReadOnlyList<PiiNotCovered> notCovered, bool isRedacted, bool isVerified, bool hasOperationLog)
    {
        Findings = findings;
        NotCovered = notCovered;
        IsRedacted = isRedacted;
        IsVerified = isVerified;
        HasOperationLog = hasOperationLog;
        Count = findings.Sum(static finding => finding.Count);
    }

    /// <summary>Gets what was found, and after a redaction masked: by category, then place.</summary>
    public IReadOnlyList<PiiFindingSummary> Findings { get; }

    /// <summary>Gets the places that are not covered: what could not be read, and matches that stay.</summary>
    public IReadOnlyList<PiiNotCovered> NotCovered { get; }

    /// <summary>Gets the number of matches of <see cref="Findings"/>.</summary>
    public int Count { get; }

    /// <summary>Gets whether the matches of <see cref="Findings"/> were masked.</summary>
    public bool IsRedacted { get; }

    /// <summary>Gets whether every part of the presentation as it would be saved was searched.</summary>
    public bool IsVerified { get; }

    /// <summary>
    /// Gets whether the presentation had an operation log. A redaction removes it as a whole (<see cref="IsRedacted"/>), because it names the actors, whom no detector finds; the matches in it are
    /// in <see cref="Findings"/> under <see cref="PiiPlace.OperationLog"/>.
    /// </summary>
    public bool HasOperationLog { get; }

    /// <summary>Gets whether the saved file was searched and no match stays in what the detectors can read. Content that is <see cref="PiiNotCoveredReason.NotExamined"/>, such as pictures, can still show personal data.</summary>
    public bool IsClean => IsRedacted && IsVerified && NotCovered.All(static place => place.Reason == PiiNotCoveredReason.NotExamined);

    /// <summary>Gives the counts.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Count} {(IsRedacted ? "redacted" : "found")}, {NotCovered.Count} places not covered");
    }
}
